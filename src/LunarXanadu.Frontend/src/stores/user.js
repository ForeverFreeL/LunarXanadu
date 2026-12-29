import { defineStore } from 'pinia';
import * as authApi from '../api/auth';
import { ACCESS_TOKEN_KEY, REFRESH_TOKEN_KEY } from '../api/http';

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
    async login(form) {
      const data = await authApi.login(form);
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
