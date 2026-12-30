-- V027 机构编码按租户唯一：根机构可显式绑定租户，不同租户可拥有相同机构编码（如各租户根机构均为 HQ）
-- 说明：将 ux_sys_org_code 从全局 (code) 重建为 (tenant_id, code)，同租户内仍禁止重名、跨租户允许重复。
--       本脚本可重复执行（IF NOT EXISTS）；回滚需先清理跨租户重名机构再恢复全局唯一索引。
DROP INDEX IF EXISTS ux_sys_org_code;
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_org_code ON sys_org (tenant_id, code);
