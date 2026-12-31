-- V045 租户独立数据库配置扩展
-- 说明：支持租户独立数据库选择常见数据库类型（SQLite/MySQL/PostgreSQL/SQLServer）与加密连接串保存；
--       db_type 保存数据库类型标识，db_connection 保存加密后的完整连接串（不保存明文密码），
--       SQLite 仍复用 db_path 保存相对文件路径以兼容已有逻辑。
ALTER TABLE sys_tenant ADD COLUMN db_type VARCHAR(32) NULL;
ALTER TABLE sys_tenant ADD COLUMN db_connection TEXT NULL;
