/**
 * 文件说明：src/LunarXanadu.Frontend/src/stores/notification.js
 * 模块职责：实时通知状态仓库（Pinia），负责未读消息计数、SignalR 连接生命周期与强制下线处理。
 * 主要功能：
 * - loadUnreadCount：请求后端未读消息数并更新页头角标；
 * - connect：建立实时连接，收到新公告/新消息时累加未读数并弹出提示；连接失败时按 5 秒间隔最多重试 3 次；
 * - handleForceLogout：收到服务端强制下线事件后停止连接、清理认证与用户 store 并跳转登录；
 * - disconnect/reset：退出登录或布局卸载时断开连接并重置状态。
 * 模块级 retryTimer/retryCount 用于跨组件共享重试计时与次数限制。
 */
import { defineStore } from 'pinia';
import { message } from 'ant-design-vue';
import { clearAuthStorage } from '../api/http';
import { getUnreadMessageCount } from '../api/realtime';
import { startRealtimeConnection, stopRealtimeConnection } from '../utils/realtime';
import { useUserStore } from './user';

// 与 http.js 一致的访问令牌存储键，用于判断当前是否处于已登录状态。
const ACCESS_TOKEN_KEY = 'lunarxanadu_access_token';
// 连接失败后的重试定时器句柄，非空表示已有待执行的重试。
let retryTimer = null;
// 已进行的自动重试次数，连接成功后重置，达到 3 次后不再自动重试。
let retryCount = 0;

export const useNotificationStore = defineStore('notification', {
  state: () => ({
    // 当前用户未读站内消息数量，驱动页头消息铃铛角标与消息抽屉统计。
    unreadCount: 0,
    // SignalR 实时连接是否已建立并可用。
    connected: false,
    // 是否正在建立实时连接，防止 connect 被并发重复调用。
    starting: false,
    // 是否已处理过强制下线事件，置位后阻止后续拉取/重连/重复下线处理。
    forcedLogoutHandled: false,
  }),
  actions: {
    /**
     * 从后端刷新当前用户未读消息数量。
     * 未登录或已处理强制下线时直接跳过；请求失败时静默忽略（令牌失效由 http 拦截器统一跳转登录）。
     */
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
    /**
     * 建立实时通知连接并注册推送处理逻辑。
     * 防重入：正在启动、已连接或已强制下线时直接返回；未登录（无访问令牌）时不建立连接。
     * 推送处理：
     * - 新公告（NoticePublished）/新消息（MessageCreated）：未读数 +1 并弹出 info 提示；
     * - 强制下线（ForceLogout）：交给 handleForceLogout 清理登录态；
     * - 连接状态变化：同步 connected 标记；
     * - 自动重连成功：重新拉取未读数，补偿断线期间可能丢失的推送。
     * 启动失败时标记未连接并按 5 秒间隔安排自动重试（最多 3 次）。
     */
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
    /**
     * 安排一次延迟 5 秒的连接重试。
     * 已有待执行重试、重试次数达到 3 次、已强制下线或已无访问令牌时不再安排。
     */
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
    /**
     * 处理服务端推送的强制下线事件（如管理员踢下线、账号被禁用、会话过期）。
     * 幂等处理：forcedLogoutHandled 防止重复执行；随后取消重试定时器、重置未读数、断开连接、
     * 清理 http 层令牌与 user store 状态，提示下线原因并携带当前路径重定向到登录页。
     * @param {object} [payload] 服务端推送载荷，reason 为下线原因说明
     */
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
    /**
     * 断开实时连接并清理重试状态（不重置 forcedLogoutHandled），用于正常退出登录或布局卸载时释放资源。
     */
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
    /**
     * 完整重置通知仓库状态：断开连接、清零未读数并解除强制下线标记，使下次登录可重新连接。
     */
    reset() {
      this.disconnect();
      this.unreadCount = 0;
      this.forcedLogoutHandled = false;
    },
  },
});
