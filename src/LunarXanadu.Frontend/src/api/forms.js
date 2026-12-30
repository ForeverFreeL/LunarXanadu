/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/forms.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import http from './http';

// 方法说明：getForms —— 获取表单
export const getForms = (params) => http.get('/system/forms', { params });
// 方法说明：getEnabledForms —— 获取已启用表单
export const getEnabledForms = () => http.get('/system/forms/enabled');
// 方法说明：getForm —— 获取表单数据
export const getForm = (id) => http.get(`/system/forms/${id}`);
// 方法说明：createForm —— 创建表单数据
export const createForm = (data) => http.post('/system/forms', data);
// 方法说明：updateForm —— 更新表单数据
export const updateForm = (id, data) => http.put(`/system/forms/${id}`, data);
// 方法说明：deleteForm —— 删除表单数据
export const deleteForm = (id) => http.delete(`/system/forms/${id}`);
// 方法说明：submitFormData —— submit 表单数据数据
export const submitFormData = (id, data) => http.post(`/system/forms/${id}/data`, { data });
// 方法说明：updateFormData —— 更新表单数据数据
export const updateFormData = (id, data) => http.put(`/system/forms/data/${id}`, { data });
// 方法说明：deleteFormData —— 删除表单数据数据
export const deleteFormData = (id) => http.delete(`/system/forms/data/${id}`);
// 方法说明：exportFormData —— 导出表单数据数据
export const exportFormData = (params) => http.get('/system/forms/data/export', { params, responseType: 'blob' });
// 方法说明：getFormDataList —— 获取表单数据数据列表
export const getFormDataList = (params) => http.get('/system/forms/data', { params });
