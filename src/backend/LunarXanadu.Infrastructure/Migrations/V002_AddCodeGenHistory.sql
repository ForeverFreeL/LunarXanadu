-- V002 代码生成历史表
CREATE TABLE IF NOT EXISTS sys_codegen_history (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    table_name VARCHAR(128) NOT NULL,
    entity_name VARCHAR(128) NOT NULL,
    module_name VARCHAR(64) NOT NULL,
    file_count INTEGER NOT NULL DEFAULT 0,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_codegen_history_table_name ON sys_codegen_history (table_name);
