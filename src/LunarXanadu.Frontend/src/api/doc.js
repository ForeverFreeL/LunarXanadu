/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/doc.js
 * 模块职责：文档中心接口封装（对应后端 DocumentsController，路由 /api/doc）。
 * 主要功能：分类树与修改记录、标签、文档分页与增删改、回收站恢复/彻底删除、批量操作与下载、
 *           文档权限、分享链接、统计报表以及公开分享匿名访问接口。
 */
import http from './http';

// 分类树与修改记录
export const getDocCategories = () => http.get('/doc/categories');
export const createDocCategory = (data) => http.post('/doc/categories', data);
export const updateDocCategory = (id, data) => http.put(`/doc/categories/${id}`, data);
export const deleteDocCategory = (id) => http.delete(`/doc/categories/${id}`);
export const getDocCategoryLogs = (id) => http.get(`/doc/categories/${id}/logs`);

// 标签
export const getDocTags = () => http.get('/doc/tags');
export const createDocTag = (data) => http.post('/doc/tags', data);
export const updateDocTag = (id, data) => http.put(`/doc/tags/${id}`, data);
export const deleteDocTag = (id) => http.delete(`/doc/tags/${id}`);

// 文档列表与详情
export const getDocs = (params) => http.get('/doc/documents', { params });
export const getDoc = (id) => http.get(`/doc/documents/${id}`);
export const createDoc = (data) => http.post('/doc/documents', data);
export const updateDoc = (id, data) => http.put(`/doc/documents/${id}`, data);
export const deleteDoc = (id) => http.delete(`/doc/documents/${id}`);
export const restoreDoc = (id) => http.post(`/doc/documents/${id}/restore`);
export const purgeDoc = (id) => http.delete(`/doc/documents/${id}/purge`);

// 批量操作
export const batchDeleteDocs = (ids) => http.post('/doc/documents/batch/delete', { ids });
export const batchRestoreDocs = (ids) => http.post('/doc/documents/batch/restore', { ids });
export const batchPurgeDocs = (ids) => http.post('/doc/documents/batch/purge', { ids });
export const batchMoveDocs = (ids, categoryId) => http.post('/doc/documents/batch/move', { ids, categoryId });
export const batchDownloadDocs = (ids) => http.post('/doc/documents/batch/download', { ids }, { responseType: 'blob' });

// 下载与预览
export const downloadDoc = (id) => http.get(`/doc/documents/${id}/download`, { responseType: 'blob' });

// 权限
export const getDocPermissions = (id) => http.get(`/doc/documents/${id}/permissions`);
export const saveDocPermission = (id, data) => http.post(`/doc/documents/${id}/permissions`, data);
export const deleteDocPermission = (permissionId) => http.delete(`/doc/permissions/${permissionId}`);

// 分享
export const getDocShares = (id) => http.get(`/doc/documents/${id}/shares`);
export const createDocShare = (id, data) => http.post(`/doc/documents/${id}/shares`, data);
export const cancelDocShare = (shareId) => http.delete(`/doc/shares/${shareId}`);

// 统计
export const getDocStats = () => http.get('/doc/stats');

// 公开分享匿名访问
export const getPublicDocShare = (code) => http.get(`/doc/public/${code}`);
export const getPublicDocShareBlob = (code, action, password) =>
  http.get(`/doc/public/${code}/${action}`, { params: password ? { password } : {}, responseType: 'blob' });
