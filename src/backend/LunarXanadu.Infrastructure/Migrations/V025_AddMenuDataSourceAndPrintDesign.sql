-- V025 菜单数据源绑定与打印模板结构化设计
ALTER TABLE sys_menu ADD COLUMN data_source_type VARCHAR(16) NULL;
ALTER TABLE sys_menu ADD COLUMN data_source_name VARCHAR(128) NULL;
ALTER TABLE sys_print_template ADD COLUMN menu_id INTEGER NULL;
ALTER TABLE sys_print_template ADD COLUMN layout_config TEXT NULL;
