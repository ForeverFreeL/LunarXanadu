-- V016 开放平台 API Key 与插件市场版本管理
CREATE TABLE IF NOT EXISTS sys_api_key (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL,
    access_key VARCHAR(64) NOT NULL,
    secret_key VARCHAR(128) NOT NULL,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    status INTEGER NOT NULL DEFAULT 1,
    expire_time DATETIME NULL,
    last_used_time DATETIME NULL,
    remark VARCHAR(256) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_api_key_access_key ON sys_api_key (access_key);

CREATE TABLE IF NOT EXISTS sys_plugin_market (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    code VARCHAR(64) NOT NULL,
    name VARCHAR(128) NOT NULL,
    category VARCHAR(64) NOT NULL,
    author VARCHAR(64) NOT NULL,
    description VARCHAR(500) NULL,
    baseline_version VARCHAR(32) NOT NULL,
    latest_version VARCHAR(32) NOT NULL,
    changelog VARCHAR(1000) NULL,
    status INTEGER NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_sys_plugin_market_code ON sys_plugin_market (code);

CREATE TABLE IF NOT EXISTS sys_plugin_version (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    plugin_code VARCHAR(64) NOT NULL,
    version VARCHAR(32) NOT NULL,
    changelog VARCHAR(500) NULL,
    is_current INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_sys_plugin_version_code ON sys_plugin_version (plugin_code);
