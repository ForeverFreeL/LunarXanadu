/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/system.js
 * 功能概述：Vue 3 管理端页面、组件与接口封装。
 */
import http from './http';

// Users
export const getUsers = (params) => http.get('/system/users', { params });
// 方法说明：getUser —— 获取用户
export const getUser = (id) => http.get(`/system/users/${id}`);
// 方法说明：createUser —— 创建用户
export const createUser = (data) => http.post('/system/users', data);
// 方法说明：updateUser —— 更新用户
export const updateUser = (id, data) => http.put(`/system/users/${id}`, data);
// 方法说明：deleteUser —— 删除用户
export const deleteUser = (id) => http.delete(`/system/users/${id}`);
// 方法说明：resetUserPassword —— 重置用户密码
export const resetUserPassword = (id, data) => http.post(`/system/users/${id}/reset-password`, data);
// 方法说明：assignUserRoles —— assign 用户角色
export const assignUserRoles = (id, data) => http.put(`/system/users/${id}/roles`, data);
// 方法说明：updateUserStatus —— 更新用户状态
export const updateUserStatus = (id, data) => http.put(`/system/users/${id}/status`, data);
// 方法说明：exportUsers —— 导出用户
export const exportUsers = (params) => http.get('/system/users/export', { params, responseType: 'blob' });
// 方法说明：importUsers —— 导入用户
export const importUsers = (file) => {
  const formData = new FormData();
  formData.append('file', file);
  return http.post('/system/users/import', formData);
};

// Roles
export const getRoles = (params) => http.get('/system/roles', { params });
// 方法说明：getAllRoles —— 获取全部角色
export const getAllRoles = () => http.get('/system/roles/all');
// 方法说明：getRole —— 获取角色
export const getRole = (id) => http.get(`/system/roles/${id}`);
// 方法说明：createRole —— 创建角色
export const createRole = (data) => http.post('/system/roles', data);
// 方法说明：updateRole —— 更新角色
export const updateRole = (id, data) => http.put(`/system/roles/${id}`, data);
// 方法说明：deleteRole —— 删除角色
export const deleteRole = (id) => http.delete(`/system/roles/${id}`);
// 方法说明：assignRoleMenus —— assign 角色菜单
export const assignRoleMenus = (id, data) => http.put(`/system/roles/${id}/menus`, data);

// Menus
export const getMenuTree = () => http.get('/system/menus/tree');
// 方法说明：getMenu —— 获取菜单
export const getMenu = (id) => http.get(`/system/menus/${id}`);
// 方法说明：createMenu —— 创建菜单
export const createMenu = (data) => http.post('/system/menus', data);
// 方法说明：updateMenu —— 更新菜单
export const updateMenu = (id, data) => http.put(`/system/menus/${id}`, data);
// 方法说明：deleteMenu —— 删除菜单
export const deleteMenu = (id) => http.delete(`/system/menus/${id}`);

// Orgs
export const getOrgTree = () => http.get('/system/orgs/tree');
// 方法说明：getOrg —— 获取机构
export const getOrg = (id) => http.get(`/system/orgs/${id}`);
// 方法说明：createOrg —— 创建机构
export const createOrg = (data) => http.post('/system/orgs', data);
// 方法说明：updateOrg —— 更新机构
export const updateOrg = (id, data) => http.put(`/system/orgs/${id}`, data);
// 方法说明：deleteOrg —— 删除机构
export const deleteOrg = (id) => http.delete(`/system/orgs/${id}`);

// Positions
export const getPositions = (params) => http.get('/system/positions', { params });
// 方法说明：getAllPositions —— 获取全部 Positions
export const getAllPositions = () => http.get('/system/positions/all');
// 方法说明：getPosition —— 获取 Position
export const getPosition = (id) => http.get(`/system/positions/${id}`);
// 方法说明：createPosition —— 创建 Position
export const createPosition = (data) => http.post('/system/positions', data);
// 方法说明：updatePosition —— 更新 Position
export const updatePosition = (id, data) => http.put(`/system/positions/${id}`, data);
// 方法说明：deletePosition —— 删除 Position
export const deletePosition = (id) => http.delete(`/system/positions/${id}`);

