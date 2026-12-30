// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/ExcelService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using MiniExcelLibs;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

/// <summary>Excel（xlsx）导入导出封装，基于 MiniExcel 流式读写。</summary>
public sealed class ExcelService
{
    /// <summary>
    /// 导出表格数据（ExcelService.ExportRows）
    /// </summary>
    public byte[] ExportRows(IEnumerable<IDictionary<string, object?>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var data = rows.ToList();
        using var stream = new MemoryStream();
        stream.SaveAs(data);
        return stream.ToArray();
    }

    /// <summary>
    /// 读取表格数据（ExcelService.ReadRows）
    /// </summary>
    public List<Dictionary<string, object?>> ReadRows(Stream stream, long maxBytes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                throw new BusinessException("Excel 文件超过大小限制");
            }

            buffer.Write(chunk, 0, read);
        }

        if (total == 0)
        {
            throw new BusinessException("Excel 文件不能为空");
        }

        buffer.Position = 0;
        var rows = new List<Dictionary<string, object?>>();
        foreach (var row in buffer.Query(true))
        {
            var source = row as IDictionary<string, object?>;
            if (source is null)
            {
                var legacy = row as IDictionary<string, object>;
                source = legacy?
                    .ToDictionary(kv => kv.Key, kv => (object?)kv.Value, StringComparer.OrdinalIgnoreCase);
            }

            if (source is null)
            {
                continue;
            }

            var normalized = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in source)
            {
                var key = pair.Key?.Trim();
                if (!string.IsNullOrEmpty(key))
                {
                    normalized[key] = pair.Value;
                }
            }

            if (normalized.Values.Any(value => !string.IsNullOrWhiteSpace(Convert.ToString(value))))
            {
                rows.Add(normalized);
            }
        }

        return rows;
    }
}
