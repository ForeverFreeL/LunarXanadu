/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/system.js
 * 模块职责：系统管理基础模块接口封装，对应后端用户、角色、菜单、机构、职位、字典、参数配置、
 * 文件管理、登录/操作日志、代码生成器及平台工具等控制器。
 * 主要功能：提供上述资源的增删改查、用户导入导出/重置密码/分配角色/启停状态、
 * 角色分配菜单、文件上传下载、日志导出清空、代码生成表结构与历史查询、平台 ID 与远程 HTTP 测试。
 */
import http from './http';

/**
 * 构造超级管理员跨租户请求配置：传入租户 ID 时附加 X-Tenant-Id 请求头覆盖本地当前租户上下文，
 * 未传入时返回空配置对象，沿用请求拦截器默认的当前登录租户。
 * @param {string|number|undefined} tenantId 目标租户 ID
 * @returns {object} axios 请求配置
 */
const tenantRequestConfig = (tenantId) =>
  tenantId ? { headers: { 'X-Tenant-Id': String(tenantId) } } : {};

// 用户管理：分页查询用户列表。
export const getUsers = (params) => http.get('/system/users', { params });
/**
 * 查询单个用户详情（含角色、机构等信息）。
 * @param {string|number} id 用户 ID
 */
export const getUser = (id) => http.get(`/system/users/${id}`);
/**
 * 创建新用户。
 * @param {object} data 用户账号、姓名、机构与初始密码等
 * @param {string|number} [tenantId] 超级管理员为其他租户创建账号时的目标租户 ID（作为 X-Tenant-Id 请求头）
 */
export const createUser = (data, tenantId) => http.post('/system/users', data, tenantRequestConfig(tenantId));
/**
 * 更新指定用户资料。
 * @param {string|number} id 用户 ID
 * @param {object} data 用户资料
 */
export const updateUser = (id, data) => http.put(`/system/users/${id}`, data);
/**
 * 删除指定用户。
 * @param {string|number} id 用户 ID
 */
export const deleteUser = (id) => http.delete(`/system/users/${id}`);
/**
 * 管理员重置指定用户的登录密码。
 * @param {string|number} id 用户 ID
 * @param {object} data 新密码等参数
 */
export const resetUserPassword = (id, data) => http.post(`/system/users/${id}/reset-password`, data);
/**
 * 为指定用户分配角色集合（覆盖式保存）。
 * @param {string|number} id 用户 ID
 * @param {object} data 角色 ID 列表
 */
export const assignUserRoles = (id, data) => http.put(`/system/users/${id}/roles`, data);
/**
 * 启用或停用指定用户账号。
 * @param {string|number} id 用户 ID
 * @param {object} data 目标状态
 */
export const updateUserStatus = (id, data) => http.put(`/system/users/${id}/status`, data);
/**
 * 按筛选条件导出用户列表为 Excel 文件流（blob）。
 * @param {object} [params] 导出筛选条件
 */
export const exportUsers = (params) => http.get('/system/users/export', { params, responseType: 'blob' });
/**
 * 通过 Excel 文件批量导入用户：将文件包装为 FormData 上传，由后端解析并返回成功/失败明细。
 * @param {File} file 待导入的 .xlsx 文件
 */
export const importUsers = (file) => {
  const formData = new FormData();
  formData.append('file', file);
  return http.post('/system/users/import', formData);
};

// 角色管理：分页查询角色列表。
export const getRoles = (params) => http.get('/system/roles', { params });
/**
 * 获取全部角色（不分页），供用户/角色分配下拉选择。
 * @param {string|number} [tenantId] 超级管理员指定目标租户时附加 X-Tenant-Id，加载该租户的角色选项
 */
export const getAllRoles = (tenantId) => http.get('/system/roles/all', tenantRequestConfig(tenantId));
/**
 * 查询单个角色详情。
 * @param {string|number} id 角色 ID
 */
export const getRole = (id) => http.get(`/system/roles/${id}`);
/**
 * 新建角色。
 * @param {object} data 角色名称、编码与数据权限范围等
 */
export const createRole = (data) => http.post('/system/roles', data);
/**
 * 更新指定角色。
 * @param {string|number} id 角色 ID
 * @param {object} data 角色配置
 */
