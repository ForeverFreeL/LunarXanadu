-- V001 基础表结构（兼容 SqlSugar CodeFirst 历史数据库，可重复执行）
CREATE TABLE IF NOT EXISTS sys_user (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    account VARCHAR(64) NOT NULL,
    password_hash VARCHAR(256) NOT NULL,
    name VARCHAR(64) NOT NULL,
    avatar VARCHAR(256) NULL,
    email VARCHAR(128) NULL,
    phone VARCHAR(32) NULL,
    gender INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 1,
    org_id INTEGER NULL,
    is_super_admin INTEGER NOT NULL DEFAULT 0,
    remark VARCHAR(512) NULL,
    last_login_time DATETIME NULL,
    last_login_ip VARCHAR(64) NULL,
    failed_login_count INTEGER NOT NULL DEFAULT 0,
    lockout_end_time DATETIME NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_user_account ON sys_user (account);

CREATE TABLE IF NOT EXISTS sys_role (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    code VARCHAR(64) NOT NULL,
    name VARCHAR(64) NOT NULL,
    sort INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 1,
    data_scope INTEGER NOT NULL DEFAULT 1,
    remark VARCHAR(512) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_role_code ON sys_role (code);

CREATE TABLE IF NOT EXISTS sys_menu (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    parent_id INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL,
    type INTEGER NOT NULL DEFAULT 2,
    path VARCHAR(256) NULL,
    component VARCHAR(256) NULL,
    permission_code VARCHAR(128) NULL,
    icon VARCHAR(64) NULL,
    sort INTEGER NOT NULL DEFAULT 0,
    visible INTEGER NOT NULL DEFAULT 1,
    keep_alive INTEGER NOT NULL DEFAULT 0,
    is_external INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 1,
    remark VARCHAR(512) NULL
);

CREATE TABLE IF NOT EXISTS sys_org (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    parent_id INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL,
    code VARCHAR(64) NOT NULL,
    sort INTEGER NOT NULL DEFAULT 0,
    leader VARCHAR(64) NULL,
    phone VARCHAR(32) NULL,
    email VARCHAR(128) NULL,
    status INTEGER NOT NULL DEFAULT 1,
    remark VARCHAR(512) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_org_code ON sys_org (code);

CREATE TABLE IF NOT EXISTS sys_role_data_scope_org (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    role_id INTEGER NOT NULL,
    org_id INTEGER NOT NULL,
    create_time DATETIME NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_role_data_scope_org ON sys_role_data_scope_org (role_id, org_id);

CREATE TABLE IF NOT EXISTS sys_file (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    original_name VARCHAR(256) NOT NULL,
    stored_name VARCHAR(128) NOT NULL,
    extension VARCHAR(32) NOT NULL,
    size INTEGER NOT NULL DEFAULT 0,
    content_type VARCHAR(128) NULL,
    storage_path VARCHAR(512) NOT NULL,
    url VARCHAR(256) NOT NULL DEFAULT '',
    provider VARCHAR(32) NOT NULL DEFAULT 'local'
);

CREATE TABLE IF NOT EXISTS sys_position (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL,
    code VARCHAR(64) NOT NULL,
    sort INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 1,
    remark VARCHAR(512) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_position_code ON sys_position (code);

CREATE TABLE IF NOT EXISTS sys_user_position (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    user_id INTEGER NOT NULL,
    position_id INTEGER NOT NULL,
    create_time DATETIME NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_user_position ON sys_user_position (user_id, position_id);

CREATE TABLE IF NOT EXISTS sys_user_role (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    user_id INTEGER NOT NULL,
    role_id INTEGER NOT NULL,
    create_time DATETIME NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_user_role ON sys_user_role (user_id, role_id);

CREATE TABLE IF NOT EXISTS sys_role_menu (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    role_id INTEGER NOT NULL,
    menu_id INTEGER NOT NULL,
    create_time DATETIME NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_role_menu ON sys_role_menu (role_id, menu_id);

CREATE TABLE IF NOT EXISTS sys_dict_type (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL,
    code VARCHAR(64) NOT NULL,
    status INTEGER NOT NULL DEFAULT 1,
    remark VARCHAR(512) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_dict_type_code ON sys_dict_type (code);

CREATE TABLE IF NOT EXISTS sys_dict_data (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    type_code VARCHAR(64) NOT NULL,
    label VARCHAR(128) NOT NULL,
    value VARCHAR(128) NOT NULL,
    sort INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 1,
    is_default INTEGER NOT NULL DEFAULT 0,
    css_class VARCHAR(64) NULL,
    remark VARCHAR(512) NULL
);

CREATE TABLE IF NOT EXISTS sys_config (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL,
    config_key VARCHAR(128) NOT NULL,
    config_value VARCHAR(2048) NULL,
    group_name VARCHAR(64) NOT NULL DEFAULT 'default',
    is_built_in INTEGER NOT NULL DEFAULT 0,
    remark VARCHAR(512) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_config_key ON sys_config (config_key);

CREATE TABLE IF NOT EXISTS sys_refresh_token (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    user_id INTEGER NOT NULL,
    token_hash VARCHAR(128) NOT NULL,
    expires_at DATETIME NOT NULL,
    is_revoked INTEGER NOT NULL DEFAULT 0,
    created_at DATETIME NOT NULL,
    revoked_at DATETIME NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_refresh_token_hash ON sys_refresh_token (token_hash);

CREATE TABLE IF NOT EXISTS sys_login_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    account VARCHAR(64) NULL,
    user_name VARCHAR(64) NULL,
    ip VARCHAR(64) NULL,
    user_agent VARCHAR(512) NULL,
    success INTEGER NOT NULL DEFAULT 0,
    message VARCHAR(256) NULL,
    login_time DATETIME NOT NULL,
    trace_id VARCHAR(64) NULL
);

CREATE TABLE IF NOT EXISTS sys_operation_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    user_id INTEGER NULL,
    account VARCHAR(64) NULL,
    module VARCHAR(64) NULL,
    action VARCHAR(64) NULL,
    http_method VARCHAR(16) NULL,
    path VARCHAR(256) NULL,
    request_summary VARCHAR(1024) NULL,
    success INTEGER NOT NULL DEFAULT 0,
    status_code INTEGER NOT NULL DEFAULT 0,
    duration_ms INTEGER NOT NULL DEFAULT 0,
    ip VARCHAR(64) NULL,
    error_message VARCHAR(1024) NULL,
    trace_id VARCHAR(64) NULL,
    create_time DATETIME NOT NULL
);
