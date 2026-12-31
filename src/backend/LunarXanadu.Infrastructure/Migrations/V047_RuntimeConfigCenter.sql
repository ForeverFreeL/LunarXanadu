-- V047 前端运行配置中心
-- 说明：新增 sys_runtime_config 表保存各配置节（邮件/短信/支付/OAuth/消息队列/存储/安全策略等）运行期覆盖，
--       配置值以 JSON 整体保存并使用应用主密钥 AES-GCM 加密，应用启动和保存后热应用到内存配置单例。
CREATE TABLE IF NOT EXISTS sys_runtime_config (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    section_key VARCHAR(64) NOT NULL,
    config_json TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_runtime_config_section ON sys_runtime_config (section_key);
