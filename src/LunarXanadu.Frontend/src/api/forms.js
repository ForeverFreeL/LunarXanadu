/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/forms.js
 * 模块职责：在线表单模块接口封装，对应后端在线表单定义与表单数据控制器。
 * 主要功能：表单定义的查询/启用列表/详情/增删改查，以及表单业务数据的提交、更新、删除、分页查询与导出。
 */
import http from './http';

/**
 * 分页查询在线表单定义列表。
 * @param {object} [params] 分页与筛选参数
 */
export const getForms = (params) => http.get('/system/forms', { params });
/**
 * 获取所有已启用状态的表单定义，供业务填写入口选择。
 */
export const getEnabledForms = () => http.get('/system/forms/enabled');
/**
 * 查询单个表单定义详情（字段结构、校验规则等）。
 * @param {string|number} id 表单定义 ID
 */
export const getForm = (id) => http.get(`/system/forms/${id}`);
/**
 * 新建在线表单定义。
 * @param {object} data 表单结构配置
 */
export const createForm = (data) => http.post('/system/forms', data);
/**
 * 更新指定表单定义。
 * @param {string|number} id 表单定义 ID
 * @param {object} data 表单结构配置
 */
export const updateForm = (id, data) => http.put(`/system/forms/${id}`, data);
/**
 * 删除指定表单定义。
 * @param {string|number} id 表单定义 ID
 */
export const deleteForm = (id) => http.delete(`/system/forms/${id}`);
/**
 * 为指定表单提交一条业务数据（data 包装在请求体 { data } 中）。
 * @param {string|number} id 表单定义 ID
 * @param {object} data 表单字段值数据
 */
export const submitFormData = (id, data) => http.post(`/system/forms/${id}/data`, { data });
/**
 * 更新已提交的表单业务数据记录。
 * @param {string|number} id 表单数据记录 ID（非表单定义 ID）
 * @param {object} data 新的字段值数据
 */
export const updateFormData = (id, data) => http.put(`/system/forms/data/${id}`, { data });
/**
 * 删除指定表单业务数据记录。
 * @param {string|number} id 表单数据记录 ID
 */
export const deleteFormData = (id) => http.delete(`/system/forms/data/${id}`);
/**
 * 按筛选条件导出表单业务数据为 Excel 文件流（blob）。
 * @param {object} [params] 表单与数据筛选条件
 */
export const exportFormData = (params) => http.get('/system/forms/data/export', { params, responseType: 'blob' });
/**
 * 分页查询表单业务数据记录列表。
 * @param {object} [params] 表单标识、分页与筛选条件
 */
export const getFormDataList = (params) => http.get('/system/forms/data', { params });

// 运行时获取在线表单定义：供菜单关联的在线表单页面与按钮弹窗加载表单内容
export const getRuntimeForm = (formId) => http.get(`/system/forms/runtime/${formId}`);
// 运行时提交在线表单数据：供菜单关联的在线表单页面与按钮弹窗提交表单
export const submitRuntimeFormData = (formId, data) => http.post(`/system/forms/runtime/${formId}/data`, { data });