export const updateRole = (id, data) => http.put(`/system/roles/${id}`, data);
/**
 * 删除指定角色。
 * @param {string|number} id 角色 ID
 */
export const deleteRole = (id) => http.delete(`/system/roles/${id}`);
/**
 * 为指定角色分配可访问的菜单权限（覆盖式保存）。
 * @param {string|number} id 角色 ID
 * @param {object} data 菜单 ID 列表
 */
export const assignRoleMenus = (id, data) => http.put(`/system/roles/${id}/menus`, data);
/**
 * 查询当前租户角色可分配的菜单树：按当前租户套餐允许的菜单范围过滤，供角色分配菜单弹窗只展示可选菜单。
 */
export const getRoleAssignableMenus = () => http.get('/system/roles/assignable-menus');
/**
 * 查询指定角色的接口级数据范围配置（返回受支持接口目录与当前覆盖范围）。
 * @param {string|number} id 角色 ID
 */
export const getRoleApiScopes = (id) => http.get(`/system/roles/${id}/api-scopes`);
/**
 * 保存指定角色的接口级数据范围覆盖配置。
 * @param {string|number} id 角色 ID
 * @param {object} data 接口数据范围覆盖项列表
 */
export const saveRoleApiScopes = (id, data) => http.put(`/system/roles/${id}/api-scopes`, data);

/**
 * 获取菜单树：角色授权树默认获取包含按钮权限点的完整树；
 * 菜单管理主列表可传 `{ includeButtons: false }` 只加载目录与页面菜单，减少菜单列表数据量。
 * @param {object} [params] 查询参数，例如 `{ includeButtons: false }`
 */
export const getMenuTree = (params) => http.get('/system/menus/tree', { params });
/**
 * 获取指定页面菜单下的按钮权限列表，用于菜单管理页在页面编辑弹窗中回显按钮配置。
 * @param {string|number} id 页面菜单 ID
 */
export const getMenuButtons = (id) => http.get(`/system/menus/${id}/buttons`);
/**
 * 查询单个菜单详情。
 * @param {string|number} id 菜单 ID
 */
export const getMenu = (id) => http.get(`/system/menus/${id}`);
/**
 * 新建菜单（目录、菜单或按钮权限）。
 * @param {object} data 菜单名称、路径、组件、权限码与图标等
 */
export const createMenu = (data) => http.post('/system/menus', data);
/**
 * 更新指定菜单。
 * @param {string|number} id 菜单 ID
 * @param {object} data 菜单配置
 */
export const updateMenu = (id, data) => http.put(`/system/menus/${id}`, data);
/**
 * 删除指定菜单。
 * @param {string|number} id 菜单 ID
 */
export const deleteMenu = (id) => http.delete(`/system/menus/${id}`);
/**
 * 获取编码规则可选的数据库表清单（表名、字段数、建议实体名），供菜单编辑弹窗编码规则标签页选择数据表。
 */
export const getMenuCodeRuleTables = () => http.get('/system/menus/code-rule/tables');
/**
 * 获取指定数据表的字段元数据，供编码规则标签页选择目标编码字段与规则参与字段。
 * @param {string} tableName 数据表名
 */
export const getMenuCodeRuleColumns = (tableName) => http.get(`/system/menus/code-rule/columns/${encodeURIComponent(tableName)}`);
/**
 * 预览编码规则：按表字段示例值渲染编码示例并校验规则占位符合法性，不占用真实流水号。
 * @param {object} data { tableName, rule, fieldValues }
 */
export const previewMenuCodeRule = (data) => http.post('/system/menus/code-rule/preview', data);
/**
 * 查询指定数据表与目标字段是否配置了编码规则，供业务表单判断编码输入是否应禁用并由后端自动生成。
 * @param {string} tableName 数据表名
 * @param {string} fieldName 目标编码字段名
 */
export const getMenuCodeRuleConfig = (tableName, fieldName) =>
  http.get('/system/menus/code-rule/config', { params: { tableName, fieldName } });
/**
 * 按菜单配置的编码规则生成业务数据编码：新增生成并递增流水号，编辑原样返回现有编码。
 * @param {string|number} id 菜单 ID
 * @param {object} data { fieldValues, isEdit, currentCode }
 */
