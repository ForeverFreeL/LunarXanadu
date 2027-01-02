-- V048 安全策略中心（密码策略、首次登录强制改密、密码历史防复用）
-- 说明：sys_user 增加 must_change_password 标记，管理员新建用户或重置密码后置为 1，
--       用户完成修改密码后清零；新增 sys_user_password_history 保存最近使用的密码哈希，
--       用于按 Security:Password:HistoryCount 限制重复使用旧密码。
ALTER TABLE sys_user ADD COLUMN must_change_password INTEGER NOT NULL DEFAULT 0;

CREATE TABLE IF NOT EXISTS sys_user_password_history (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    user_id INTEGER NOT NULL,
    password_hash VARCHAR(256) NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_user_password_history_user ON sys_user_password_history (user_id, create_time);
