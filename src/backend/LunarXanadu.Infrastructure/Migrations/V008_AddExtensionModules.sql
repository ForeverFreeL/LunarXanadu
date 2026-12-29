-- V008 多租户、插件与集成配置表
CREATE TABLE IF NOT EXISTS sys_tenant_package (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL,
    code VARCHAR(64) NOT NULL,
    description VARCHAR(256) NULL,
    status INTEGER NOT NULL DEFAULT 1
);
CREATE TABLE IF NOT EXISTS sys_tenant (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL,
    code VARCHAR(64) NOT NULL,
    package_id INTEGER NULL,
    status INTEGER NOT NULL DEFAULT 1,
    expire_time DATETIME NULL,
    remark VARCHAR(256) NULL
);
CREATE TABLE IF NOT EXISTS sys_plugin (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    code VARCHAR(64) NOT NULL,
    name VARCHAR(128) NOT NULL,
    version VARCHAR(32) NOT NULL,
    description VARCHAR(256) NULL,
    enabled INTEGER NOT NULL DEFAULT 1
);
CREATE TABLE IF NOT EXISTS sys_integration_config (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL,
    category VARCHAR(32) NOT NULL,
    provider VARCHAR(64) NOT NULL,
    config_json VARCHAR(4000) NOT NULL,
    status INTEGER NOT NULL DEFAULT 1,
    remark VARCHAR(256) NULL
);
