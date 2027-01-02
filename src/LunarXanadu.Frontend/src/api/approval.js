/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/approval.js
 * 模块职责：审批流模块后端接口封装（对应后端 Approval 相关控制器），服务于审批流程管理页与审批中心页。
 * 主要功能：审批流程定义的查询/启用列表/增删改查、发布/版本历史/回滚与流程分类维护；
 * 审批实例的发起、我的申请分页、详情、撤回、暂停/恢复/取消/删除、催办与评论；
 * 以及我的待办审批任务查询、审批处理、转办与加签。
 */
import http from './http';

/**
 * 分页查询审批流程定义列表，支持名称、状态等筛选参数。
 * @param {object} [params] 分页与筛选参数
 */
export const getApprovalFlows = (params) => http.get('/approval/flows', { params });
/**
 * 获取所有已启用的审批流程定义，供发起审批时选择流程。
 */
export const getEnabledApprovalFlows = () => http.get('/approval/flows/enabled');
/**
 * 查询单个审批流程定义详情（含节点配置等）。
 * @param {string|number} id 审批流程 ID
 */
export const getApprovalFlow = (id) => http.get(`/approval/flows/${id}`);
/**
 * 新建审批流程定义。
 * @param {object} data 流程配置数据
 */
export const createApprovalFlow = (data) => http.post('/approval/flows', data);
/**
 * 更新指定审批流程定义。
 * @param {string|number} id 审批流程 ID
 * @param {object} data 流程配置数据
 */
export const updateApprovalFlow = (id, data) => http.put(`/approval/flows/${id}`, data);
/**
 * 删除指定审批流程定义。
 * @param {string|number} id 审批流程 ID
 */
export const deleteApprovalFlow = (id) => http.delete(`/approval/flows/${id}`);
/**
 * 发起一条新的审批实例（提交审批申请）。
 * @param {object} data 包含流程定义 ID 与表单业务数据的申请内容
 */
export const startApproval = (data) => http.post('/approval/instances', data);
/**
 * 分页查询当前用户发起的审批实例（我的申请）。
 * @param {object} [params] 分页、状态等查询条件
 */
export const getMyApprovals = (params) => http.get('/approval/instances/mine', { params });
/**
 * 查询审批实例详情，包含当前节点、审批记录与表单数据。
 * @param {string|number} id 审批实例 ID
 */
export const getApprovalDetail = (id) => http.get(`/approval/instances/${id}`);
/**
 * 申请人撤回进行中的审批实例。
 * @param {string|number} id 审批实例 ID
 */
export const withdrawApproval = (id) => http.post(`/approval/instances/${id}/withdraw`);
/**
 * 分页查询当前用户待处理的审批任务列表。
 * @param {object} [params] 分页、状态等查询条件
 */
export const getMyApprovalTasks = (params) => http.get('/approval/tasks/mine', { params });
/**
 * 处理指定审批任务（同意/驳回等），提交处理意见。
 * @param {string|number} id 审批任务 ID
 * @param {object} data 审批动作与意见数据
 */
export const handleApprovalTask = (id, data) => http.post(`/approval/tasks/${id}/handle`, data);
/**
 * 将审批任务转办给其他处理人。
 * @param {string|number} id 审批任务 ID
 * @param {object} data 转办目标用户与说明
 */
export const transferApprovalTask = (id, data) => http.post(`/approval/tasks/${id}/transfer`, data);
/**
 * 为当前审批任务加签（追加新的审批人/会签任务）。
 * @param {string|number} id 审批任务 ID
 * @param {object} data 加签人员与加签方式
 */
export const addSignApprovalTask = (id, data) => http.post(`/approval/tasks/${id}/add-sign`, data);

/**
 * 发布指定审批流程当前工作副本（草稿首次发布或已发布流程追加新版本）。
 * @param {string|number} id 审批流程 ID
 * @param {object} [data] 发布说明 { changeNote }
 */
export const publishApprovalFlow = (id, data) => http.post(`/approval/flows/${id}/publish`, data || {});
/**
 * 查询指定审批流程的发布版本历史列表。
 * @param {string|number} id 审批流程 ID
 */
export const getApprovalFlowVersions = (id) => http.get(`/approval/flows/${id}/versions`);
/**
 * 查询指定审批流程的某个历史版本快照详情。
 * @param {string|number} id 审批流程 ID
 * @param {number} versionNo 版本号
 */
export const getApprovalFlowVersion = (id, versionNo) => http.get(`/approval/flows/${id}/versions/${versionNo}`);
/**
 * 将审批流程回滚到指定历史版本（追加生成新版本，不覆盖历史版本）。
 * @param {string|number} id 审批流程 ID
 * @param {object} data 回滚参数 { versionNo, changeNote }
 */
export const rollbackApprovalFlow = (id, data) => http.post(`/approval/flows/${id}/rollback`, data);
/**
 * 查询审批流程分类列表。
 */
export const getApprovalCategories = () => http.get('/approval/categories');
/**
 * 新增审批流程分类。
 * @param {object} data 分类配置
 */
export const createApprovalCategory = (data) => http.post('/approval/categories', data);
/**
 * 编辑审批流程分类。
 * @param {string|number} id 分类 ID
 * @param {object} data 分类配置
 */
