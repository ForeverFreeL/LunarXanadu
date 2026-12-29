-- V003 公告、站内消息与在线会话表
CREATE TABLE IF NOT EXISTS sys_notice (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    title VARCHAR(128) NOT NULL,
    type INTEGER NOT NULL DEFAULT 1,
    content TEXT NOT NULL,
    status INTEGER NOT NULL DEFAULT 0,
    is_pinned INTEGER NOT NULL DEFAULT 0,
    publish_time DATETIME NULL,
    publish_by VARCHAR(64) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_notice_status ON sys_notice (status);

CREATE TABLE IF NOT EXISTS sys_message (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    title VARCHAR(128) NOT NULL,
    content VARCHAR(2000) NOT NULL,
    type INTEGER NOT NULL DEFAULT 1,
    sender_id INTEGER NULL,
    sender_name VARCHAR(64) NULL,
    receiver_id INTEGER NOT NULL,
    is_read INTEGER NOT NULL DEFAULT 0,
    read_time DATETIME NULL,
    source_type VARCHAR(32) NULL,
    source_id INTEGER NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_message_receiver_read ON sys_message (receiver_id, is_read);

CREATE TABLE IF NOT EXISTS sys_online_session (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    session_id VARCHAR(64) NOT NULL,
    user_id INTEGER NOT NULL,
    account VARCHAR(64) NOT NULL,
    user_name VARCHAR(64) NOT NULL,
    ip VARCHAR(64) NULL,
    user_agent VARCHAR(512) NULL,
    login_time DATETIME NOT NULL,
    last_active_time DATETIME NOT NULL,
    expires_at DATETIME NOT NULL,
    refresh_token_hash VARCHAR(128) NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_online_session_session_id ON sys_online_session (session_id);
CREATE INDEX IF NOT EXISTS ix_sys_online_session_user_id ON sys_online_session (user_id);
CREATE INDEX IF NOT EXISTS ix_sys_online_session_refresh_hash ON sys_online_session (refresh_token_hash);
