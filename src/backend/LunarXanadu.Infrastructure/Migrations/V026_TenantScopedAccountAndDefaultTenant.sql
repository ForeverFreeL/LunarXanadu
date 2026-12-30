-- V026 租户账号规则：账号同租户内唯一、允许跨租户重名；补充平台默认租户记录供登录解析与租户列表使用
-- 说明：原有 ux_sys_user_account 仅按 account 唯一，共享库多租户下不同租户无法使用相同账号；
--       重建为 (tenant_id, account) 联合唯一索引后，同一租户内仍禁止重名，跨租户可重复。
--       同时写入 id=1 的平台默认租户记录，避免首个新建租户占用租户 1 与默认租户冲突；
--       本脚本可重复执行（IF NOT EXISTS / WHERE NOT EXISTS），回滚需先删除联合索引并恢复全局账号唯一索引（存在重名数据时需先清理）。
DROP INDEX IF EXISTS ux_sys_user_account;
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_user_account ON sys_user (tenant_id, account);
INSERT INTO sys_tenant (id, create_by, create_time, is_deleted, name, code, status)
SELECT 1, 'system', CURRENT_TIMESTAMP, 0, '平台默认租户', 'default', 1
WHERE NOT EXISTS (SELECT 1 FROM sys_tenant WHERE id = 1);
