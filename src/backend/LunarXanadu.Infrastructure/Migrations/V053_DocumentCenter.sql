-- V053 文档中心（分类树、标签、文档元数据、权限、分享、访问日志）
-- 说明：文档文件内容复用 sys_file 与文件存储；本迁移新增文档分类、标签、标签关联、文档记录、
--       文档权限、分享链接、访问日志与分类修改记录表，支持分类树、多标签、草稿/发布、回收站、
--       权限控制、分享访问和统计报表。
CREATE TABLE IF NOT EXISTS sys_doc_category (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    parent_id INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL DEFAULT '',
    code VARCHAR(64) NOT NULL DEFAULT '',
    color VARCHAR(32) NULL,
    sort_no INTEGER NOT NULL DEFAULT 0,
    description VARCHAR(500) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_doc_category_parent ON sys_doc_category (parent_id, sort_no);

CREATE TABLE IF NOT EXISTS sys_doc_tag (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL DEFAULT '',
    color VARCHAR(32) NULL,
    use_count INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_sys_doc_tag_name ON sys_doc_tag (name);

CREATE TABLE IF NOT EXISTS sys_doc_item (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    doc_no VARCHAR(64) NOT NULL DEFAULT '',
    title VARCHAR(200) NOT NULL DEFAULT '',
    description VARCHAR(500) NULL,
    category_id INTEGER NULL,
    file_id INTEGER NULL,
    file_name VARCHAR(256) NOT NULL DEFAULT '',
    file_size INTEGER NOT NULL DEFAULT 0,
    extension VARCHAR(32) NOT NULL DEFAULT '',
    file_type VARCHAR(32) NOT NULL DEFAULT 'other',
    status INTEGER NOT NULL DEFAULT 1,
    uploader_id INTEGER NOT NULL DEFAULT 0,
    uploader_name VARCHAR(64) NOT NULL DEFAULT '',
    remark VARCHAR(500) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_doc_item_scope ON sys_doc_item (tenant_id, category_id, status, is_deleted);
CREATE INDEX IF NOT EXISTS ix_sys_doc_item_uploader ON sys_doc_item (uploader_id, create_time);

CREATE TABLE IF NOT EXISTS sys_doc_tag_rel (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    doc_id INTEGER NOT NULL,
    tag_id INTEGER NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_doc_tag_rel_doc ON sys_doc_tag_rel (doc_id, tag_id);

CREATE TABLE IF NOT EXISTS sys_doc_permission (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    doc_id INTEGER NOT NULL,
    subject_type VARCHAR(16) NOT NULL DEFAULT 'user',
    subject_id INTEGER NOT NULL,
    subject_name VARCHAR(128) NOT NULL DEFAULT '',
    can_view INTEGER NOT NULL DEFAULT 1,
    can_download INTEGER NOT NULL DEFAULT 1,
    can_edit INTEGER NOT NULL DEFAULT 0,
    can_delete INTEGER NOT NULL DEFAULT 0,
    can_share INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_sys_doc_permission_doc ON sys_doc_permission (doc_id, subject_type, subject_id);

CREATE TABLE IF NOT EXISTS sys_doc_share (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    doc_id INTEGER NOT NULL,
    share_code VARCHAR(64) NOT NULL DEFAULT '',
    password_hash VARCHAR(256) NULL,
    permission VARCHAR(16) NOT NULL DEFAULT 'view',
    expire_time DATETIME NULL,
    access_count INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 1,
    creator_id INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_sys_doc_share_code ON sys_doc_share (share_code);
CREATE INDEX IF NOT EXISTS ix_sys_doc_share_doc ON sys_doc_share (doc_id, status);

CREATE TABLE IF NOT EXISTS sys_doc_visit_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    doc_id INTEGER NOT NULL,
    user_id INTEGER NOT NULL DEFAULT 0,
    user_name VARCHAR(64) NOT NULL DEFAULT '',
    action VARCHAR(16) NOT NULL DEFAULT 'view'
);
CREATE INDEX IF NOT EXISTS ix_sys_doc_visit_log_doc ON sys_doc_visit_log (doc_id, create_time);

CREATE TABLE IF NOT EXISTS sys_doc_category_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    category_id INTEGER NOT NULL,
    action VARCHAR(32) NOT NULL DEFAULT '',
    detail VARCHAR(500) NULL,
    operator_name VARCHAR(64) NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS ix_sys_doc_category_log_cat ON sys_doc_category_log (category_id, create_time);
