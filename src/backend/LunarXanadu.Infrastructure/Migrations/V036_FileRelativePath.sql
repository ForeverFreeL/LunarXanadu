-- V036 文件相对目录支持文件夹上传
-- 说明：为 sys_file 增加 relative_path 字段，用于保存浏览器上传文件夹时保留的父级目录相对路径；
--       该字段仅作展示与关键字检索元数据，不参与底层存储路径拼接，单文件上传时保持为空。

ALTER TABLE sys_file ADD COLUMN relative_path VARCHAR(512) NULL;
