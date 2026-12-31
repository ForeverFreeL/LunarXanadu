-- V031 业务审计快照与多态业务关联字段
-- 说明：不新增统一单据主表，业务数据仍存放于各业务表，通过 biz_type + biz_id 做关联查找；
-- 为表单数据、审批实例、支付订单补充 creator_id / creator_org_id 创建人快照以支撑通用行级数据权限；
-- 为审批实例、支付订单、文件补充 biz_type / biz_id 关联字段；为表单定义补充默认审批流程，为表单数据补充审批实例关联。

ALTER TABLE sys_form_data ADD COLUMN creator_id INTEGER NOT NULL DEFAULT 0;
ALTER TABLE sys_form_data ADD COLUMN creator_org_id INTEGER NOT NULL DEFAULT 0;
ALTER TABLE sys_form_data ADD COLUMN approval_instance_id INTEGER NULL;

ALTER TABLE sys_approval_instance ADD COLUMN creator_id INTEGER NOT NULL DEFAULT 0;
ALTER TABLE sys_approval_instance ADD COLUMN creator_org_id INTEGER NOT NULL DEFAULT 0;
ALTER TABLE sys_approval_instance ADD COLUMN biz_type VARCHAR(64) NULL;
ALTER TABLE sys_approval_instance ADD COLUMN biz_id INTEGER NULL;

ALTER TABLE sys_pay_order ADD COLUMN creator_id INTEGER NOT NULL DEFAULT 0;
ALTER TABLE sys_pay_order ADD COLUMN creator_org_id INTEGER NOT NULL DEFAULT 0;
ALTER TABLE sys_pay_order ADD COLUMN biz_type VARCHAR(64) NULL;
ALTER TABLE sys_pay_order ADD COLUMN biz_id INTEGER NULL;

ALTER TABLE sys_form_def ADD COLUMN approval_flow_id INTEGER NULL;

ALTER TABLE sys_file ADD COLUMN biz_type VARCHAR(64) NULL;
ALTER TABLE sys_file ADD COLUMN biz_id INTEGER NULL;

CREATE INDEX IF NOT EXISTS ix_sys_approval_instance_biz ON sys_approval_instance (tenant_id, biz_type, biz_id);
CREATE INDEX IF NOT EXISTS ix_sys_pay_order_biz ON sys_pay_order (tenant_id, biz_type, biz_id);
CREATE INDEX IF NOT EXISTS ix_sys_file_biz ON sys_file (tenant_id, biz_type, biz_id);

-- 按创建人账号与租户回填历史数据的创建人 ID 与创建人机构快照
UPDATE sys_form_data
SET creator_id = COALESCE((SELECT u.id FROM sys_user u WHERE u.account = sys_form_data.create_by AND u.tenant_id = sys_form_data.tenant_id AND u.is_deleted = 0 LIMIT 1), 0),
    creator_org_id = COALESCE((SELECT u.org_id FROM sys_user u WHERE u.account = sys_form_data.create_by AND u.tenant_id = sys_form_data.tenant_id AND u.is_deleted = 0 LIMIT 1), 0)
WHERE creator_id = 0;

UPDATE sys_approval_instance
SET creator_id = COALESCE((SELECT u.id FROM sys_user u WHERE u.account = sys_approval_instance.create_by AND u.tenant_id = sys_approval_instance.tenant_id AND u.is_deleted = 0 LIMIT 1), 0),
    creator_org_id = COALESCE((SELECT u.org_id FROM sys_user u WHERE u.account = sys_approval_instance.create_by AND u.tenant_id = sys_approval_instance.tenant_id AND u.is_deleted = 0 LIMIT 1), 0)
WHERE creator_id = 0;

UPDATE sys_pay_order
SET creator_id = COALESCE((SELECT u.id FROM sys_user u WHERE u.account = sys_pay_order.create_by AND u.tenant_id = sys_pay_order.tenant_id AND u.is_deleted = 0 LIMIT 1), 0),
    creator_org_id = COALESCE((SELECT u.org_id FROM sys_user u WHERE u.account = sys_pay_order.create_by AND u.tenant_id = sys_pay_order.tenant_id AND u.is_deleted = 0 LIMIT 1), 0)
WHERE creator_id = 0;