export const generateMenuCode = (id, data) => http.post(`/system/menus/${id}/code-rule/generate`, data);
/**
 * 查询菜单“数据绑定”标签可选的数据源对象清单（数据表或数据库视图）。
 * @param {'table'|'view'} type 数据源类型：table 数据表、view 数据库视图
 */
export const getMenuDataSources = (type) => http.get('/system/menus/data-sources', { params: { type } });
/**
 * 查询指定数据表或数据库视图的字段元数据，用于菜单数据绑定页签的字段预览。
 * @param {'table'|'view'} type 数据源类型
 * @param {string} name 数据表名或视图名
 */
export const getMenuDataSourceFields = (type, name) =>
  http.get('/system/menus/data-sources/fields', { params: { type, name } });

/**
 * 获取组织机构树；超级管理员可传 tenantId 指定租户上下文（如用户管理新增时先选择目标租户再加载该租户机构），
 * 传 allTenants=true 时返回全部租户机构（机构管理页使用），默认参数获取当前租户机构供筛选与普通用户表单选择。
 * @param {string|number} [tenantId] 超级管理员指定租户 ID
 * @param {boolean} [allTenants] 是否返回全部租户机构（仅超级管理员生效）
 */
export const getOrgTree = (tenantId, allTenants = false) =>
  http.get('/system/orgs/tree', {
    ...tenantRequestConfig(tenantId),
    ...(allTenants ? { params: { allTenants: true } } : {}),
  });
/**
 * 查询单个机构详情。
 * @param {string|number} id 机构 ID
 */
export const getOrg = (id) => http.get(`/system/orgs/${id}`);
/**
 * 新建组织机构。
 * @param {object} data 机构配置（根机构创建时必须携带 tenantId 选择所属租户，子机构租户继承上级机构）
 * @param {string|number} [tenantId] 超级管理员为其他租户创建根机构时的目标租户 ID（作为 X-Tenant-Id 请求头）
 */
export const createOrg = (data, tenantId) => http.post('/system/orgs', data, tenantRequestConfig(tenantId));
/**
 * 更新指定机构信息。
 * @param {string|number} id 机构 ID
 * @param {object} data 机构配置（所属租户创建后不可修改）
 * @param {string|number} [tenantId] 超级管理员编辑其他租户机构时的目标租户 ID（作为 X-Tenant-Id 请求头）
 */
export const updateOrg = (id, data, tenantId) => http.put(`/system/orgs/${id}`, data, tenantRequestConfig(tenantId));
/**
 * 删除指定机构。
 * @param {string|number} id 机构 ID
 * @param {string|number} [tenantId] 超级管理员删除其他租户机构时的目标租户 ID（作为 X-Tenant-Id 请求头）
 */
export const deleteOrg = (id, tenantId) => http.delete(`/system/orgs/${id}`, tenantRequestConfig(tenantId));

// 职位管理：分页查询职位列表。
export const getPositions = (params) => http.get('/system/positions', { params });
/**
 * 获取全部职位（不分页），供用户任职下拉选择。
 * @param {string|number} [tenantId] 超级管理员指定目标租户时附加 X-Tenant-Id，加载该租户的职位选项
 */
export const getAllPositions = (tenantId) => http.get('/system/positions/all', tenantRequestConfig(tenantId));
/**
 * 查询单个职位详情。
 * @param {string|number} id 职位 ID
 */
export const getPosition = (id) => http.get(`/system/positions/${id}`);
/**
 * 新建职位。
 * @param {object} data 职位名称、编码与排序等
 */
export const createPosition = (data) => http.post('/system/positions', data);
/**
 * 更新指定职位。
 * @param {string|number} id 职位 ID
 * @param {object} data 职位配置
 */
export const updatePosition = (id, data) => http.put(`/system/positions/${id}`, data);
/**
 * 删除指定职位。
 * @param {string|number} id 职位 ID
 */
export const deletePosition = (id) => http.delete(`/system/positions/${id}`);

// 字典管理：分页查询字典类型。
export const getDictTypes = (params) => http.get('/system/dicts/types', { params });
/**
 * 获取全部字典类型（不分页），供字典数据管理切换类型。
 */
export const getAllDictTypes = () => http.get('/system/dicts/types/all');
/**
 * 查询单个字典类型详情。
 * @param {string|number} id 字典类型 ID
 */
