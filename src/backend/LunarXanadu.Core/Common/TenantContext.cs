namespace LunarXanadu.Core.Common;

public static class TenantContext
{
    private static readonly AsyncLocal<long?> Current = new();

    public static long CurrentTenantId => Current.Value is > 0 ? Current.Value.Value : 1;

    public static void Set(long tenantId) => Current.Value = tenantId > 0 ? tenantId : 1;

    public static void Reset() => Current.Value = null;
}
