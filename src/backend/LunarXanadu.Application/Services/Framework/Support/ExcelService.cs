// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Support/ExcelService.cs（Excel 导入导出服务）
// 主要职责：基于 MiniExcel 提供内存中的 xlsx 导出（字典行集合写为字节数组）
//           与导入读取（按字节上限流式缓冲后解析为首行作表头的字典行列表，忽略全空行并统一表头大小写）。
// ------------------------------------------------------------
using MiniExcelLibs;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services.Framework.Support;

/// <summary>
/// Excel（xlsx）导入导出服务：基于 MiniExcel 在内存中完成读写，不落临时文件。
/// 导出将字典行集合（键作为表头）保存为 xlsx 字节数组；导入先执行字节上限校验，
/// 再将首个工作表按首行表头解析为字典行，键名去空白并按大小写不敏感比较，同时丢弃所有单元格均为空白的行。
/// </summary>
[AutoService(AutoServiceLifetime.Singleton)]
public sealed class ExcelService
{
    /// <summary>
    /// 将字典行集合导出为 xlsx 字节数组：入参为 null 时立即抛出 ArgumentNullException；
    /// 先物化数据以支持 IEnumerable 多次枚举，再写入 MemoryStream 并返回完整文件内容（字典键即列标题）。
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
    /// 读取上传的 Excel 流为字典行列表：边读边拷贝到内存缓冲，累计字节数超过 maxBytes 立即抛出业务异常，
    /// 空流同样抛出业务异常；随后以首行作为表头解析全部数据行，表头去首尾空白、
    /// 空表头列忽略，键集合使用大小写不敏感比较器；最后一列到最后一格均为空白字符串/空值的行会被跳过。
    /// </summary>
    /// <param name="stream">待读取的 Excel 输入流，读取过程不要求其可寻址。</param>
    /// <param name="maxBytes">允许的最大字节数，用于防范超大文件导致内存占用过高。</param>
    public List<Dictionary<string, object?>> ReadRows(Stream stream, long maxBytes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;
        int read;
        // 分块手动拷贝而非一次性读入，便于在超限时尽早中断，避免恶意或超大文件耗尽内存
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
        // MiniExcel 的 Query(true) 以第一行为表头，逐行产出“表头 -> 单元格值”的字典
        foreach (var row in buffer.Query(true))
        {
            var source = row as IDictionary<string, object?>;
            if (source is null)
            {
                // 兼容 MiniExcel 旧版返回 IDictionary<string, object>（不可空值类型）的情况，转为可空值字典并统一大小写不敏感比较
                var legacy = row as IDictionary<string, object>;
                source = legacy?
                    .ToDictionary(kv => kv.Key, kv => (object?)kv.Value, StringComparer.OrdinalIgnoreCase);
            }

            if (source is null)
            {
                continue;
            }

            // 表头去空白并丢弃空列，键使用 OrdinalIgnoreCase 以容忍 Excel 表头大小写差异
            var normalized = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in source)
            {
                var key = pair.Key?.Trim();
                if (!string.IsNullOrEmpty(key))
                {
                    normalized[key] = pair.Value;
                }
            }

            // 过滤整行空白（全部单元格转字符串后均为空白），避免 Excel 尾部空行进入业务数据
            if (normalized.Values.Any(value => !string.IsNullOrWhiteSpace(Convert.ToString(value))))
            {
                rows.Add(normalized);
            }
        }

        return rows;
    }
}
