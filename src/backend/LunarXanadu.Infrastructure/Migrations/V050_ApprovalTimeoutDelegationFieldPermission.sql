-- V050 审批节点超时处理、审批委托代理与节点字段级权限
-- 说明：为审批任务增加超时截止时间、超时动作、超时提醒时间与委托来源快照字段；
--       新增审批委托代理表 sys_approval_delegation，记录委托人在有效期内将待办转由代理人处理。
ALTER TABLE sys_approval_task ADD COLUMN deadline DATETIME NULL;
ALTER TABLE sys_approval_task ADD COLUMN timeout_action VARCHAR(32) NULL;
ALTER TABLE sys_approval_task ADD COLUMN timeout_reminded_at DATETIME NULL;
ALTER TABLE sys_approval_task ADD COLUMN delegate_from_id INTEGER NULL;
ALTER TABLE sys_approval_task ADD COLUMN delegate_from_name VARCHAR(64) NULL;

CREATE TABLE IF NOT EXISTS sys_approval_delegation (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    delegator_id INTEGER NOT NULL,
    delegator_name VARCHAR(64) NOT NULL DEFAULT '',
    delegatee_id INTEGER NOT NULL,
    delegatee_name VARCHAR(64) NOT NULL DEFAULT '',
    start_time DATETIME NOT NULL,
    end_time DATETIME NOT NULL,
    reason VARCHAR(500) NULL,
    status INTEGER NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_delegation_delegator ON sys_approval_delegation (delegator_id, status, start_time, end_time);
CREATE INDEX IF NOT EXISTS ix_sys_approval_delegation_delegatee ON sys_approval_delegation (delegatee_id, status);
