/**
 * 文件说明：src/LunarXanadu.Frontend/src/stores/user.js
 * 模块职责：当前登录用户状态仓库（Pinia），管理访问/刷新令牌、用户资料、权限码与动态菜单。
 * 主要功能：
 * - 初始化时从 localStorage 恢复令牌；
 * - 登录时只提交账号密码，由后端解析账号所属租户，登录成功后把返回的 tenantId 写入本地供后续刷新令牌与租户上下文使用；
 * - 加载用户上下文时并行请求个人资料与菜单，记录权限码并标记动态路由已加载；
 * - 提供 hasPermission 权限判断（空权限码放行、超级管理员全放行）；
 * - 退出登录时调用后端注销并清理本地令牌、用户信息、权限、菜单与路由加载标记。
 */
import { defineStore } from 'pinia';
import * as authApi from '../api/auth';
import { ACCESS_TOKEN_KEY, REFRESH_TOKEN_KEY, TENANT_ID_KEY } from '../api/http';

/**
 * 递归判断菜单树中是否存在可实际访问的页面节点（type === 2）。
 * 目录节点（type === 1）仅用于分组，即使存在目录但没有页面节点也不能进入业务页；
 * 按钮节点（type === 3）已由后端过滤，不参与判断。
 * @param {Array} items 菜单树节点集合
 * @returns {boolean} 是否存在页面级菜单
 */
function containsPageMenu(items) {
  if (!Array.isArray(items)) {
    return false;
  }
  return items.some((item) => Number(item?.type) === 2 || containsPageMenu(item?.children));
}

export const useUserStore = defineStore('user', {
  state: () => ({
    // 访问令牌：从 localStorage 恢复，避免刷新页面后丢失登录态。
    accessToken: localStorage.getItem(ACCESS_TOKEN_KEY) || '',
    // 刷新令牌：供 http 层令牌过期自动刷新使用。
    refreshToken: localStorage.getItem(REFRESH_TOKEN_KEY) || '',
    // 当前用户资料（账号、姓名、角色、水印配置等），未加载时为 null。
    userInfo: null,
    // 当前用户拥有的权限码集合，用于按钮/操作级权限控制。
    permissions: [],
    // 后端返回的菜单树，用于侧边栏渲染和动态路由注册。
    menus: [],
    // 动态路由是否已注册；路由守卫据此决定是否拉取用户上下文并安装动态路由。
    routesLoaded: false,
  }),
  getters: {
    // 是否为超级管理员：以用户资料中的 isSuperAdmin 标记为准，超级管理员拥有全部权限。
    isSuperAdmin: (state) => !!state.userInfo?.isSuperAdmin,
    // 是否存在可访问的页面级菜单：用于识别未分配角色/菜单的第三方自动注册账号，避免登录后落入 404 死循环。
    hasPageMenu: (state) => containsPageMenu(state.menus),
  },
  actions: {
    /**
     * 判断当前用户是否具备指定权限码。
     * 规则：未传权限码视为无需权限直接放行；超级管理员放行；否则检查权限码是否在 permissions 中。
     * @param {string} code 权限码
     * @returns {boolean} 是否有权限
     */
    hasPermission(code) {
      if (!code) {
        return true;
      }
      if (this.isSuperAdmin) {
        return true;
      }
      return this.permissions.includes(code);
    },
    /**
     * 保存登录返回的令牌到 store 与 localStorage。
     * refreshToken 为空时保留原有刷新令牌；accessToken 为空时写入空串以清除旧令牌。
     * @param {string} accessToken 访问令牌
     * @param {string} [refreshToken] 刷新令牌
     */
    setTokens(accessToken, refreshToken) {
      this.accessToken = accessToken || '';
      this.refreshToken = refreshToken || this.refreshToken;
      localStorage.setItem(ACCESS_TOKEN_KEY, this.accessToken);
      if (refreshToken) {
        localStorage.setItem(REFRESH_TOKEN_KEY, refreshToken);
      }
    },
    /**
     * 执行账号密码登录。
     * 多租户处理：登录表单不收集租户，后端按账号与密码自动解析账号所属租户并在响应中返回 tenantId；
     * 前端将该 tenantId 写入 TENANT_ID_KEY，供后续刷新令牌请求与独立库租户上下文使用。
     * 登录成功后保存返回的访问/刷新令牌。
     * @param {object} form 登录表单（账号、密码、验证码等）
     * @returns {Promise<object>} 后端登录响应数据（包含 accessToken、refreshToken、tenantId 等）
     */
    async login(form) {
      const data = await authApi.login(form);
      this.setTokens(data.accessToken, data.refreshToken);
      try {
        // 后端解析出的账号所属租户编号决定后续 X-Tenant-Id 请求头与独立库刷新路由，登录成功后立即持久化。
        if (data?.tenantId) {
          localStorage.setItem(TENANT_ID_KEY, String(data.tenantId));
        } else {
          localStorage.removeItem(TENANT_ID_KEY);
        }
      } catch {
        // 忽略隐私模式下的 localStorage 写入异常，后端仍会从 JWT tid 识别普通用户租户。
      }
      return data;
    },
    /**
     * 加载当前用户上下文：并行请求个人资料与权限菜单。
     * 成功后写入 userInfo/permissions/menus，并将 routesLoaded 置为 true；
     * 路由守卫在首次进入受保护页面时调用本方法，随后依据 menus 注册动态路由。
     * 任一请求失败会抛出异常，由路由守卫清理登录态并跳转登录页。
     */
    async loadUserContext() {
      const [profile, menus] = await Promise.all([authApi.getProfile(), authApi.getMenus()]);
      this.userInfo = profile;
      this.permissions = profile.permissions || [];
      this.menus = menus || [];
      this.routesLoaded = true;
    },
    /**
     * 退出登录：先请求后端注销会话，即使后端失败也继续清理本地登录状态与缓存数据。
     */
    async logout() {
      try {
        await authApi.logout();
      } catch {
        // 即使后端退出失败，也清理本地登录态。
      }
      this.clearAuth();
    },
    /**
     * 清理本地认证信息与内存状态：移除访问令牌、刷新令牌、租户 ID，
     * 并重置用户资料、权限、菜单及动态路由加载标记（下次登录需重新加载）。
     */
    clearAuth() {
      localStorage.removeItem(ACCESS_TOKEN_KEY);
      localStorage.removeItem(REFRESH_TOKEN_KEY);
      localStorage.removeItem('lunarxanadu_tenant_id');
      this.accessToken = '';
      this.refreshToken = '';
      this.userInfo = null;
      this.permissions = [];
      this.menus = [];
      this.routesLoaded = false;
    },
  },
});
