-- V035 租户品牌配置合并
-- 说明：新增 sys_tenant_brand 表，每个租户仅保留一条品牌配置记录（tenant_id 唯一索引），
--       统一合并原先分散的 system.name、system.watermark.enabled、system.watermark.text 三项系统配置，
--       并新增 Logo 图片（logo_url）与 Logo 文字标记（logo_mark）、品牌副标题（brand_subtitle）字段；
--       迁移时按租户回填历史系统名称与水印配置，并软删除旧品牌/水印配置项，避免系统配置页继续展示多条分散配置。

CREATE TABLE IF NOT EXISTS sys_tenant_brand (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    brand_name VARCHAR(128) NOT NULL DEFAULT 'LunarXanadu',
    brand_subtitle VARCHAR(256) NULL,
    logo_url TEXT NULL,
    logo_mark VARCHAR(8) NOT NULL DEFAULT 'L',
    watermark_enabled INTEGER NOT NULL DEFAULT 0,
    watermark_text VARCHAR(128) NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_tenant_brand_tenant_id ON sys_tenant_brand (tenant_id);

-- 按既有多租户表为每个租户回填唯一一条品牌记录，兼容历史 system.name 与页面水印配置
INSERT INTO sys_tenant_brand (
    tenant_id, create_by, create_time, update_by, update_time, is_deleted,
    brand_name, brand_subtitle, logo_url, logo_mark, watermark_enabled, watermark_text
)
SELECT
    t.id,
    'system',
    CURRENT_TIMESTAMP,
    NULL,
    NULL,
    0,
    COALESCE(NULLIF((
        SELECT c.config_value FROM sys_config c
        WHERE c.tenant_id = t.id AND c.config_key = 'system.name' AND c.is_deleted = 0
        ORDER BY c.id LIMIT 1
    ), ''), 'LunarXanadu'),
    '',
    NULL,
    'L',
    CASE WHEN LOWER(COALESCE((
        SELECT c.config_value FROM sys_config c
        WHERE c.tenant_id = t.id AND c.config_key = 'system.watermark.enabled' AND c.is_deleted = 0
        ORDER BY c.id LIMIT 1
    ), 'false')) = 'true' THEN 1 ELSE 0 END,
    COALESCE(NULLIF((
        SELECT c.config_value FROM sys_config c
        WHERE c.tenant_id = t.id AND c.config_key = 'system.watermark.text' AND c.is_deleted = 0
        ORDER BY c.id LIMIT 1
    ), ''), 'LunarXanadu')
FROM sys_tenant t
WHERE NOT EXISTS (SELECT 1 FROM sys_tenant_brand b WHERE b.tenant_id = t.id);

-- 兜底保证默认租户 1 存在一条品牌记录（独立租户库或历史空库场景由服务层按需懒创建）
INSERT INTO sys_tenant_brand (
    tenant_id, create_by, create_time, update_by, update_time, is_deleted,
    brand_name, brand_subtitle, logo_url, logo_mark, watermark_enabled, watermark_text
)
SELECT 1, 'system', CURRENT_TIMESTAMP, NULL, NULL, 0, 'LunarXanadu', '', NULL, 'L', 0, 'LunarXanadu'
WHERE NOT EXISTS (SELECT 1 FROM sys_tenant_brand);

-- 软删除旧品牌与水印系统配置，后续统一由租户品牌配置维护
UPDATE sys_config
SET is_deleted = 1
WHERE is_deleted = 0
  AND config_key IN ('system.name', 'system.watermark.enabled', 'system.watermark.text');
