// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/BrandingService.cs
// 主要职责：维护每个租户唯一一条品牌配置（SysTenantBrand）：读取当前租户品牌（缺失时自动创建默认品牌）、
//           校验并保存品牌名称/副标题/Logo 图片或文字标记/水印开关与水印文本；
//           通过全局租户过滤器天然实现租户隔离，供公开登录页、后台布局、个人资料与文件水印共用。
// ------------------------------------------------------------
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 租户品牌配置服务：每个租户只存在一条 sys_tenant_brand 记录（tenant_id 唯一约束），
/// 读取不到时按默认品牌（LunarXanadu / 文字标记 L / 水印关闭）自动创建并返回；
/// 保存时对字段长度与 Logo 地址协议做严格校验，禁止 javascript: 等危险协议与超大图片。
/// </summary>
public class BrandingService
{
    /// <summary>内嵌图片 Logo 允许的最大字符长度（约 512KB 图片 Base64 编码后的大小）。</summary>
    private const int MaxLogoLength = 800000;
    /// <summary>默认品牌名称。</summary>
    private const string DefaultBrandName = "LunarXanadu";
    /// <summary>默认 Logo 文字标记。</summary>
    private const string DefaultLogoMark = "L";
    /// <summary>允许的内嵌 Logo 图片 Data URL 格式（仅常见位图与 SVG，且必须为 Base64）。</summary>
    private static readonly Regex LogoDataUrlRegex = new(
        @"^data:image/(png|jpeg|jpg|gif|webp|svg\+xml);base64,[A-Za-z0-9+/=\s]+$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>SqlSugar 数据库客户端，用于读写当前租户唯一品牌记录。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>注入数据库客户端，品牌记录读写受全局租户过滤器隔离。</summary>
    public BrandingService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 获取当前租户品牌配置：按全局租户过滤器查询未删除记录（每个租户最多一条），
    /// 不存在时为当前租户自动创建一条默认品牌记录并返回，确保每个租户始终有且仅有一条品牌配置。
    /// </summary>
    public async Task<BrandingDto> GetCurrentAsync()
    {
        var entity = await FindCurrentAsync();
        if (entity is null)
        {
            entity = await CreateDefaultAsync();
        }

        return ToDto(entity);
    }

    /// <summary>
    /// 保存当前租户品牌配置：校验品牌名称、Logo 图片地址格式与各字段长度后，
    /// 对当前租户唯一记录执行更新（不存在时创建），返回最新 DTO；不会为同一租户产生第二条记录。
    /// </summary>
    /// <param name="request">品牌配置保存请求体。</param>
    /// <param name="currentAccount">当前操作账号，用于 UpdateBy 审计字段。</param>
    /// <returns>保存后的当前租户品牌配置 DTO。</returns>
    public async Task<BrandingDto> UpdateAsync(SaveBrandingRequest request, string currentAccount)
    {
        var brandName = request.BrandName?.Trim() ?? string.Empty;
        if (brandName.Length == 0)
        {
            throw new BusinessException("品牌名称不能为空");
        }

        if (brandName.Length > 128)
        {
            throw new BusinessException("品牌名称长度不能超过 128");
        }

        var subtitle = request.BrandSubtitle?.Trim() ?? string.Empty;
        if (subtitle.Length > 256)
        {
            throw new BusinessException("品牌副标题长度不能超过 256");
        }

        var mark = string.IsNullOrWhiteSpace(request.LogoMark) ? brandName[..1].ToUpperInvariant() : request.LogoMark.Trim();
        if (mark.Length > 8)
        {
            throw new BusinessException("Logo 文字标记长度不能超过 8");
        }

        var watermarkText = string.IsNullOrWhiteSpace(request.WatermarkText) ? brandName : request.WatermarkText.Trim();
        if (watermarkText.Length > 128)
        {
            throw new BusinessException("水印文本长度不能超过 128");
        }

        var logoUrl = NormalizeAndValidateLogoUrl(request.LogoUrl);

        var entity = await FindCurrentAsync();
        var now = DateTime.Now;
        if (entity is null)
        {
            entity = new SysTenantBrand
            {
                BrandName = brandName,
                BrandSubtitle = subtitle,
                LogoUrl = logoUrl,
                LogoMark = mark,
                WatermarkEnabled = request.WatermarkEnabled,
                WatermarkText = watermarkText,
                CreateBy = string.IsNullOrWhiteSpace(currentAccount) ? "system" : currentAccount,
                CreateTime = now
            };
            entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
            return ToDto(entity);
        }

        entity.BrandName = brandName;
        entity.BrandSubtitle = subtitle;
        entity.LogoUrl = logoUrl;
        entity.LogoMark = mark;
        entity.WatermarkEnabled = request.WatermarkEnabled;
        entity.WatermarkText = watermarkText;
        entity.UpdateBy = currentAccount;
        entity.UpdateTime = now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        return ToDto(entity);
    }

    /// <summary>
    /// 查询当前租户未删除品牌记录：按全局租户过滤器读取并将主键最小的记录作为当前租户唯一配置，
    /// 正常情况下最多查询到一条记录。
    /// </summary>
    private async Task<SysTenantBrand?> FindCurrentAsync()
        => await _db.Queryable<SysTenantBrand>()
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .FirstAsync();

    /// <summary>
    /// 为当前租户创建默认品牌记录：并发场景下若唯一索引冲突则重新查询已创建记录返回，
    /// 避免多个并发首屏请求同时创建重复品牌数据。
    /// </summary>
    private async Task<SysTenantBrand> CreateDefaultAsync()
    {
        try
        {
            var entity = new SysTenantBrand
            {
                BrandName = DefaultBrandName,
                BrandSubtitle = string.Empty,
                LogoUrl = null,
                LogoMark = DefaultLogoMark,
                WatermarkEnabled = false,
                WatermarkText = DefaultBrandName,
                CreateBy = "system",
                CreateTime = DateTime.Now
            };
            entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
            return entity;
        }
        catch
        {
            var existing = await FindCurrentAsync();
            if (existing is not null)
            {
                return existing;
            }

            throw;
        }
    }

    /// <summary>
    /// 校验并规范化 Logo 图片地址：空白返回 null；长度不超过 MaxLogoLength；
    /// 允许 data:image 常见格式 Base64、http/https 绝对地址或以单个 / 开头的站内路径，
    /// 其余（如 javascript:、data:text/html 等危险协议）抛出业务异常。
    /// </summary>
    private static string? NormalizeAndValidateLogoUrl(string? logoUrl)
    {
        if (string.IsNullOrWhiteSpace(logoUrl))
        {
            return null;
        }

        var value = logoUrl.Trim();
        if (value.Length > MaxLogoLength)
        {
            throw new BusinessException("Logo 图片过大，请控制在 512KB 以内");
        }

        if (LogoDataUrlRegex.IsMatch(value))
        {
            return value;
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return value;
        }

        if (value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal))
        {
            return value;
        }

        throw new BusinessException("Logo 仅支持图片 Base64、http(s) 地址或以 / 开头的站内路径");
    }

    /// <summary>将品牌实体映射为对外 DTO，水印文本为空时回退使用品牌名称。</summary>
    private static BrandingDto ToDto(SysTenantBrand x) => new()
    {
        Id = x.Id,
        BrandName = string.IsNullOrWhiteSpace(x.BrandName) ? DefaultBrandName : x.BrandName,
        BrandSubtitle = x.BrandSubtitle ?? string.Empty,
        LogoUrl = x.LogoUrl,
        LogoMark = string.IsNullOrWhiteSpace(x.LogoMark) ? DefaultLogoMark : x.LogoMark,
        WatermarkEnabled = x.WatermarkEnabled,
        WatermarkText = string.IsNullOrWhiteSpace(x.WatermarkText) ? x.BrandName : x.WatermarkText,
        TenantId = x.TenantId,
        UpdateTime = x.UpdateTime ?? x.CreateTime
    };
}
