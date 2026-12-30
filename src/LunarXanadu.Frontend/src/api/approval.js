/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/approval.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import http from './http';

// 方法说明：getApprovalFlows —— 获取审批 Flows
export const getApprovalFlows = (params) => http.get('/approval/flows', { params });
// 方法说明：getEnabledApprovalFlows —— 获取已启用审批 Flows
export const getEnabledApprovalFlows = () => http.get('/approval/flows/enabled');
// 方法说明：getApprovalFlow —— 获取审批流程
export const getApprovalFlow = (id) => http.get(`/approval/flows/${id}`);
// 方法说明：createApprovalFlow —— 创建审批流程
export const createApprovalFlow = (data) => http.post('/approval/flows', data);
// 方法说明：updateApprovalFlow —— 更新审批流程
export const updateApprovalFlow = (id, data) => http.put(`/approval/flows/${id}`, data);
// 方法说明：deleteApprovalFlow —— 删除审批流程
export const deleteApprovalFlow = (id) => http.delete(`/approval/flows/${id}`);
// 方法说明：startApproval —— 启动审批
export const startApproval = (data) => http.post('/approval/instances', data);
// 方法说明：getMyApprovals —— 获取 My Approvals
export const getMyApprovals = (params) => http.get('/approval/instances/mine', { params });
// 方法说明：getApprovalDetail —— 获取审批详情数据
export const getApprovalDetail = (id) => http.get(`/approval/instances/${id}`);
// 方法说明：withdrawApproval —— withdraw 审批
export const withdrawApproval = (id) => http.post(`/approval/instances/${id}/withdraw`);
// 方法说明：getMyApprovalTasks —— 获取 My 审批任务
export const getMyApprovalTasks = (params) => http.get('/approval/tasks/mine', { params });
// 方法说明：handleApprovalTask —— 处理审批任务
export const handleApprovalTask = (id, data) => http.post(`/approval/tasks/${id}/handle`, data);
// 方法说明：transferApprovalTask —— transfer 审批任务
export const transferApprovalTask = (id, data) => http.post(`/approval/tasks/${id}/transfer`, data);
// 方法说明：addSignApprovalTask —— 新增签名审批任务
export const addSignApprovalTask = (id, data) => http.post(`/approval/tasks/${id}/add-sign`, data);
