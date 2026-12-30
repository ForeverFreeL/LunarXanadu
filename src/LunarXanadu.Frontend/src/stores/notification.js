/**
 * 文件说明：src/LunarXanadu.Frontend/src/stores/notification.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import { defineStore } from 'pinia';
import { message } from 'ant-design-vue';
import { clearAuthStorage } from '../api/http';
import { getUnreadMessageCount } from '../api/realtime';
import { startRealtimeConnection, stopRealtimeConnection } from '../utils/realtime';
import { useUserStore } from './user';

const ACCESS_TOKEN_KEY = 'lunarxanadu_access_token';
let retryTimer = null;
let retryCount = 0;

// 初始化组件/模块：useNotificationStore —— 使用通知 Store
export const useNotificationStore = defineStore('notification', {
  state: () => ({
    unreadCount: 0,
    connected: false,
    starting: false,
    forcedLogoutHandled: false,
  }),
  actions: {
    async loadUnreadCount() {
      if (!localStorage.getItem(ACCESS_TOKEN_KEY) || this.forcedLogoutHandled) {
        return;
      }
      try {
        const count = await getUnreadMessageCount();
        this.unreadCount = Number(count) || 0;
      } catch {
        // 未登录或会话失效时静默处理，由请求拦截器统一跳转登录。
      }
    },
    async connect() {
      if (this.starting || this.connected || this.forcedLogoutHandled) {
        return;
      }
      if (!localStorage.getItem(ACCESS_TOKEN_KEY)) {
        return;
      }

      this.starting = true;
      try {
        await startRealtimeConnection({
          onNoticePublished: (payload) => {
            this.unreadCount += 1;
            message.info(`新公告：${payload?.title || ''}`);
          },
          onMessageCreated: (payload) => {
            this.unreadCount += 1;
            message.info(`新消息：${payload?.title || ''}`);
          },
          onForceLogout: (payload) => this.handleForceLogout(payload),
          onStateChange: (connected) => {
            this.connected = connected;
          },
          onReconnected: () => {
            this.loadUnreadCount();
          },
        });
        this.connected = true;
        retryCount = 0;
        await this.loadUnreadCount();
      } catch {
        this.connected = false;
        this.scheduleRetry();
      } finally {
        this.starting = false;
      }
    },
    scheduleRetry() {
      if (retryTimer || retryCount >= 3 || this.forcedLogoutHandled) {
        return;
      }
      if (!localStorage.getItem(ACCESS_TOKEN_KEY)) {
        return;
      }
      retryCount += 1;
      retryTimer = setTimeout(() => {
        retryTimer = null;
        this.connect();
      }, 5000);
    },
    handleForceLogout(payload) {
      if (this.forcedLogoutHandled) {
        return;
      }
      this.forcedLogoutHandled = true;
      if (retryTimer) {
        clearTimeout(retryTimer);
        retryTimer = null;
      }
      this.unreadCount = 0;
      this.connected = false;
      stopRealtimeConnection();
      clearAuthStorage();
      try {
        useUserStore().clearAuth();
      } catch {
        // 忽略 store 尚未初始化的情况。
      }
      message.warning(payload?.reason || '您已被强制下线，请重新登录');
      const redirect = encodeURIComponent(window.location.pathname + window.location.search);
      window.location.href = `/login?redirect=${redirect}`;
    },
    disconnect() {
      if (retryTimer) {
        clearTimeout(retryTimer);
        retryTimer = null;
      }
      retryCount = 0;
      this.connected = false;
      this.starting = false;
      stopRealtimeConnection();
    },
    reset() {
      this.disconnect();
      this.unreadCount = 0;
      this.forcedLogoutHandled = false;
    },
  },
});
