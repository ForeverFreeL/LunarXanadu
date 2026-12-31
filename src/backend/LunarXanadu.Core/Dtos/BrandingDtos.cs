// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/BrandingDtos.cs
// 主要职责：定义租户品牌配置查询响应与保存请求模型，供公开品牌接口、系统品牌管理接口、
//           登录页与后台布局品牌渲染、系统配置页品牌表单共用。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// 租户品牌配置响应模型：返回当前租户唯一一条品牌记录的全部展示字段与更新时间。
/// </summary>
public class BrandingDto
{
    /// <summary>品牌记录主键（当前租户唯一一条）。</summary>
    public long Id { get; set; }
    /// <summary>品牌名称（系统显示名称），默认 LunarXanadu。</summary>
    public string BrandName { get; set; } = "LunarXanadu";
    /// <summary>登录页品牌副标题；为空时前端按当前语言显示默认副标题。</summary>
    public string? BrandSubtitle { get; set; }
    /// <summary>Logo 图片地址（data:image Base64、http(s) 外链或站内路径），为空时前端显示 Logo 文字标记。</summary>
    public string? LogoUrl { get; set; }
    /// <summary>Logo 文字标记（未配置 Logo 图片时显示），最长 8 字符。</summary>
    public string LogoMark { get; set; } = "L";
    /// <summary>页面与文本/CSV 文件水印开关。</summary>
    public bool WatermarkEnabled { get; set; }
    /// <summary>水印追加文本；为空时回退显示品牌名称。</summary>
    public string? WatermarkText { get; set; }
    /// <summary>所属租户主键，供管理端确认当前品牌配置归属。</summary>
    public long TenantId { get; set; }
    /// <summary>最近一次保存时间，未修改时为创建时间。</summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 保存租户品牌配置请求体（PUT api/system/branding）：每个租户保存后只维护唯一一条品牌记录，
/// 字段校验与 Logo 地址安全限制由服务层与数据注解共同执行。
/// </summary>
public class SaveBrandingRequest
{
    /// <summary>品牌名称，必填，最长 128 字符；同时作为后台左上角文字、登录页主标题与水印缺省值。</summary>
    [Required(ErrorMessage = "品牌名称不能为空")]
    [StringLength(128, ErrorMessage = "品牌名称长度不能超过 128")]
    public string BrandName { get; set; } = string.Empty;

    /// <summary>登录页品牌副标题，可选，最长 256 字符；为空时前端使用当前语言默认副标题。</summary>
    [StringLength(256, ErrorMessage = "品牌副标题长度不能超过 256")]
    public string? BrandSubtitle { get; set; }

    /// <summary>
    /// Logo 图片地址，可选：支持 data:image/...;base64（前端上传图片读取为 Base64，建议不超过 512KB）、
    /// http(s) 外链或以 / 开头的站内路径；为空时前端使用 LogoMark 渲染默认文字 Logo。
    /// </summary>
    [StringLength(800000, ErrorMessage = "Logo 图片过大，请控制在 512KB 以内")]
    public string? LogoUrl { get; set; }

    /// <summary>Logo 文字标记（未配置图片时显示），可选，最长 8 字符；为空时取品牌名称首字符大写。</summary>
    [StringLength(8, ErrorMessage = "Logo 文字标记长度不能超过 8")]
    public string? LogoMark { get; set; }

    /// <summary>页面与文本/CSV 文件水印开关，默认关闭。</summary>
    public bool WatermarkEnabled { get; set; }

    /// <summary>水印追加文本，可选，最长 128 字符；为空时回退使用品牌名称。</summary>
    [StringLength(128, ErrorMessage = "水印文本长度不能超过 128")]
    public string? WatermarkText { get; set; }
}
