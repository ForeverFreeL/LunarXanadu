// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/ServerMonitorService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Diagnostics;
using System.Runtime.InteropServices;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services;

/// <summary>
/// ServerMonitorService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/ServerMonitorService.cs）
/// </summary>
public class ServerMonitorService
{
    /// <summary>
    /// 获取（ServerMonitorService.GetAsync）
    /// </summary>
    public async Task<ServerMonitorDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var process = Process.GetCurrentProcess();
        var cpuStart = process.TotalProcessorTime;
        var timeStart = DateTime.UtcNow;
        await Task.Delay(200, cancellationToken);
        process.Refresh();
        var cpuEnd = process.TotalProcessorTime;
        var timeEnd = DateTime.UtcNow;

        var elapsedMs = Math.Max(1, (timeEnd - timeStart).TotalMilliseconds);
        var cpuPercent = (cpuEnd - cpuStart).TotalMilliseconds / (elapsedMs * Math.Max(1, Environment.ProcessorCount)) * 100d;
        cpuPercent = Math.Clamp(cpuPercent, 0d, 100d);

        var startTime = process.StartTime;
        var disks = new List<DiskMonitorDto>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady || drive.TotalSize <= 0)
                {
                    continue;
                }

                var totalGb = drive.TotalSize / 1024d / 1024d / 1024d;
                var freeGb = drive.AvailableFreeSpace / 1024d / 1024d / 1024d;
                disks.Add(new DiskMonitorDto
                {
                    Name = drive.Name,
                    DriveFormat = drive.DriveFormat,
                    TotalGb = Math.Round(totalGb, 2),
                    FreeGb = Math.Round(freeGb, 2),
                    UsagePercent = Math.Round((1 - freeGb / totalGb) * 100d, 2)
                });
            }
            catch
            {
                // 忽略不可访问的驱动器（如光驱、未挂载卷）。
            }
        }

        return new ServerMonitorDto
        {
            MachineName = Environment.MachineName,
            OsDescription = RuntimeInformation.OSDescription,
            FrameworkDescription = RuntimeInformation.FrameworkDescription,
            ProcessorCount = Environment.ProcessorCount,
            ProcessId = Environment.ProcessId,
            ServerTime = DateTime.Now,
            StartTime = startTime,
            UptimeSeconds = Math.Round((DateTime.Now - startTime).TotalSeconds, 1),
            CpuUsagePercent = Math.Round(cpuPercent, 2),
            WorkingSetMb = Math.Round(process.WorkingSet64 / 1024d / 1024d, 2),
            PrivateMemoryMb = Math.Round(process.PrivateMemorySize64 / 1024d / 1024d, 2),
            GcHeapMb = Math.Round(GC.GetTotalMemory(false) / 1024d / 1024d, 2),
            ThreadCount = process.Threads.Count,
            TotalAvailableMemoryMb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024 / 1024,
            Disks = disks
        };
    }
}
