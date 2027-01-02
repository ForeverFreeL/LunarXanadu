-- V051 审批流程绑定表单、发起中心与抄送记录
-- 说明：为审批流程增加绑定的在线表单主键 form_id；为审批实例增加优先级 priority；
--       新增抄送记录表 sys_approval_cc，持久化每个节点抄送用户，支撑“抄送我的”独立列表与详情访问。
ALTER TABLE sys_approval_flow ADD COLUMN form_id INTEGER NULL;
ALTER TABLE sys_approval_instance ADD COLUMN priority INTEGER NOT NULL DEFAULT 0;

CREATE TABLE IF NOT EXISTS sys_approval_cc (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    instance_id INTEGER NOT NULL,
    node_index INTEGER NOT NULL DEFAULT 0,
    node_name VARCHAR(128) NOT NULL DEFAULT '',
    cc_user_id INTEGER NOT NULL,
    cc_user_name VARCHAR(64) NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_cc_user ON sys_approval_cc (cc_user_id, create_time);
CREATE INDEX IF NOT EXISTS ix_sys_approval_cc_instance ON sys_approval_cc (instance_id, cc_user_id);
