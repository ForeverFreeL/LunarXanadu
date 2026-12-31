-- V046 租户级 Redis 缓存配置
-- 说明：支持租户选择使用平台共享缓存（shared）或独立 Redis（dedicated）；
--       shared 模式共享全局缓存但按租户键前缀隔离，dedicated 模式的连接串加密保存。
ALTER TABLE sys_tenant ADD COLUMN redis_mode VARCHAR(16) NULL;
ALTER TABLE sys_tenant ADD COLUMN redis_connection TEXT NULL;