export const updateApprovalCategory = (id, data) => http.put(`/approval/categories/${id}`, data);
/**
 * 删除审批流程分类。
 * @param {string|number} id 分类 ID
 */
export const deleteApprovalCategory = (id) => http.delete(`/approval/categories/${id}`);
/**
 * 暂停审批中的申请实例。
 * @param {string|number} id 审批实例 ID
 */
export const pauseApproval = (id) => http.post(`/approval/instances/${id}/pause`);
/**
 * 恢复已暂停的审批申请实例。
 * @param {string|number} id 审批实例 ID
 */
export const resumeApproval = (id) => http.post(`/approval/instances/${id}/resume`);
/**
 * 取消审批中或已暂停的审批申请实例。
 * @param {string|number} id 审批实例 ID
 */
export const cancelApproval = (id) => http.post(`/approval/instances/${id}/cancel`);
/**
 * 删除审批申请实例（运行中会先自动取消并保留留痕）。
 * @param {string|number} id 审批实例 ID
 */
export const deleteApprovalInstance = (id) => http.delete(`/approval/instances/${id}`);
/**
 * 催办审批实例当前待办审批人。
 * @param {string|number} id 审批实例 ID
 */
export const urgeApproval = (id) => http.post(`/approval/instances/${id}/urge`);
/**
 * 在审批实例下发表评论并附挂文件。
 * @param {string|number} id 审批实例 ID
 * @param {object} data 评论内容 { content, attachmentIds }
 */
export const addApprovalComment = (id, data) => http.post(`/approval/instances/${id}/comments`, data);
/**
 * 删除审批评论。
 * @param {string|number} commentId 评论 ID
 */
export const deleteApprovalComment = (commentId) => http.delete(`/approval/comments/${commentId}`);

/**
 * 查询当前用户相关的审批委托代理列表（本人设置的委托与委托给本人的记录）。
 */
export const getMyDelegations = () => http.get('/approval/delegations');
/**
 * 新增审批委托代理。
 * @param {object} data 委托配置 { delegateeId, startTime, endTime, reason, status }
 */
export const createApprovalDelegation = (data) => http.post('/approval/delegations', data);
/**
 * 编辑本人设置的审批委托代理。
 * @param {string|number} id 委托 ID
 * @param {object} data 委托配置
 */
export const updateApprovalDelegation = (id, data) => http.put(`/approval/delegations/${id}`, data);
/**
 * 删除本人设置的审批委托代理。
 * @param {string|number} id 委托 ID
 */
export const deleteApprovalDelegation = (id) => http.delete(`/approval/delegations/${id}`);

/**
 * 查询发起流程中心聚合数据（流程总数、已发布数、表单类型统计与流程卡片列表）。
 * @param {object} [params] 筛选条件 { keyword, categoryId, formType }
 */
export const getApprovalStartCenter = (params) => http.get('/approval/start-center', { params });
/**
 * 查询当前用户审批中心统计卡片数据（我发起的、待办、超时、已办、抄送数量）。
 */
export const getApprovalOverviewStats = () => http.get('/approval/stats/overview');
/**
 * 分页查询当前用户已办任务。
 * @param {object} [params] 分页与筛选参数
 */
export const getMyDoneApprovalTasks = (params) => http.get('/approval/tasks/done', { params });
/**
 * 分页查询抄送我的审批记录。
 * @param {object} [params] 分页与筛选参数
 */
export const getMyApprovalCc = (params) => http.get('/approval/cc/mine', { params });

/**
 * 查询租户单据流程配置分页列表。
 * @param {object} [params] 分页与筛选条件（tenantId、docType、enabled、keyword 等）
 */
export const getDocApprovalFlows = (params) => http.get('/approval/doc-flows', { params });
/**
 * 查询单据流程配置页面选项（租户、单据类型、在线表单、审批流程、字段来源菜单）。
 * @param {string|number} [tenantId] 超级管理员选择的租户主键
 */
export const getDocApprovalFlowOptions = (tenantId) => http.get('/approval/doc-flows/options', { params: tenantId ? { tenantId } : {} });
/**
 * 查询菜单绑定表/视图的真实字段目录，用于发起条件字段下拉选择。
 * @param {string|number} menuId 菜单主键
 */
export const getDocApprovalMenuFields = (menuId) => http.get('/approval/doc-flows/fields', { params: { menuId } });
/**
 * 新增租户单据流程配置。
 * @param {object} data 配置内容
 */
export const createDocApprovalFlow = (data) => http.post('/approval/doc-flows', data);
/**
 * 编辑租户单据流程配置。
 * @param {string|number} id 配置主键
 * @param {object} data 配置内容
 */
export const updateDocApprovalFlow = (id, data) => http.put(`/approval/doc-flows/${id}`, data);
/**
 * 删除租户单据流程配置。
 * @param {string|number} id 配置主键
 */
export const deleteDocApprovalFlow = (id) => http.delete(`/approval/doc-flows/${id}`);
/**
 * 通用单据触发审批：按当前租户启用配置与发起条件判断是否发起审批。
 * @param {object} data 触发参数
 */
export const triggerDocApprovalFlow = (data) => http.post('/approval/doc-flows/trigger', data);
