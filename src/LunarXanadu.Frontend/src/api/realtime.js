/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/realtime.js
 * 模块职责：站内实时通知与在线会话相关后端接口封装，对应后端公告、站内消息与在线用户控制器。
 * 主要功能：系统公告的增删改查/发布/关闭；当前用户站内消息分页、未读数、单条/全部已读、删除、发送与重发；
 * 在线会话列表查询与强制下线。页头消息抽屉和公告/消息管理页均调用本模块。
 */
import http from './http';

// 公告管理：分页查询系统公告列表。
export const getNotices = (params) => http.get('/system/notices', { params });
/**
 * 查询单条公告详情。
 * @param {string|number} id 公告 ID
 */
export const getNotice = (id) => http.get(`/system/notices/${id}`);
/**
 * 新建公告。
 * @param {object} data 公告标题、正文、目标范围与发布时间等
 */
export const createNotice = (data) => http.post('/system/notices', data);
/**
 * 更新指定公告。
 * @param {string|number} id 公告 ID
 * @param {object} data 公告内容
 */
export const updateNotice = (id, data) => http.put(`/system/notices/${id}`, data);
/**
 * 删除指定公告。
 * @param {string|number} id 公告 ID
 */
export const deleteNotice = (id) => http.delete(`/system/notices/${id}`);
/**
 * 发布指定公告，发布后可能通过 SignalR 向在线用户推送。
 * @param {string|number} id 公告 ID
 */
export const publishNotice = (id) => http.post(`/system/notices/${id}/publish`);
/**
 * 关闭（下线）已发布的公告。
 * @param {string|number} id 公告 ID
 */
export const closeNotice = (id) => http.post(`/system/notices/${id}/close`);

// 站内消息：分页查询当前登录用户的站内消息（收件箱）。
export const getMyMessages = (params) => http.get('/system/messages/my', { params });
/**
 * 获取当前用户未读站内消息数量，用于页头消息铃铛角标。
 */
export const getUnreadMessageCount = () => http.get('/system/messages/unread-count');
/**
 * 将指定站内消息标记为已读。
 * @param {string|number} id 消息 ID
 */
export const markMessageRead = (id) => http.post(`/system/messages/${id}/read`);
/**
 * 将当前用户全部未读消息批量标记为已读。
 */
export const markAllMessagesRead = () => http.post('/system/messages/read-all');
/**
 * 删除当前用户收件箱中的指定消息。
 * @param {string|number} id 消息 ID
 */
export const deleteMyMessage = (id) => http.delete(`/system/messages/${id}`);
/**
 * 按关键字搜索可作为消息接收人的用户列表。
 * @param {string} [keyword] 用户名/账号关键字；为空时不带关键词查询
 */
export const getMessageReceivers = (keyword) =>
  http.get('/system/messages/receivers', { params: keyword ? { keyword } : {} });
/**
 * 向指定接收人发送站内消息。
 * @param {object} data 接收人、标题与正文
 */
export const sendMessage = (data) => http.post('/system/messages/send', data);
/**
 * 重发一条历史消息：后端会生成新的未读消息记录，而非修改原消息。
 * @param {string|number} id 被重发的历史消息 ID
 */
export const resendMessage = (id) => http.post(`/system/messages/${id}/resend`);

// 在线用户：分页查询当前在线会话列表。
export const getOnlineSessions = (params) => http.get('/system/online', { params });
/**
 * 强制指定在线会话下线（后端会清理会话并可通过实时通道通知被踢用户）。
 * 会话 ID 可能包含特殊字符，因此使用 encodeURIComponent 编码后再拼入路径。
 * @param {string} sessionId 在线会话标识
 */
export const forceLogoutSession = (sessionId) =>
  http.delete(`/system/online/${encodeURIComponent(sessionId)}`);
/**
 * 查询登录 IP 黑名单列表，可按 IP、原因或操作人关键字过滤。
 * @param {object} [params] 查询参数，支持 { keyword }
 */
export const getIpBlacklist = (params) => http.get('/system/online/blacklist', { params });
/**
 * 拉黑指定 IP：拉黑后该 IP 无法登录，且该 IP 现有在线会话会被强制下线。
 * @param {object} data { ip, reason }
 */
export const addIpBlacklist = (data) => http.post('/system/online/blacklist', data);
/**
 * 取消拉黑指定 IP，取消后该 IP 可重新登录系统。
 * @param {string} ip 待解除拉黑的 IP 地址
 */
export const removeIpBlacklist = (ip) => http.delete('/system/online/blacklist', { params: { ip } });
