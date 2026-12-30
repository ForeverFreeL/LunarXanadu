/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/realtime.js
 * 模块职责：SignalR 实时通知连接管理工具，与后端 /hubs/notifications 通知中心建立长连接，
 * 为页头未读消息角标、新公告/新消息提醒以及强制下线通知提供推送通道。
 * 关键设计：模块内维护单例 connection 与 startPromise，避免重复建立连接；断线由 SignalR 自动重连，
 * 连接关闭或启动失败时通过 onStateChange 回调通知上层 store 更新连接状态与重试策略。
 */
import * as signalR from '@microsoft/signalr';
import { ACCESS_TOKEN_KEY } from '../api/http';

// 通知中心 Hub 地址：优先读取 VITE_HUB_URL，未配置时使用同源 /hubs/notifications。
const HUB_URL = import.meta.env.VITE_HUB_URL || '/hubs/notifications';

// 当前全局唯一的 SignalR 连接实例；停止连接时置空。
let connection = null;
// 连接启动过程中的 Promise，用于并发调用 startRealtimeConnection 时复用同一次启动。
let startPromise = null;

/**
 * 判断当前实时连接是否处于已连接、连接中或自动重连中（即“活跃”状态）。
 * 用于防止重复启动连接。
 * @returns {boolean} 连接是否活跃
 */
export function isRealtimeActive() {
  if (!connection) {
    return false;
  }
  return (
    connection.state === signalR.HubConnectionState.Connected ||
    connection.state === signalR.HubConnectionState.Connecting ||
    connection.state === signalR.HubConnectionState.Reconnecting
  );
}

/**
 * 创建并配置 SignalR 连接，同时注册服务端推送事件与连接生命周期回调。
 * 关键配置：
 * - accessTokenFactory 每次握手/重连时实时读取 localStorage 中的最新访问令牌；
 * - withCredentials: false，避免跨域场景下 Cookie 凭证模式与 Bearer 令牌冲突；
 * - withAutomaticReconnect([0, 2000, 5000, 10000])：断线后按 0/2/5/10 秒间隔自动重试；
 * - 监听 NoticePublished、MessageCreated、ForceLogout 三类服务端事件并转发给传入处理器。
 * @param {object} [handlers] 事件回调集合：onNoticePublished/onMessageCreated/onForceLogout/onStateChange/onReconnected
 * @returns {object} 新建的 SignalR HubConnection 实例
 */
export function createRealtimeConnection(handlers = {}) {
  const conn = new signalR.HubConnectionBuilder()
    .withUrl(HUB_URL, {
      accessTokenFactory: () => localStorage.getItem(ACCESS_TOKEN_KEY) || '',
      withCredentials: false,
    })
    .withAutomaticReconnect([0, 2000, 5000, 10000])
    .configureLogging(signalR.LogLevel.Warning)
    .build();

  conn.on('NoticePublished', (payload) => handlers.onNoticePublished?.(payload));
  conn.on('MessageCreated', (payload) => handlers.onMessageCreated?.(payload));
  conn.on('ForceLogout', (payload) => handlers.onForceLogout?.(payload));

  // 自动重连开始/连接关闭时通知上层已断开；重连成功时同步已连接状态并触发数据补偿回调（如重新拉取未读数）。
  conn.onreconnecting(() => handlers.onStateChange?.(false));
  conn.onreconnected(() => {
    handlers.onStateChange?.(true);
    handlers.onReconnected?.();
  });
  conn.onclose(() => handlers.onStateChange?.(false));

  return conn;
}

/**
 * 启动全局实时通知连接。
 * 若已有活跃连接则直接复用其启动 Promise（或已解析的连接）；否则创建新连接并启动。
 * 启动失败时回调 onStateChange(false) 并向调用方抛出异常，由 notification store 决定重试。
 * 启动 Promise 在 finally 中清空，允许后续重新连接。
 * @param {object} [handlers] 实时事件回调集合
 * @returns {Promise<object>} 连接成功后的 HubConnection 实例
 */
export function startRealtimeConnection(handlers = {}) {
  if (isRealtimeActive()) {
    return startPromise || Promise.resolve(connection);
  }

  connection = createRealtimeConnection(handlers);
  const current = connection;
  startPromise = current
    .start()
    .then(() => {
      handlers.onStateChange?.(true);
      return current;
    })
    .catch((error) => {
      handlers.onStateChange?.(false);
      throw error;
    })
    .finally(() => {
      startPromise = null;
    });
  return startPromise;
}

/**
 * 停止并销毁全局实时通知连接（退出登录、强制下线或布局卸载时调用）。
 * 先清空模块内的 connection/startPromise 引用再异步停止，避免 stop 过程中触发重连或竞态；
 * 忽略连接尚未建立完成等关闭异常。
 */
export async function stopRealtimeConnection() {
  const current = connection;
  connection = null;
  startPromise = null;
  if (!current) {
    return;
  }
  try {
    await current.stop();
  } catch {
    // 忽略连接关闭时的异常，例如连接尚未建立完成。
  }
}
