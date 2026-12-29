-- V010 租户套餐菜单授权字段
ALTER TABLE sys_tenant_package ADD COLUMN menu_ids VARCHAR(2000) NULL;
