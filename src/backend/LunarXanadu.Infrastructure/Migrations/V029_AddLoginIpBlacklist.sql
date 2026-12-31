-- V029 登录 IP 黑名单：支持在线用户页面拉黑/取消拉黑 IP，拉黑后该 IP 无法登录并撤销现有会话
CREATE TABLE IF NOT EXISTS sys_login_ip_blacklist (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    ip VARCHAR(64) NOT NULL,
    reason VARCHAR(256) NULL,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_login_ip_blacklist_ip ON sys_login_ip_blacklist (ip);
