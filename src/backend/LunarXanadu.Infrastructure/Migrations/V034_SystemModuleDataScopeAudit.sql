-- V034 定时任务创建人快照与系统模块行级数据权限支撑
-- 说明：定时任务实体 SysJob 改为继承 BusinessEntityBase，补充 creator_id / creator_org_id 两列并回填历史数据，
--       使定时任务与系统公告一样支持按角色数据范围进行创建人/创建机构维度的行级数据权限隔离。
--       系统公告创建人字段已在 V032 补充，本次仅补充定时任务表。

ALTER TABLE sys_job ADD COLUMN creator_id INTEGER NOT NULL DEFAULT 0;
ALTER TABLE sys_job ADD COLUMN creator_org_id INTEGER NOT NULL DEFAULT 0;

UPDATE sys_job
SET creator_id = COALESCE((
        SELECT u.id FROM sys_user u
        WHERE u.account = sys_job.create_by
          AND u.tenant_id = sys_job.tenant_id
          AND u.is_deleted = 0
        LIMIT 1
    ), 0),
    creator_org_id = COALESCE((
        SELECT u.org_id FROM sys_user u
        WHERE u.account = sys_job.create_by
          AND u.tenant_id = sys_job.tenant_id
          AND u.is_deleted = 0
        LIMIT 1
    ), 0)
WHERE creator_id = 0;

CREATE INDEX IF NOT EXISTS ix_sys_job_creator ON sys_job (tenant_id, creator_id, creator_org_id);
