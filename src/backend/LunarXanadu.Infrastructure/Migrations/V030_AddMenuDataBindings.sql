-- V030 菜单多数据源绑定：支持页面菜单绑定一张主表与多张表体（明细表），并记录表体与主表的关联字段
CREATE TABLE IF NOT EXISTS sys_menu_data_binding (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    menu_id INTEGER NOT NULL,
    name VARCHAR(64) NOT NULL,
    is_master INTEGER NOT NULL DEFAULT 0,
    data_source_type VARCHAR(16) NOT NULL,
    data_source_name VARCHAR(128) NOT NULL,
    master_field VARCHAR(128) NULL,
    detail_field VARCHAR(128) NULL,
    sort INTEGER NOT NULL DEFAULT 0,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_sys_menu_data_binding_menu_id ON sys_menu_data_binding (menu_id);
-- 将 V025 单表绑定的存量菜单数据迁移为主表绑定记录，保持原有单选菜单位置行为兼容
INSERT INTO sys_menu_data_binding (menu_id, name, is_master, data_source_type, data_source_name, sort, create_by, create_time, is_deleted)
SELECT m.id, '主表', 1, LOWER(m.data_source_type), m.data_source_name, 0, COALESCE(NULLIF(m.create_by, ''), 'system'), COALESCE(m.create_time, CURRENT_TIMESTAMP), 0
FROM sys_menu m
WHERE m.type = 2
  AND m.is_deleted = 0
  AND m.data_source_type IS NOT NULL
  AND m.data_source_type <> ''
  AND m.data_source_name IS NOT NULL
  AND m.data_source_name <> ''
  AND NOT EXISTS (
      SELECT 1 FROM sys_menu_data_binding b WHERE b.menu_id = m.id AND b.is_deleted = 0
  );
