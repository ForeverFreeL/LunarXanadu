-- V022 配置化任务处理器支持：执行日志新增脱敏参数摘要列
-- 说明：sys_job.payload 与 sys_background_task.payload 的 8000 字符上限由实体模型与新库 CodeFirst 声明控制；
--       SQLite 的 VARCHAR 类型不强制长度限制，已有数据库无需重建表即可保存更长 JSON 参数。
ALTER TABLE sys_job_log ADD COLUMN request_summary VARCHAR(1000) NULL;
