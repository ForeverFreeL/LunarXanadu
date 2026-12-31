/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/http.js
 * 模块职责：前端统一 HTTP 请求层，基于 axios 封装后端接口调用。
 * 主要功能：
 * 1. 统一设置接口基础地址与 20 秒超时，从 import.meta.env.VITE_API_BASE_URL 读取前缀（默认 /api）；
 * 2. 请求拦截器自动附加 Bearer AccessToken 与多租户请求头 X-Tenant-Id；
 * 3. 响应拦截器解包后端统一响应体 { code, message, data }，code === 200 时直接返回 data，
 *    业务失败或 HTTP 异常时弹出全局错误提示（可通过 config.skipErrorMessage 关闭）；
 * 4. 当接口返回 401（令牌过期）时，使用独立实例调用 /auth/refresh 刷新令牌并重放原请求，
 *    刷新失败则清空本地认证信息并携带 redirect 参数跳回登录页；
 * 5. 通过 refreshPromise 保证并发请求同时遇到 401 时只触发一次刷新。
 * 关键调用关系：各业务 api/*.js 均导入默认导出的 http 实例；stores/user.js 与 stores/notification.js
 * 复用 ACCESS_TOKEN_KEY、REFRESH_TOKEN_KEY、TENANT_ID_KEY 及 clearAuthStorage 管理本地登录态。
 */
import axios from 'axios';
import { message } from 'ant-design-vue';
import { getMenuSoftDelete } from '../utils/menuDeleteMode';

// 后端接口基础路径：优先使用构建时注入的 VITE_API_BASE_URL，未配置时走同源 /api 代理。
const baseURL = import.meta.env.VITE_API_BASE_URL || '/api';
// localStorage 中保存访问令牌的键名，供请求拦截器与用户/通知 store 共享。
export const ACCESS_TOKEN_KEY = 'lunarxanadu_access_token';
// localStorage 中保存刷新令牌的键名，访问令牌过期时用于换取新令牌。
export const REFRESH_TOKEN_KEY = 'lunarxanadu_refresh_token';
// localStorage 中保存当前租户 ID 的键名，多租户场景下通过请求头告知后端切换租户上下文。
export const TENANT_ID_KEY = 'lunarxanadu_tenant_id';

// 业务请求主实例：挂载认证、租户请求头与统一响应解包/错误处理拦截器。
const http = axios.create({ baseURL, timeout: 20000 });
// 令牌刷新专用实例：不挂业务拦截器，避免 /auth/refresh 自身 401 时再次触发刷新造成递归或死锁。
const refreshClient = axios.create({ baseURL, timeout: 20000 });

// 刷新令牌的单飞（single-flight）Promise：同一时刻多个 401 请求共用一次刷新调用，结束后清空以便下次重试。
let refreshPromise = null;

/**
 * 清空本地保存的访问令牌与刷新令牌。
 * 注意：租户 ID（TENANT_ID_KEY）不在此处清理，避免用户重新登录时丢失上次选择的独立租户；
 * 完整退出登录时的租户清理由 user store 的 clearAuth 负责。
 */
export function clearAuthStorage() {
  localStorage.removeItem(ACCESS_TOKEN_KEY);
  localStorage.removeItem(REFRESH_TOKEN_KEY);
}

/**
 * 将登录/刷新接口返回的令牌写入 localStorage。
 * @param {string} accessToken 访问令牌；为空时写入空字符串，使后续请求不再携带旧令牌。
 * @param {string} [refreshToken] 刷新令牌；后端未轮换刷新令牌时保持本地原值不变。
 */
function saveTokens(accessToken, refreshToken) {
  localStorage.setItem(ACCESS_TOKEN_KEY, accessToken || '');
  if (refreshToken) {
    localStorage.setItem(REFRESH_TOKEN_KEY, refreshToken);
  }
}

/**
 * 认证失效时跳转登录页，并把当前路径+查询串编码后放入 redirect，登录成功后可回到原页面。
 * 若当前已在 /login 则直接返回，避免重复跳转导致页面刷新循环。
 */
function redirectToLogin() {
  if (window.location.pathname === '/login') {
    return;
  }
  const redirect = encodeURIComponent(window.location.pathname + window.location.search);
  window.location.href = `/login?redirect=${redirect}`;
}

/**
 * 使用本地 refreshToken 调用后端 /auth/refresh 换取新的访问令牌。
 * 关键逻辑：
 * - 本地无 refreshToken 直接返回 null，调用方随后清理登录态并跳转登录；
 * - 若已有进行中的刷新请求（refreshPromise 非空）则直接复用，避免多个并发 401 重复刷新导致刷新令牌失效；
 * - 刷新请求来自独立实例 refreshClient，并显式携带当前租户请求头，保证独立库租户也能正确刷新；
 * - 仅当响应 code === 200 且包含 accessToken 时保存新令牌并返回，否则返回 null（异常一律降级为 null 由调用方处理）。
 * @returns {Promise<string|null>} 新的访问令牌，失败时为 null。
 */