export const getDictType = (id) => http.get(`/system/dicts/types/${id}`);
/**
 * 新建字典类型。
 * @param {object} data 字典名称、类型编码与状态等
 */
export const createDictType = (data) => http.post('/system/dicts/types', data);
/**
 * 更新指定字典类型。
 * @param {string|number} id 字典类型 ID
 * @param {object} data 字典类型配置
 */
export const updateDictType = (id, data) => http.put(`/system/dicts/types/${id}`, data);
/**
 * 删除指定字典类型。
 * @param {string|number} id 字典类型 ID
 */
export const deleteDictType = (id) => http.delete(`/system/dicts/types/${id}`);
/**
 * 分页查询字典数据项（按字典类型筛选）。
 * @param {object} [params] 字典类型、分页与关键字等筛选参数
 */
export const getDictDataList = (params) => http.get('/system/dicts/data', { params });
/**
 * 查询单个字典数据项详情。
 * @param {string|number} id 字典数据 ID
 */
export const getDictData = (id) => http.get(`/system/dicts/data/${id}`);
/**
 * 新增字典数据项。
 * @param {object} data 所属字典类型、标签、值与排序样式等
 */
export const createDictData = (data) => http.post('/system/dicts/data', data);
/**
 * 更新指定字典数据项。
 * @param {string|number} id 字典数据 ID
 * @param {object} data 字典数据配置
 */
export const updateDictData = (id, data) => http.put(`/system/dicts/data/${id}`, data);
/**
 * 删除指定字典数据项。
 * @param {string|number} id 字典数据 ID
 */
export const deleteDictData = (id) => http.delete(`/system/dicts/data/${id}`);

// 参数配置：分页查询系统参数配置。
export const getConfigs = (params) => http.get('/system/configs', { params });
// 运行配置中心：读取配置节与字段元数据（敏感字段脱敏）、保存配置节并热更新、恢复部署默认值
export const getRuntimeConfigSchema = () => http.get('/system/runtime-config/schema');
export const saveRuntimeConfig = (section, data) => http.put(`/system/runtime-config/${encodeURIComponent(section)}`, data);
export const resetRuntimeConfig = (section) => http.post(`/system/runtime-config/${encodeURIComponent(section)}/reset`);
/**
 * 获取当前租户品牌配置（每个租户唯一一条品牌记录）。
 */
export const getBranding = () => http.get('/system/branding');
/**
 * 保存当前租户品牌配置（品牌名称、副标题、Logo 图片/文字标记、水印开关与水印文本）。
 * @param {object} data 品牌配置保存请求体
 */
export const updateBranding = (data) => http.put('/system/branding', data);
/**
 * 查询单个系统参数配置详情。
 * @param {string|number} id 参数配置 ID
 */
export const getConfig = (id) => http.get(`/system/configs/${id}`);
/**
 * 新增系统参数配置。
 * @param {object} data 参数名称、键、值与是否内置等
 */
export const createConfig = (data) => http.post('/system/configs', data);
/**
 * 更新指定系统参数配置。
 * @param {string|number} id 参数配置 ID
 * @param {object} data 参数配置
 */
export const updateConfig = (id, data) => http.put(`/system/configs/${id}`, data);
/**
 * 删除指定系统参数配置。
 * @param {string|number} id 参数配置 ID
 */
export const deleteConfig = (id) => http.delete(`/system/configs/${id}`);

// 文件管理：分页查询已上传文件记录（支持 keyword、extension、bizType/bizId 与 directoryPath 目录筛选）。
export const getFiles = (params) => http.get('/system/files', { params });
/**
 * 获取文件目录树总览：后端按文件相对目录聚合多级目录与各目录累计文件数，供左侧目录树渲染。
 */
export const getFileDirectories = () => http.get('/system/files/directories');
/**
 * 上传文件：将浏览器 File 包装为 FormData 提交到文件服务；
 * 文件夹上传时额外附带 relativePath（父级目录相对路径），仅作为元数据保存，不参与服务端存储路径拼接。
 * @param {File} file 待上传文件
 * @param {string} [relativePath] 文件夹上传时保留的父级目录相对路径
 */
