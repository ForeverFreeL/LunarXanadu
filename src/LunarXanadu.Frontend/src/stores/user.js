/**
 * 文件说明：src/LunarXanadu.Frontend/src/stores/user.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import { defineStore } from 'pinia';
import * as authApi from '../api/auth';
import { ACCESS_TOKEN_KEY, REFRESH_TOKEN_KEY, TENANT_ID_KEY } from '../api/http';

// 初始化组件/模块：useUserStore —— 使用用户 Store
export const useUserStore = defineStore('user', {
  state: () => ({
    accessToken: localStorage.getItem(ACCESS_TOKEN_KEY) || '',
    refreshToken: localStorage.getItem(REFRESH_TOKEN_KEY) || '',
    userInfo: null,
    permissions: [],
    menus: [],
    routesLoaded: false,
  }),
  getters: {
    isSuperAdmin: (state) => !!state.userInfo?.isSuperAdmin,
  },
  actions: {
    hasPermission(code) {
      if (!code) {
        return true;
      }
      if (this.isSuperAdmin) {
        return true;
      }
      return this.permissions.includes(code);
    },
    setTokens(accessToken, refreshToken) {
      this.accessToken = accessToken || '';
      this.refreshToken = refreshToken || this.refreshToken;
      localStorage.setItem(ACCESS_TOKEN_KEY, this.accessToken);
      if (refreshToken) {
        localStorage.setItem(REFRESH_TOKEN_KEY, refreshToken);
      }
    },
    async login(form, tenantId) {
      const normalizedTenantId = tenantId && Number(tenantId) > 1 ? String(Number(tenantId)) : '';
      if (normalizedTenantId) {
        try {
          localStorage.setItem(TENANT_ID_KEY, normalizedTenantId);
        } catch {
          // 忽略隐私模式下的 localStorage 写入异常。
        }
      }
      const data = await authApi.login(form, normalizedTenantId || undefined);
      this.setTokens(data.accessToken, data.refreshToken);
      return data;
    },
    async loadUserContext() {
      const [profile, menus] = await Promise.all([authApi.getProfile(), authApi.getMenus()]);
      this.userInfo = profile;
      this.permissions = profile.permissions || [];
      this.menus = menus || [];
      this.routesLoaded = true;
    },
    async logout() {
      try {
        await authApi.logout();
      } catch {
        // 即使后端退出失败，也清理本地登录态。
      }
      this.clearAuth();
    },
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
