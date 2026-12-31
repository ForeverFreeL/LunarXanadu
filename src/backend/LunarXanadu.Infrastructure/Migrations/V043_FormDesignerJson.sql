-- V043 在线表单接入 FormCreate 可视化设计器
-- 说明：表单定义增加设计器原始配置 JSON（规则数组与表单配置），用于完整保留布局、子表单、校验、联动与样式配置，
-- 同时继续保留 schema_json 作为后端数据校验、CSV 导出与流程绑定使用的字段定义。
ALTER TABLE sys_form_def ADD COLUMN designer_json TEXT NULL;