export const uploadFile = (file, relativePath) => {
  const formData = new FormData();
  formData.append('file', file);
  if (relativePath) {
    formData.append('relativePath', relativePath);
  }
  return http.post('/system/files/upload', formData);
};
/**
 * 下载指定文件记录对应的文件内容（二进制 blob 流），用于下载以及图片/PDF/文本/Markdown/CSV 本地预览。
 * @param {string|number} id 文件记录 ID
 */
export const downloadFile = (id) =>
  http.get(`/system/files/${id}/download`, { responseType: 'blob' });
/**
 * 获取文件结构化预览内容：由后端解析 doc/docx/xls/xlsx/zip/rar 返回 HTML、文本、工作表或压缩包目录。
 * @param {string|number} id 文件记录 ID
 */
export const getFilePreview = (id) => http.get(`/system/files/${id}/preview`);
/**
 * 删除指定文件记录及存储文件。
 * @param {string|number} id 文件记录 ID
 */
export const deleteFile = (id) => http.delete(`/system/files/${id}`);

// 日志管理：登录日志分页查询。
export const getLoginLogs = (params) => http.get('/system/logs/login', { params });
/**
 * 按筛选条件导出登录日志为 Excel 文件流（blob）。
 * @param {object} [params] 导出筛选条件
 */
export const exportLoginLogs = (params) => http.get('/system/logs/login/export', { params, responseType: 'blob' });
/**
 * 清空全部登录日志（后端高危操作，需权限校验）。
 */
export const clearLoginLogs = () => http.delete('/system/logs/login');
/**
 * 分页查询操作日志（记录用户关键业务操作审计信息）。
 * @param {object} [params] 操作人、模块、时间范围等筛选参数
 */
export const getOperationLogs = (params) => http.get('/system/logs/operation', { params });
/**
 * 按筛选条件导出操作日志为 Excel 文件流（blob）。
 * @param {object} [params] 导出筛选条件
 */
export const exportOperationLogs = (params) => http.get('/system/logs/operation/export', { params, responseType: 'blob' });
/**
 * 清空全部操作日志（后端高危操作，需权限校验）。
 */
export const clearOperationLogs = () => http.delete('/system/logs/operation');

// 代码生成器：获取数据库业务表清单。
export const getCodeGenTables = () => http.get('/codegen/tables');
/**
 * 获取指定数据表的字段元数据（类型、可空、主键等），用于配置生成策略。
 * 表名经 encodeURIComponent 编码，防止特殊字符破坏路径。
 * @param {string} tableName 数据库表名
 */
export const getCodeGenColumns = (tableName) => http.get(`/codegen/tables/${encodeURIComponent(tableName)}/columns`);
/**
 * 获取历史代码生成记录列表。
 */
export const getCodeGenHistory = () => http.get('/codegen/history');
/**
 * 按配置生成后端实体/服务/控制器、前端页面/API 与菜单 SQL 等代码文件。
 * @param {object} data 代码生成配置（表名、实体名、模块名、字段列表等）
 */
export const generateCode = (data) => http.post('/codegen/generate', data);

/**
 * 查询指定业务对象的关联聚合详情（审批、附件、支付订单、消息、打印记录）。
 * @param {string} bizType 业务对象类型，例如 form_data、pay_order、approval_instance、notice
 * @param {string|number} bizId 业务对象主键
 */
export const getBizAssociation = (bizType, bizId) =>
  http.get(`/system/biz-associations/${encodeURIComponent(bizType)}/${encodeURIComponent(bizId)}`);

// 平台工具：批量生成平台内部使用的分布式 ID。
export const generatePlatformIds = (count = 1) => http.get('/system/platform/id', { params: { count } });
/**
 * 由后端代发一次远程 HTTP 请求并返回结果，用于联调测试外部接口连通性。
 * @param {object} data 目标地址、方法、请求头与请求体等
 */
export const testRemoteHttp = (data) => http.post('/system/platform/remote-http/test', data);

// 查询菜单可关联的在线表单下拉选项（启用且未删除的表单），供菜单编辑弹窗选择页面菜单/按钮关联表单
export const getMenuFormOptions = () => http.get('/system/menus/form-options');
// 查询当前页面菜单下已关联在线表单且当前用户有权操作的按钮，供布局顶部动态按钮栏渲染
export const getRuntimeFormButtons = (menuId) => http.get('/system/menus/runtime-buttons', { params: { menuId } });
