/**
 * mobile/common/request.js —— 移动端统一 HTTP 请求封装。
 *
 * 职责与关键流程：
 * 1. 基于 uni.request 包装为 Promise，调用方以 async/await 获取解包后的业务 data。
 * 2. 统一拼接 config.js 提供的 API_BASE_URL，默认 JSON 请求头与 20 秒超时。
 * 3. 登录态透传（由 options.auth 控制，默认开启）：
 *    - 本地存在访问令牌时附加 `Authorization: Bearer <token>`；
 *    - 同时存在访问令牌与租户 ID 时附加 `X-Tenant-Id`，供后端定位账号所属租户（含独立库租户）；
 *    - 登录等匿名接口可显式传 auth: false 跳过令牌与租户头，避免旧令牌干扰。
 * 4. 响应约定：后端统一返回 ApiResult 结构 `{ code, message, data }`。
 *    - HTTP 2xx 且 body 含 code 字段时，code === 200 直接 resolve(body.data)；
 *    - code 非 200 时按业务失败处理，按需 toast 并 reject 带 status/code/message 的对象。
 * 5. 401 处理：非登录/刷新接口返回 401 时，清理本地登录态并 reLaunch 登录页，
 *    不在此处自动刷新令牌或重放原请求，调用方需自行忽略该错误（页面已被替换）。
 * 6. 错误提示：默认由本封装统一使用 uni.showToast 展示后端 message 或网络异常文案；
 *    页面传入 showError: false 可关闭提示，自行静默处理或展示。
 *
 * 注意：业务接口通常返回 HTTP 200 + 业务 code，因此业务失败主要在 2xx 分支中判断；
 * 非 2xx 且非 401、或 2xx 但响应体不是 ApiResult 结构时，统一走兜底错误分支。
 */
import { API_BASE_URL } from '../config';
import { clearAuth, getAccessToken, getTenantId } from './auth';

/**
 * 发起一次统一的 HTTP 请求。
 * 参数 options：
 * - url：接口路径（以 `/api/...` 开头），会与 API_BASE_URL 直接拼接；
 * - method：HTTP 方法，默认 GET；
 * - data：请求体或 GET 查询参数（由 uni.request 按 method 处理）；
 * - header：调用方额外请求头，会覆盖默认 Content-Type 中的同名项；
 * - auth：是否携带登录态，默认 true；匿名接口（登录）应传 false；
 * - showError：失败时是否由本封装弹出 toast，默认 true。
 * 返回值：Promise，成功时 resolve 后端 ApiResult 的 data 字段；
 * 失败时 reject `{ status, code?, message, error? }`，且多数情况下已弹出错误提示。
 */
export function request(options) {
  const { url, method = 'GET', data, header = {}, auth = true, showError = true } = options;
  return new Promise((resolve, reject) => {
    // 先放默认 JSON 头，再合并调用方自定义头，后者可覆盖 Content-Type 等默认值。
    const headers = { 'Content-Type': 'application/json', ...header };
    if (auth) {
      const token = getAccessToken();
      if (token) {
        // 后端 JWT 鉴权中间件从 Authorization Bearer 头解析当前用户身份。
        headers.Authorization = `Bearer ${token}`;
      }
      // 仅当访问令牌与租户 ID 同时存在时才带租户头：
      // 未登录或未指定租户时由后端按默认平台租户处理，避免发送无意义的空租户头。
      const tenantId = getTenantId();
      if (token && tenantId) {
        headers['X-Tenant-Id'] = tenantId;
      }
    }

    uni.request({
      url: `${API_BASE_URL}${url}`,
      method,
      data,
      header: headers,
      timeout: 20000,
      success: (response) => {
        // 注意：uni.request 只要网络层收到 HTTP 响应就会进入 success，业务成败需自行判断 statusCode/body。
        const body = response.data;
        const status = response.statusCode;
        if (status === 401) {
          // 401 表示令牌缺失/过期/失效：
          // - 登录、刷新接口本身的 401 属于凭据错误，不应清空登录态或再次跳登录页，否则会打断用户重新登录；
          // - 其它业务接口 401 则清理本地令牌与用户资料，并 reLaunch 到登录页清空页面栈，防止用户返回到需要登录的页面。
          if (auth && !url.includes('/auth/login') && !url.includes('/auth/refresh')) {
            clearAuth();
            uni.reLaunch({ url: '/pages/login/index' });
          }
          if (showError) {
            // 优先展示后端 message，缺失时给出通用“登录已失效”提示。
            uni.showToast({ title: (body && body.message) || '登录已失效', icon: 'none' });
          }
          reject({ status, message: (body && body.message) || '未登录或登录已失效' });
          return;
        }

        // 正常业务响应：HTTP 2xx 且响应体是带 code 字段的对象（后端 ApiResult 包装）。
        if (status >= 200 && status < 300 && body && typeof body === 'object' && 'code' in body) {
          if (body.code === 200) {
            // 业务成功：只把 data 交给调用方，页面无需关心外层 code/message。
            resolve(body.data);
            return;
          }
          // 业务失败（如参数校验失败、无权限、业务规则拦截）：toast 提示后 reject，携带业务 code 供调用方识别。
          if (showError) {
            uni.showToast({ title: body.message || '请求失败', icon: 'none' });
          }
          reject({ status, code: body.code, message: body.message || '请求失败' });
          return;
        }

        // 兜底失败分支：HTTP 非 2xx（且非 401），或 2xx 但响应体不是 ApiResult（如网关错误页、空响应）。
        const message = (body && body.message) || `请求失败（${status}）`;
        if (showError) {
          uni.showToast({ title: message, icon: 'none' });
        }
        reject({ status, message });
      },
      fail: (error) => {
        // 网络层失败（域名不可达、超时、断网、跨域被拦截等），此时没有 HTTP 状态码，status 固定为 0；
        // 提示语特意引导检查后端服务地址，便于真机调试时发现 localhost 配置问题。
        const message = '网络异常，请检查后端服务地址';
        if (showError) {
          uni.showToast({ title: message, icon: 'none' });
        }
        reject({ status: 0, message, error });
      },
    });
  });
}

/**
 * GET 请求快捷方法。
 * 参数 data 会被 uni.request 序列化为 URL 查询参数；options 可覆盖默认/透传 auth、header、showError 等配置。
 * 返回 Promise，成功值为后端 ApiResult.data。
 */
export const httpGet = (url, data, options = {}) => request({ url, method: 'GET', data, ...options });
/**
 * POST 请求快捷方法。
 * 参数 data 作为 JSON 请求体发送；options 可传入额外请求头（如登录页的 X-Tenant-Id）或 auth:false。
 * 返回 Promise，成功值为后端 ApiResult.data。
 */
export const httpPost = (url, data, options = {}) => request({ url, method: 'POST', data, ...options });
/**
 * DELETE 请求快捷方法。
 * 参数 data 作为 JSON 请求体发送；options 可覆盖默认鉴权或错误提示配置，用于删除评论、删除审批申请等操作。
 * 返回 Promise，成功值为后端 ApiResult.data。
 */
export const httpDelete = (url, data, options = {}) => request({ url, method: 'DELETE', data, ...options });