// Dictionaries
export const getDictTypes = (params) => http.get('/system/dicts/types', { params });
// 方法说明：getAllDictTypes —— 获取全部字典类型
export const getAllDictTypes = () => http.get('/system/dicts/types/all');
// 方法说明：getDictType —— 获取字典类型
export const getDictType = (id) => http.get(`/system/dicts/types/${id}`);
// 方法说明：createDictType —— 创建字典类型
export const createDictType = (data) => http.post('/system/dicts/types', data);
// 方法说明：updateDictType —— 更新字典类型
export const updateDictType = (id, data) => http.put(`/system/dicts/types/${id}`, data);
// 方法说明：deleteDictType —— 删除字典类型
export const deleteDictType = (id) => http.delete(`/system/dicts/types/${id}`);
// 方法说明：getDictDataList —— 获取字典数据列表
export const getDictDataList = (params) => http.get('/system/dicts/data', { params });
// 方法说明：getDictData —— 获取字典数据
export const getDictData = (id) => http.get(`/system/dicts/data/${id}`);
// 方法说明：createDictData —— 创建字典数据
export const createDictData = (data) => http.post('/system/dicts/data', data);
// 方法说明：updateDictData —— 更新字典数据
export const updateDictData = (id, data) => http.put(`/system/dicts/data/${id}`, data);
// 方法说明：deleteDictData —— 删除字典数据
export const deleteDictData = (id) => http.delete(`/system/dicts/data/${id}`);

// Configs
export const getConfigs = (params) => http.get('/system/configs', { params });
// 方法说明：getConfig —— 获取配置
export const getConfig = (id) => http.get(`/system/configs/${id}`);
// 方法说明：createConfig —— 创建配置
export const createConfig = (data) => http.post('/system/configs', data);
// 方法说明：updateConfig —— 更新配置
export const updateConfig = (id, data) => http.put(`/system/configs/${id}`, data);
// 方法说明：deleteConfig —— 删除配置
export const deleteConfig = (id) => http.delete(`/system/configs/${id}`);

// Files
export const getFiles = (params) => http.get('/system/files', { params });
// 方法说明：uploadFile —— 上传文件
export const uploadFile = (file) => {
  const formData = new FormData();
  formData.append('file', file);
  return http.post('/system/files/upload', formData);
};
// 方法说明：downloadFile —— 下载文件
export const downloadFile = (id) =>
  http.get(`/system/files/${id}/download`, { responseType: 'blob' });
// 方法说明：deleteFile —— 删除文件
export const deleteFile = (id) => http.delete(`/system/files/${id}`);

// Logs
export const getLoginLogs = (params) => http.get('/system/logs/login', { params });
// 方法说明：exportLoginLogs —— 导出登录日志
export const exportLoginLogs = (params) => http.get('/system/logs/login/export', { params, responseType: 'blob' });
// 方法说明：clearLoginLogs —— 清空登录日志
export const clearLoginLogs = () => http.delete('/system/logs/login');
// 方法说明：getOperationLogs —— 获取操作日志
export const getOperationLogs = (params) => http.get('/system/logs/operation', { params });
// 方法说明：exportOperationLogs —— 导出操作日志
export const exportOperationLogs = (params) => http.get('/system/logs/operation/export', { params, responseType: 'blob' });
// 方法说明：clearOperationLogs —— 清空操作日志
export const clearOperationLogs = () => http.delete('/system/logs/operation');

// Code Generator
export const getCodeGenTables = () => http.get('/codegen/tables');
// 方法说明：getCodeGenColumns —— 获取编码 Gen 表格列
export const getCodeGenColumns = (tableName) => http.get(`/codegen/tables/${encodeURIComponent(tableName)}/columns`);
// 方法说明：getCodeGenHistory —— 获取编码 Gen 历史
export const getCodeGenHistory = () => http.get('/codegen/history');
// 方法说明：generateCode —— 生成编码
export const generateCode = (data) => http.post('/codegen/generate', data);

// Platform Tools
export const generatePlatformIds = (count = 1) => http.get('/system/platform/id', { params: { count } });
// 方法说明：testRemoteHttp —— 测试 Remote http
export const testRemoteHttp = (data) => http.post('/system/platform/remote-http/test', data);
