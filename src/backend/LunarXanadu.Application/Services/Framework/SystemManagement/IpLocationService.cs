// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/IpLocationService.cs（IP 归属地查询应用服务）
// 主要职责：维护 sys_ip_location 中的 IPv4 CIDR 归属地规则（分页、增删改与唯一性校验），
//           支持按 CIDR 解析出网络地址与起止 IP 数值范围；提供单个 IP 归属地查询与批量解析，
//           匹配时仅使用启用（Status=1）且未删除的规则，多个命中时取范围最精确（最小）的网段。
// ------------------------------------------------------------
using System.Net;
using System.Net.Sockets;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// IP 归属地应用服务：管理 IPv4 CIDR 规则（sys_ip_location），并将 IP 查询转换为归属地结果。
/// 规则保存时把 CIDR 规范化为网络地址，并预计算 StartIp/EndIp 的 32 位无符号整数值以便范围比较；
/// 查询时仅加载启用且未删除的规则，通过整数区间包含判断匹配，区间重叠时选择范围最小（最精确）的一条。
/// 当前仅支持 IPv4（含 ::ffff: 映射形式），纯 IPv6 地址视为无法解析。
/// </summary>
public class IpLocationService
{
    /// <summary>SqlSugar 数据库客户端，用于读写 sys_ip_location IP 归属地规则表。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：注入数据库客户端，所有归属地规则均持久化在 sys_ip_location 表中。
    /// </summary>
    public IpLocationService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 分页查询未删除的 IP 归属地规则：可按状态过滤，关键字模糊匹配 CIDR、归属地、运营商（Isp）与备注；
    /// 结果按 Id 倒序返回并映射为 DTO。
    /// </summary>
    public async Task<PageResult<IpLocationDto>> GetPageAsync(IpLocationQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysIpLocation>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Cidr.Contains(keyword!) ||
                x.Location.Contains(keyword!) ||
                (x.Isp != null && x.Isp.Contains(keyword!)) ||
                (x.Remark != null && x.Remark.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<IpLocationDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 按主键查询单条 IP 归属地规则，不存在或已逻辑删除时抛出 404 业务异常。
    /// </summary>
    public async Task<IpLocationDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 创建 IP 归属地规则：校验并解析 IPv4 CIDR（规范化网络地址并计算起止 IP 整数区间），
    /// 保证未删除规则中 CIDR 不重复，裁剪归属地/运营商/备注后落库并返回自增主键。
    /// </summary>
    public async Task<long> CreateAsync(SaveIpLocationRequest request, string account)
    {
        var (cidr, startIp, endIp) = ParseCidr(request.Cidr);
        await EnsureCidrUniqueAsync(cidr, null);
        var entity = new SysIpLocation
        {
            Cidr = cidr,
            StartIp = startIp,
            EndIp = endIp,
            Location = request.Location.Trim(),
            Isp = NormalizeText(request.Isp),
            Status = request.Status,
            Remark = NormalizeText(request.Remark),
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新 IP 归属地规则：确认记录存在后重新解析 CIDR（允许修改网段），
    /// 校验新 CIDR 在排除自身后不与其他未删除规则重复，覆盖网段、起止 IP、归属地、运营商、状态与备注，并记录更新审计字段。
    /// </summary>
    public async Task UpdateAsync(long id, SaveIpLocationRequest request, string account)
    {
        var entity = await FindAsync(id);
        var (cidr, startIp, endIp) = ParseCidr(request.Cidr);
        await EnsureCidrUniqueAsync(cidr, id);
        entity.Cidr = cidr;
        entity.StartIp = startIp;
        entity.EndIp = endIp;
        entity.Location = request.Location.Trim();
        entity.Isp = NormalizeText(request.Isp);
        entity.Status = request.Status;
        entity.Remark = NormalizeText(request.Remark);
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 逻辑删除 IP 归属地规则：确认记录存在后仅更新 IsDeleted=true、UpdateBy 与 UpdateTime，
    /// 保留历史数据用于审计，且删除后该 CIDR 不再参与归属地匹配、也不阻塞同 CIDR 重新创建。
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysIpLocation>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysIpLocation>()
            .SetColumns(x => new SysIpLocation
            {
                IsDeleted = true,
                UpdateBy = account,
                UpdateTime = DateTime.Now
            })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 查询单个 IP 的归属地：非法/空白/IPv6 地址直接返回 Found=false（Ip 保留去空白后的原值）；
    /// 合法 IPv4 则加载启用规则进行区间匹配，未命中时返回 Found=false，命中时返回归属地、运营商与命中的 CIDR。
    /// </summary>
    public async Task<IpLookupResultDto> LookupAsync(string? ip)
    {
        if (!TryParseIp(ip, out var value))
        {
            return new IpLookupResultDto { Ip = ip?.Trim() ?? string.Empty, Found = false };
        }

        var locations = await LoadEnabledAsync();
        return Match(value, ip!.Trim(), locations);
    }

    /// <summary>
    /// 批量解析 IP 归属地：对入参去空白、去重（忽略大小写）后一次性加载启用规则逐条匹配，
    /// 仅返回命中规则的 IP（键为去空白后的原 IP 字符串，比较器忽略大小写）；无法解析的 IP 不进入结果。
    /// 适用于日志/审计列表批量补全归属地，避免逐条查询数据库。
    /// </summary>
    public async Task<Dictionary<string, IpLocationDto>> ResolveManyAsync(IEnumerable<string?> ips)
    {
        var result = new Dictionary<string, IpLocationDto>(StringComparer.OrdinalIgnoreCase);
        var distinctIps = ips.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).Distinct().ToList();
        if (distinctIps.Count == 0)
        {
            return result;
        }

        // 一次加载全部启用规则在内存中匹配，避免 N 次数据库查询
        var locations = await LoadEnabledAsync();
        foreach (var ip in distinctIps)
        {
            if (!TryParseIp(ip, out var value))
            {
                continue;
            }

            // 命中多个重叠网段时按 (EndIp - StartIp) 升序取最小范围，即最精确的归属地规则
            var match = locations
                .Where(x => x.StartIp <= value && x.EndIp >= value)
                .OrderBy(x => x.EndIp - x.StartIp)
                .FirstOrDefault();
            if (match is not null)
            {
                result[ip] = new IpLocationDto
                {
                    Id = match.Id,
                    Cidr = match.Cidr,
                    Location = match.Location,
                    Isp = match.Isp,
                    Status = match.Status,
                    Remark = match.Remark,
                    CreateBy = match.CreateBy,
                    CreateTime = match.CreateTime,
                    UpdateTime = match.UpdateTime
                };
            }
        }

        return result;
    }

    /// <summary>
    /// 加载所有启用且未逻辑删除的归属地规则（Status=1），作为内存匹配的数据源。
    /// </summary>
    private async Task<List<SysIpLocation>> LoadEnabledAsync()
        => await _db.Queryable<SysIpLocation>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .ToListAsync();

    /// <summary>
    /// 在已加载的启用规则中为整数 IP 查找归属地：按起止区间包含判断，
    /// 多个规则重叠时选择 (EndIp - StartIp) 最小即掩码最长、范围最精确的规则。
    /// </summary>
    private static IpLookupResultDto Match(long value, string ip, List<SysIpLocation> locations)
    {
        var match = locations
            .Where(x => x.StartIp <= value && x.EndIp >= value)
            .OrderBy(x => x.EndIp - x.StartIp)
            .FirstOrDefault();
        return match is null
            ? new IpLookupResultDto { Ip = ip, Found = false }
            : new IpLookupResultDto
            {
                Ip = ip,
                Found = true,
                Location = match.Location,
                Isp = match.Isp,
                Cidr = match.Cidr
            };
    }

    /// <summary>
    /// 尝试将输入字符串解析为 IPv4 并转换为 32 位无符号整数值（以 long 承载便于数据库存储与比较）：
    /// 先去除首尾空白，并剥离常见的 IPv4-mapped IPv6 前缀 "::ffff:"（如代理/双栈场景日志中的地址）；
    /// 非 IPv4 或无法解析时返回 false 且输出 0。
    /// </summary>
    private static bool TryParseIp(string? ip, out long value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(ip))
        {
            return false;
        }

        var text = ip.Trim();
        if (text.StartsWith("::ffff:", StringComparison.OrdinalIgnoreCase))
        {
            text = text[7..];
        }

        if (!IPAddress.TryParse(text, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        value = ToUInt(address);
        return true;
    }

    /// <summary>
    /// 解析并规范化 IPv4 CIDR：要求格式为“IPv4/前缀长度”且前缀在 0~32，
    /// 通过掩码将起始地址修正为网络地址并推算出广播地址（EndIp），
    /// 返回规范化的“网络地址/前缀”字符串及起止 IP 的无符号整数值；格式非法时抛出业务异常。
    /// </summary>
    private static (string Cidr, long StartIp, long EndIp) ParseCidr(string? cidrText)
    {
        var text = cidrText?.Trim() ?? string.Empty;
        var parts = text.Split('/');
        // 严格校验两段式结构、IPv4 地址与 0~32 前缀，拒绝 IPv6 或缺少掩码的输入
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var address)
            || address.AddressFamily != AddressFamily.InterNetwork
            || !int.TryParse(parts[1], out var prefix)
            || prefix is < 0 or > 32)
        {
            throw new BusinessException("CIDR 格式不正确，示例：192.168.1.0/24");
        }

        var ip = ToUInt(address);
        // 前缀为 0 时子网掩码为 0（匹配全部 IPv4），否则左移 (32-prefix) 位生成网络掩码；需特殊处理避免 32 位移位溢出
        var mask = prefix == 0 ? 0u : (uint)(0xFFFFFFFF << (32 - prefix));
        var start = ip & mask;
        var end = start | ~mask;
        // BitConverter 在小端机器上按小端输出字节，Reverse 后转回网络字节序以生成正确的 IP 字符串
        return ($"{new IPAddress(BitConverter.GetBytes(start).Reverse().ToArray())}/{prefix}", start, end);
    }

    /// <summary>
    /// 将 IPv4 地址转换为 32 位无符号整数（大端按字节左移拼接），用于 CIDR 掩码计算与区间比较。
    /// </summary>
    private static uint ToUInt(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        uint value = 0;
        foreach (var b in bytes)
        {
            value = (value << 8) | b;
        }

        return value;
    }

    /// <summary>
    /// 校验 CIDR 唯一性：在未删除规则中查找相同 CIDR 字符串，更新场景通过 excludeId 排除自身；
    /// 存在重复时抛出“该 CIDR 段已存在”业务异常。
    /// </summary>
    private async Task EnsureCidrUniqueAsync(string cidr, long? excludeId)
    {
        var exists = await _db.Queryable<SysIpLocation>()
            .Where(x => !x.IsDeleted && x.Cidr == cidr)
            .WhereIF(excludeId.HasValue, x => x.Id != excludeId!.Value)
            .AnyAsync();
        if (exists)
        {
            throw new BusinessException("该 CIDR 段已存在");
        }
    }

    /// <summary>
    /// 按主键查询未逻辑删除的 IP 归属地规则实体，不存在时抛出 404 业务异常，供详情、更新与删除共用。
    /// </summary>
    private async Task<SysIpLocation> FindAsync(long id)
    {
        var entity = await _db.Queryable<SysIpLocation>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("IP 归属地记录不存在或已删除", 404);
        }

        return entity;
    }

    /// <summary>
    /// 可选文本归一化：去除首尾空白，空字符串或纯空白转为 null，用于运营商与备注等可空字段。
    /// </summary>
    private static string? NormalizeText(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// 将 SysIpLocation 实体映射为 IpLocationDto，隐藏 StartIp/EndIp 等内部数值区间字段。
    /// </summary>
    private static IpLocationDto ToDto(SysIpLocation x) => new()
    {
        Id = x.Id,
        Cidr = x.Cidr,
        Location = x.Location,
        Isp = x.Isp,
        Status = x.Status,
        Remark = x.Remark,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };
}
