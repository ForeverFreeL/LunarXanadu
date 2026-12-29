import http from './http';

// Users
export const getUsers = (params) => http.get('/system/users', { params });
export const getUser = (id) => http.get(`/system/users/${id}`);
export const createUser = (data) => http.post('/system/users', data);
export const updateUser = (id, data) => http.put(`/system/users/${id}`, data);
export const deleteUser = (id) => http.delete(`/system/users/${id}`);
export const resetUserPassword = (id, data) => http.post(`/system/users/${id}/reset-password`, data);
export const assignUserRoles = (id, data) => http.put(`/system/users/${id}/roles`, data);
export const updateUserStatus = (id, data) => http.put(`/system/users/${id}/status`, data);
export const exportUsers = (params) => http.get('/system/users/export', { params, responseType: 'blob' });
export const importUsers = (file) => {
  const formData = new FormData();
  formData.append('file', file);
  return http.post('/system/users/import', formData);
};

// Roles
export const getRoles = (params) => http.get('/system/roles', { params });
export const getAllRoles = () => http.get('/system/roles/all');
export const getRole = (id) => http.get(`/system/roles/${id}`);
export const createRole = (data) => http.post('/system/roles', data);
export const updateRole = (id, data) => http.put(`/system/roles/${id}`, data);
export const deleteRole = (id) => http.delete(`/system/roles/${id}`);
export const assignRoleMenus = (id, data) => http.put(`/system/roles/${id}/menus`, data);

// Menus
export const getMenuTree = () => http.get('/system/menus/tree');
export const getMenu = (id) => http.get(`/system/menus/${id}`);
export const createMenu = (data) => http.post('/system/menus', data);
export const updateMenu = (id, data) => http.put(`/system/menus/${id}`, data);
export const deleteMenu = (id) => http.delete(`/system/menus/${id}`);

// Orgs
export const getOrgTree = () => http.get('/system/orgs/tree');
export const getOrg = (id) => http.get(`/system/orgs/${id}`);
export const createOrg = (data) => http.post('/system/orgs', data);
export const updateOrg = (id, data) => http.put(`/system/orgs/${id}`, data);
export const deleteOrg = (id) => http.delete(`/system/orgs/${id}`);

// Positions
export const getPositions = (params) => http.get('/system/positions', { params });
export const getAllPositions = () => http.get('/system/positions/all');
export const getPosition = (id) => http.get(`/system/positions/${id}`);
export const createPosition = (data) => http.post('/system/positions', data);
export const updatePosition = (id, data) => http.put(`/system/positions/${id}`, data);
export const deletePosition = (id) => http.delete(`/system/positions/${id}`);

// Dictionaries
export const getDictTypes = (params) => http.get('/system/dicts/types', { params });
export const getAllDictTypes = () => http.get('/system/dicts/types/all');
export const getDictType = (id) => http.get(`/system/dicts/types/${id}`);
export const createDictType = (data) => http.post('/system/dicts/types', data);
export const updateDictType = (id, data) => http.put(`/system/dicts/types/${id}`, data);
export const deleteDictType = (id) => http.delete(`/system/dicts/types/${id}`);
export const getDictDataList = (params) => http.get('/system/dicts/data', { params });
export const getDictData = (id) => http.get(`/system/dicts/data/${id}`);
export const createDictData = (data) => http.post('/system/dicts/data', data);
export const updateDictData = (id, data) => http.put(`/system/dicts/data/${id}`, data);
export const deleteDictData = (id) => http.delete(`/system/dicts/data/${id}`);

// Configs
export const getConfigs = (params) => http.get('/system/configs', { params });
export const getConfig = (id) => http.get(`/system/configs/${id}`);
export const createConfig = (data) => http.post('/system/configs', data);
export const updateConfig = (id, data) => http.put(`/system/configs/${id}`, data);
export const deleteConfig = (id) => http.delete(`/system/configs/${id}`);

// Files
export const getFiles = (params) => http.get('/system/files', { params });
export const uploadFile = (file) => {
  const formData = new FormData();
  formData.append('file', file);
  return http.post('/system/files/upload', formData);
};
export const downloadFile = (id) =>
  http.get(`/system/files/${id}/download`, { responseType: 'blob' });
export const deleteFile = (id) => http.delete(`/system/files/${id}`);

// Logs
export const getLoginLogs = (params) => http.get('/system/logs/login', { params });
export const exportLoginLogs = (params) => http.get('/system/logs/login/export', { params, responseType: 'blob' });
export const clearLoginLogs = () => http.delete('/system/logs/login');
export const getOperationLogs = (params) => http.get('/system/logs/operation', { params });
export const exportOperationLogs = (params) => http.get('/system/logs/operation/export', { params, responseType: 'blob' });
export const clearOperationLogs = () => http.delete('/system/logs/operation');

// Code Generator
export const getCodeGenTables = () => http.get('/codegen/tables');
export const getCodeGenColumns = (tableName) => http.get(`/codegen/tables/${encodeURIComponent(tableName)}/columns`);
export const getCodeGenHistory = () => http.get('/codegen/history');
export const generateCode = (data) => http.post('/codegen/generate', data);

// Platform Tools
export const generatePlatformIds = (count = 1) => http.get('/system/platform/id', { params: { count } });
export const testRemoteHttp = (data) => http.post('/system/platform/remote-http/test', data);
