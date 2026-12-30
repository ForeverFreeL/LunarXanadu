/**
 * 文件说明：src/LunarXanadu.Frontend/src/api/approval.js
 * 模块职责：审批流模块后端接口封装（对应后端 Approval 相关控制器），服务于审批流程管理页与审批中心页。
 * 主要功能：审批流程定义的查询/启用列表/增删改查；审批实例的发起、我的申请分页、详情、撤回；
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
