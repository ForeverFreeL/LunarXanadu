-- V020 菜单编码规则字段与流水号表
ALTER TABLE sys_menu ADD COLUMN code_table VARCHAR(128) NULL;
ALTER TABLE sys_menu ADD COLUMN code_field VARCHAR(128) NULL;
ALTER TABLE sys_menu ADD COLUMN code_fields TEXT NULL;
ALTER TABLE sys_menu ADD COLUMN code_rule VARCHAR(512) NULL;

CREATE TABLE IF NOT EXISTS sys_code_sequence (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    menu_id INTEGER NOT NULL,
    sequence_key VARCHAR(32) NOT NULL,
    current_value INTEGER NOT NULL DEFAULT 0,
    update_time DATETIME NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_code_sequence_menu_key ON sys_code_sequence (menu_id, sequence_key);
