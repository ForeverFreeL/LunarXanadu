-- V052 审批节点能力扩展（发起人自选审批人存储）
-- 说明：为审批实例增加 selected_approvers_json 保存发起人为“发起人自选审批人”节点选择的审批人映射，
--       格式为 JSON 对象：{ "节点标识或名称": [用户主键数组] }。
ALTER TABLE sys_approval_instance ADD COLUMN selected_approvers_json TEXT NULL;