async function refreshAccessToken() {
  const refreshToken = localStorage.getItem(REFRESH_TOKEN_KEY);
  if (!refreshToken) {
    return null;
  }

  if (!refreshPromise) {
    const refreshTenantId = localStorage.getItem(TENANT_ID_KEY);
    refreshPromise = refreshClient
      .post('/auth/refresh', { refreshToken }, refreshTenantId ? { headers: { 'X-Tenant-Id': refreshTenantId } } : undefined)
      .then((response) => {
        const body = response.data;
        if (body?.code === 200 && body.data?.accessToken) {
          saveTokens(body.data.accessToken, body.data.refreshToken);
          return body.data.accessToken;
        }
        return null;
      })
      .catch(() => null)
      .finally(() => {
        // 无论成功失败都释放单飞锁，允许后续过期场景重新发起刷新。
        refreshPromise = null;
      });
  }

  return refreshPromise;
}

/**
 * 请求拦截器：为每个业务请求自动附带认证与租户上下文。
 * - 有访问令牌时写入 Authorization: Bearer <token>；
 * - 仅在已登录且本地存在租户 ID 时附加 X-Tenant-Id，避免未登录请求（如登录前置接口）误带租户头；
 * - 保留调用方显式传入的自定义请求头（如登录接口独立传入的租户 ID）。
 */
http.interceptors.request.use((config) => {
  const token = localStorage.getItem(ACCESS_TOKEN_KEY);
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  const tenantId = localStorage.getItem(TENANT_ID_KEY);
  // 调用方显式传入 X-Tenant-Id（如超级管理员在用户弹窗中为其他租户创建账号或加载该租户选项）时优先保留，
  // 仅当未显式指定时才使用本地保存的当前账号租户，避免默认头覆盖调用方的临时租户覆盖。
  const hasExplicitTenant = config.headers?.['X-Tenant-Id'] || config.headers?.['x-tenant-id'];
  if (token && tenantId && !hasExplicitTenant) {
    config.headers['X-Tenant-Id'] = tenantId;
  }
  // 删除请求按当前路由菜单“软删除”开关携带请求头：开启=true 走逻辑删除，关闭=false 走物理删除。
  if ((config.method || '').toLowerCase() === 'delete') {
    const hasExplicitDeleteMode = config.headers?.['X-Menu-Soft-Delete'] || config.headers?.['x-menu-soft-delete'];
    if (!hasExplicitDeleteMode) {
      config.headers['X-Menu-Soft-Delete'] = getMenuSoftDelete() ? 'true' : 'false';
    }
  }
  return config;
});

/**
 * 响应拦截器：
 * 成功分支：识别后端统一响应包装（含 code 字段），code === 200 时解包返回 data；
 * 业务错误码时弹出 message.error 并 reject 带 code 的 Error，便于调用方按业务码处理。
 * 失败分支：
 * - 401 且非登录/刷新接口、且该请求尚未重试（config._retry）时，尝试刷新令牌；
 *   刷新成功则替换 Authorization 后重放原请求（http(config)），刷新失败则清理认证并跳转登录；
 * - 其他 401（如重放后仍 401、登录接口返回 401）清理本地认证并跳转登录；
 * - 统一生成中文错误提示（优先后端 body.message，其次 HTTP 状态码提示，无响应时提示网络异常），
 *   除非请求配置了 skipErrorMessage，否则弹出全局错误消息；
 * - 最终 reject 规范化后的 Error（带 status、code 字段），供页面 catch 分支判断。
 */
http.interceptors.response.use(
  (response) => {
    const body = response.data;
    if (body && typeof body === 'object' && 'code' in body) {
      if (body.code === 200) {
        return body.data;
      }
      const error = new Error(body.message || '请求失败');
      error.code = body.code;
      message.error(body.message || '请求失败');
      return Promise.reject(error);
    }
    return body;
  },
  async (error) => {
    const { response, config } = error;
    const status = response?.status;
    const body = response?.data;
    // 登录与刷新接口自身的 401 属于凭证错误，不应触发自动刷新或重定向登录。
    const isAuthRequest = config?.url?.includes('/auth/login') || config?.url?.includes('/auth/refresh');

    if (status === 401 && config && !config._retry && !isAuthRequest) {
      // 标记已重试，防止刷新成功后重放请求再次 401 时进入无限刷新循环。
      config._retry = true;
      const accessToken = await refreshAccessToken();
      if (accessToken) {
        config.headers = config.headers || {};
        config.headers.Authorization = `Bearer ${accessToken}`;
        return http(config);
      }
      clearAuthStorage();
      redirectToLogin();
      return Promise.reject(error);
    }

    if (status === 401 && !isAuthRequest) {
      clearAuthStorage();
      redirectToLogin();
    }

    const msg = body?.message || (status ? `请求失败（${status}）` : '网络异常，请检查后端服务是否启动');
    if (!config?.skipErrorMessage) {
      message.error(msg);
    }
    const normalized = new Error(msg);
    normalized.status = status;
    normalized.code = body?.code;
    return Promise.reject(normalized);
  },
);

// 默认导出业务请求实例，供所有业务 API 模块统一使用。
export default http;
