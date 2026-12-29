import http from './http';

// 公告管理
export const getNotices = (params) => http.get('/system/notices', { params });
export const getNotice = (id) => http.get(`/system/notices/${id}`);
export const createNotice = (data) => http.post('/system/notices', data);
export const updateNotice = (id, data) => http.put(`/system/notices/${id}`, data);
export const deleteNotice = (id) => http.delete(`/system/notices/${id}`);
export const publishNotice = (id) => http.post(`/system/notices/${id}/publish`);
export const closeNotice = (id) => http.post(`/system/notices/${id}/close`);

// 站内消息
export const getMyMessages = (params) => http.get('/system/messages/my', { params });
export const getUnreadMessageCount = () => http.get('/system/messages/unread-count');
export const markMessageRead = (id) => http.post(`/system/messages/${id}/read`);
export const markAllMessagesRead = () => http.post('/system/messages/read-all');
export const deleteMyMessage = (id) => http.delete(`/system/messages/${id}`);
export const getMessageReceivers = (keyword) =>
  http.get('/system/messages/receivers', { params: keyword ? { keyword } : {} });
export const sendMessage = (data) => http.post('/system/messages/send', data);

// 在线用户
export const getOnlineSessions = (params) => http.get('/system/online', { params });
export const forceLogoutSession = (sessionId) =>
  http.delete(`/system/online/${encodeURIComponent(sessionId)}`);
