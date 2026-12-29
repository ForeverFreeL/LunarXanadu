import http from './http';

export const getApprovalFlows = (params) => http.get('/approval/flows', { params });
export const getEnabledApprovalFlows = () => http.get('/approval/flows/enabled');
export const getApprovalFlow = (id) => http.get(`/approval/flows/${id}`);
export const createApprovalFlow = (data) => http.post('/approval/flows', data);
export const updateApprovalFlow = (id, data) => http.put(`/approval/flows/${id}`, data);
export const deleteApprovalFlow = (id) => http.delete(`/approval/flows/${id}`);
export const startApproval = (data) => http.post('/approval/instances', data);
export const getMyApprovals = (params) => http.get('/approval/instances/mine', { params });
export const getApprovalDetail = (id) => http.get(`/approval/instances/${id}`);
export const withdrawApproval = (id) => http.post(`/approval/instances/${id}/withdraw`);
export const getMyApprovalTasks = (params) => http.get('/approval/tasks/mine', { params });
export const handleApprovalTask = (id, data) => http.post(`/approval/tasks/${id}/handle`, data);
export const transferApprovalTask = (id, data) => http.post(`/approval/tasks/${id}/transfer`, data);
export const addSignApprovalTask = (id, data) => http.post(`/approval/tasks/${id}/add-sign`, data);
