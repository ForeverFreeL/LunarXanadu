-- V014 审批变量（条件分支）与表单数据编辑支持
ALTER TABLE sys_approval_instance ADD COLUMN variables_json TEXT NULL;
