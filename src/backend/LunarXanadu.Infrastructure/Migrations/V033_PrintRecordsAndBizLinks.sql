-- V033 业务打印记录与业务关联
-- 说明：新增业务打印记录表 sys_print_record，在打印渲染请求携带 biz_type/biz_id 时记录模板快照、
--       业务关联、输出格式（html/pdf）及操作人创建人快照，供业务详情页按多态关联查询历史打印轨迹；
--       不新增统一单据主表，打印记录通过 biz_type + biz_id 与任意已注册业务对象关联。

CREATE TABLE IF NOT EXISTS sys_print_record (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    template_id INTEGER NOT NULL,
    template_code VARCHAR(64) NOT NULL,
    template_name VARCHAR(128) NOT NULL,
    biz_type VARCHAR(64) NOT NULL,
    biz_id INTEGER NOT NULL,
    format VARCHAR(16) NOT NULL DEFAULT 'html',
    creator_id INTEGER NOT NULL DEFAULT 0,
    creator_org_id INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS ix_sys_print_record_biz ON sys_print_record (tenant_id, biz_type, biz_id);
CREATE INDEX IF NOT EXISTS ix_sys_print_record_template ON sys_print_record (template_id);
