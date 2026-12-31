-- V032 消息业务关联与公告创建人快照
-- 说明：站内消息新增 biz_type/biz_id 多态关联字段，支持消息按业务对象归集与查询；
--       系统公告改为继承业务单据基类，补充 creator_id / creator_org_id 字段并回填历史数据创建人快照；
--       历史审批消息按审批实例的业务关联回填，历史公告消息按公告主键回填业务关联。

ALTER TABLE sys_message ADD COLUMN biz_type VARCHAR(64) NULL;
ALTER TABLE sys_message ADD COLUMN biz_id INTEGER NULL;
CREATE INDEX IF NOT EXISTS ix_sys_message_biz ON sys_message (tenant_id, biz_type, biz_id);

ALTER TABLE sys_notice ADD COLUMN creator_id INTEGER NOT NULL DEFAULT 0;
ALTER TABLE sys_notice ADD COLUMN creator_org_id INTEGER NOT NULL DEFAULT 0;

-- 按创建人账号与租户回填系统公告的创建人用户主键与创建人机构快照
UPDATE sys_notice
SET creator_id = COALESCE((
        SELECT u.id FROM sys_user u
        WHERE u.account = sys_notice.create_by
          AND u.tenant_id = sys_notice.tenant_id
          AND u.is_deleted = 0
        LIMIT 1
    ), 0),
    creator_org_id = COALESCE((
        SELECT u.org_id FROM sys_user u
        WHERE u.account = sys_notice.create_by
          AND u.tenant_id = sys_notice.tenant_id
          AND u.is_deleted = 0
        LIMIT 1
    ), 0)
WHERE creator_id = 0;

-- 历史审批通知消息继承来源审批实例的多态业务关联
UPDATE sys_message
SET biz_type = (
        SELECT ai.biz_type FROM sys_approval_instance ai
        WHERE ai.id = sys_message.source_id AND ai.tenant_id = sys_message.tenant_id
        LIMIT 1
    ),
    biz_id = (
        SELECT ai.biz_id FROM sys_approval_instance ai
        WHERE ai.id = sys_message.source_id AND ai.tenant_id = sys_message.tenant_id
        LIMIT 1
    )
WHERE biz_type IS NULL
  AND source_id IS NOT NULL
  AND source_type IN ('approval', 'approval-todo');

-- 历史公告推送消息关联到对应公告业务对象
UPDATE sys_message
SET biz_type = 'notice', biz_id = source_id
WHERE biz_type IS NULL AND source_type = 'notice' AND source_id IS NOT NULL;
