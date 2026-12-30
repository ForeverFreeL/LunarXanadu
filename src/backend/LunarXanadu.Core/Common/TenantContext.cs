// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/TenantContext.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// TenantContext：类型定义（src/backend/LunarXanadu.Core/Common/TenantContext.cs）
/// </summary>
public static class TenantContext
{
    private static readonly AsyncLocal<long?> Current = new();

    /// <summary>
    /// CurrentTenantId 属性：当前页租户编号
    /// </summary>
    public static long CurrentTenantId => Current.Value is > 0 ? Current.Value.Value : 1;

    /// <summary>
    /// 设置（TenantContext.Set）
    /// </summary>
    public static void Set(long tenantId) => Current.Value = tenantId > 0 ? tenantId : 1;

    /// <summary>
    /// 重置（TenantContext.Reset）
    /// </summary>
    public static void Reset() => Current.Value = null;
}
