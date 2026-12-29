-- V012 第三方 OAuth 登录绑定
CREATE TABLE IF NOT EXISTS sys_oauth_user (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    provider VARCHAR(32) NOT NULL,
    open_id VARCHAR(128) NOT NULL,
    user_id INTEGER NOT NULL,
    nickname VARCHAR(128) NULL,
    avatar VARCHAR(512) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_oauth_user_provider_openid ON sys_oauth_user (provider, open_id);
