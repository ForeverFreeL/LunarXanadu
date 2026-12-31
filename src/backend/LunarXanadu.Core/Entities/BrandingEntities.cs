// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/BrandingEntities.cs
// 主要职责：定义租户品牌配置实体 sys_tenant_brand，每个租户仅保留一条记录（tenant_id 唯一索引），
//           统一保存品牌名称、登录页副标题、Logo 图片/文字标记与页面水印开关及水印文本，
//           替代原先分散在系统配置表中的 system.name / system.watermark.enabled / system.watermark.text 多条配置。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 租户品牌配置（sys_tenant_brand）：每个租户通过 tenant_id 唯一索引限制只能有一条记录，
/// 由租户管理员在系统配置页的“租户品牌配置”卡片中统一维护；
/// 前端登录页与后台布局通过公开品牌接口读取当前租户品牌并渲染 Logo、品牌名称与副标题，
/// 个人资料与文本/CSV 文件水印读取同一记录的水印开关与水印文本。
/// </summary>
[SugarTable("sys_tenant_brand")]
[SugarIndex("ux_sys_tenant_brand_tenant_id", nameof(TenantId), OrderByType.Asc, true)]
public class SysTenantBrand : EntityBase
{
    /// <summary>品牌名称（系统显示名称），用于登录页主标题、后台左上角品牌文字及水印文本缺省值，最长 128 字符。</summary>
    [SugarColumn(ColumnName = "brand_name", Length = 128, IsNullable = false)]
    public string BrandName { get; set; } = "LunarXanadu";

    /// <summary>登录页品牌副标题/说明文字，最长 256 字符；为空时前端按当前语言显示默认副标题。</summary>
    [SugarColumn(ColumnName = "brand_subtitle", Length = 256, IsNullable = true)]
    public string? BrandSubtitle { get; set; }

    /// <summary>
    /// Logo 图片地址：支持 data:image/...;base64 内嵌图片、http(s) 外链或以 / 开头的站内路径；
    /// 为空时前端使用 LogoMark 文字标记渲染默认方形 Logo。使用 TEXT 存储以容纳内嵌图片。
    /// </summary>
    [SugarColumn(ColumnName = "logo_url", ColumnDataType = "TEXT", IsNullable = true)]
    public string? LogoUrl { get; set; }

    /// <summary>Logo 文字标记（未配置 Logo 图片时显示，通常为品牌首字母或 1-2 位简称），最长 8 字符。</summary>
    [SugarColumn(ColumnName = "logo_mark", Length = 8, IsNullable = false)]
    public string LogoMark { get; set; } = "L";

    /// <summary>页面与指定文本/CSV 文件下载水印开关：true 启用、false 关闭。</summary>
    [SugarColumn(ColumnName = "watermark_enabled", IsNullable = false)]
    public bool WatermarkEnabled { get; set; }

    /// <summary>水印追加文本，最长 128 字符；为空时回退使用品牌名称。</summary>
    [SugarColumn(ColumnName = "watermark_text", Length = 128, IsNullable = true)]
    public string? WatermarkText { get; set; }
}
