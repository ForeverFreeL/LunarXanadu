-- V004 定时任务、后台任务、服务监控与敏感词表
CREATE TABLE IF NOT EXISTS sys_job (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL,
    cron VARCHAR(128) NOT NULL,
    handler VARCHAR(64) NOT NULL,
    payload VARCHAR(1000) NULL,
    status INTEGER NOT NULL DEFAULT 1,
    next_run_time DATETIME NULL,
    last_run_time DATETIME NULL,
    run_count INTEGER NOT NULL DEFAULT 0,
    remark VARCHAR(256) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_job_status ON sys_job (status);

CREATE TABLE IF NOT EXISTS sys_job_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    job_id INTEGER NOT NULL,
    job_name VARCHAR(64) NOT NULL,
    handler VARCHAR(64) NOT NULL,
    status INTEGER NOT NULL DEFAULT 1,
    start_time DATETIME NOT NULL,
    end_time DATETIME NOT NULL,
    duration_ms INTEGER NOT NULL DEFAULT 0,
    result VARCHAR(2000) NULL,
    error VARCHAR(2000) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_job_log_job_id ON sys_job_log (job_id);

CREATE TABLE IF NOT EXISTS sys_background_task (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    task_type VARCHAR(64) NOT NULL,
    payload VARCHAR(2000) NULL,
    status INTEGER NOT NULL DEFAULT 0,
    retry_count INTEGER NOT NULL DEFAULT 0,
    result VARCHAR(2000) NULL,
    error VARCHAR(2000) NULL,
    started_at DATETIME NULL,
    finished_at DATETIME NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_background_task_status ON sys_background_task (status);

CREATE TABLE IF NOT EXISTS sys_sensitive_word (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    word VARCHAR(64) NOT NULL,
    category VARCHAR(64) NULL,
    status INTEGER NOT NULL DEFAULT 1,
    remark VARCHAR(256) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_sensitive_word_status ON sys_sensitive_word (status);
