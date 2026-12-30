/**
 * 文件说明：src/LunarXanadu.Frontend/src/utils/realtime.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import * as signalR from '@microsoft/signalr';
import { ACCESS_TOKEN_KEY } from '../api/http';

const HUB_URL = import.meta.env.VITE_HUB_URL || '/hubs/notifications';

let connection = null;
let startPromise = null;

// 方法说明：isRealtimeActive —— is Realtime 激活状态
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

// 方法说明：createRealtimeConnection —— 创建 Realtime Connection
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

  conn.onreconnecting(() => handlers.onStateChange?.(false));
  conn.onreconnected(() => {
    handlers.onStateChange?.(true);
    handlers.onReconnected?.();
  });
  conn.onclose(() => handlers.onStateChange?.(false));

  return conn;
}

// 方法说明：startRealtimeConnection —— 启动 Realtime Connection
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

// 方法说明：stopRealtimeConnection —— 停止 Realtime Connection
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
