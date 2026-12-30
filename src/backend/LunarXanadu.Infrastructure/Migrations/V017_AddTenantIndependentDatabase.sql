-- V017 租户独立数据库配置
ALTER TABLE sys_tenant ADD COLUMN db_path VARCHAR(512) NULL;
