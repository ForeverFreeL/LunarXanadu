/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/realtime.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import http from './http';

// 公告管理
export const getNotices = (params) => http.get('/system/notices', { params });
// 方法说明：getNotice —— 获取公告
export const getNotice = (id) => http.get(`/system/notices/${id}`);
// 方法说明：createNotice —— 创建公告
export const createNotice = (data) => http.post('/system/notices', data);
// 方法说明：updateNotice —— 更新公告
export const updateNotice = (id, data) => http.put(`/system/notices/${id}`, data);
// 方法说明：deleteNotice —— 删除公告
export const deleteNotice = (id) => http.delete(`/system/notices/${id}`);
// 方法说明：publishNotice —— 发布公告
export const publishNotice = (id) => http.post(`/system/notices/${id}/publish`);
// 方法说明：closeNotice —— 关闭公告
export const closeNotice = (id) => http.post(`/system/notices/${id}/close`);

// 站内消息
export const getMyMessages = (params) => http.get('/system/messages/my', { params });
// 方法说明：getUnreadMessageCount —— 获取 Unread 消息数量
export const getUnreadMessageCount = () => http.get('/system/messages/unread-count');
// 方法说明：markMessageRead —— mark 消息读取
export const markMessageRead = (id) => http.post(`/system/messages/${id}/read`);
// 方法说明：markAllMessagesRead —— mark 全部消息读取
export const markAllMessagesRead = () => http.post('/system/messages/read-all');
// 方法说明：deleteMyMessage —— 删除 My 消息
export const deleteMyMessage = (id) => http.delete(`/system/messages/${id}`);
// 方法说明：getMessageReceivers —— 获取消息 Receivers
export const getMessageReceivers = (keyword) =>
  http.get('/system/messages/receivers', { params: keyword ? { keyword } : {} });
// 方法说明：sendMessage —— 发送消息
export const sendMessage = (data) => http.post('/system/messages/send', data);
// 方法说明：resendMessage —— 重新发送历史消息（生成新的未读消息）
export const resendMessage = (id) => http.post(`/system/messages/${id}/resend`);

// 在线用户
export const getOnlineSessions = (params) => http.get('/system/online', { params });
// 方法说明：forceLogoutSession —— force 退出登录 Session
export const forceLogoutSession = (sessionId) =>
  http.delete(`/system/online/${encodeURIComponent(sessionId)}`);
