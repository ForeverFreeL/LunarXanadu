-- V018 密码修改时间（密码过期策略）
ALTER TABLE sys_user ADD COLUMN password_changed_time DATETIME NULL;
UPDATE sys_user SET password_changed_time = create_time WHERE password_changed_time IS NULL;
