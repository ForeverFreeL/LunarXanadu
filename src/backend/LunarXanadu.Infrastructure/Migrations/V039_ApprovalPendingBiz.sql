-- V039 系统菜单单据新增审批待生效记录
-- 说明：当系统菜单绑定了启用的单据审批流程时，页面新增单据数据先写入待生效记录并发起审批，
-- 仅审批通过后由事件处理器执行业务生效（例如用户管理新增用户审批通过后才写入 sys_user），
-- 审批驳回或撤回时记录作废不生效；密码等敏感字段仅保存不可逆哈希。
CREATE TABLE IF NOT EXISTS sys_approval_pending_biz (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    doc_type VARCHAR(64) NOT NULL,
    doc_key VARCHAR(128) NOT NULL,
    menu_id INTEGER NOT NULL DEFAULT 0,
    table_name VARCHAR(128) NOT NULL,
    title VARCHAR(200) NOT NULL DEFAULT '',
    payload_json TEXT NOT NULL,
    instance_id INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 0,
    applied_biz_id INTEGER NULL,
    result_message VARCHAR(500) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_pending_biz_instance ON sys_approval_pending_biz (instance_id);
CREATE INDEX IF NOT EXISTS ix_sys_approval_pending_biz_scope ON sys_approval_pending_biz (tenant_id, table_name, status);
