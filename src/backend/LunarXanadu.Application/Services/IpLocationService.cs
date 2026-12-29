using System.Net;
using System.Net.Sockets;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class IpLocationService
{
    private readonly ISqlSugarClient _db;

    public IpLocationService(ISqlSugarClient db)
    {
        _db = db;
    }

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

    public async Task<IpLocationDto> GetAsync(long id) => ToDto(await FindAsync(id));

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

    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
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

    public async Task<IpLookupResultDto> LookupAsync(string? ip)
    {
        if (!TryParseIp(ip, out var value))
        {
            return new IpLookupResultDto { Ip = ip?.Trim() ?? string.Empty, Found = false };
        }

        var locations = await LoadEnabledAsync();
        return Match(value, ip!.Trim(), locations);
    }

    public async Task<Dictionary<string, IpLocationDto>> ResolveManyAsync(IEnumerable<string?> ips)
    {
        var result = new Dictionary<string, IpLocationDto>(StringComparer.OrdinalIgnoreCase);
        var distinctIps = ips.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).Distinct().ToList();
        if (distinctIps.Count == 0)
        {
            return result;
        }

        var locations = await LoadEnabledAsync();
        foreach (var ip in distinctIps)
        {
            if (!TryParseIp(ip, out var value))
            {
                continue;
            }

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

    private async Task<List<SysIpLocation>> LoadEnabledAsync()
        => await _db.Queryable<SysIpLocation>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .ToListAsync();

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

    private static (string Cidr, long StartIp, long EndIp) ParseCidr(string? cidrText)
    {
        var text = cidrText?.Trim() ?? string.Empty;
        var parts = text.Split('/');
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var address)
            || address.AddressFamily != AddressFamily.InterNetwork
            || !int.TryParse(parts[1], out var prefix)
            || prefix is < 0 or > 32)
        {
            throw new BusinessException("CIDR 格式不正确，示例：192.168.1.0/24");
        }

        var ip = ToUInt(address);
        var mask = prefix == 0 ? 0u : (uint)(0xFFFFFFFF << (32 - prefix));
        var start = ip & mask;
        var end = start | ~mask;
        return ($"{new IPAddress(BitConverter.GetBytes(start).Reverse().ToArray())}/{prefix}", start, end);
    }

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

    private static string? NormalizeText(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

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
