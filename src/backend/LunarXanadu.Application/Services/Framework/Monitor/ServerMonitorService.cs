// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/ServerMonitorService.cs
// 主要职责：负责采集当前后端进程所在服务器的运行指标，包括进程级 CPU 使用率、
//           内存与 GC 堆占用、线程数、进程运行时长、操作系统与运行时信息，
//           以及各可用磁盘卷的容量与使用率，供服务器监控接口展示。
// ------------------------------------------------------------
using System.Diagnostics;
using System.Runtime.InteropServices;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 服务器监控应用服务：采集当前 API 进程所在主机的实时运行指标，包括基于两次采样差值估算的
/// 进程级 CPU 使用率、进程与 GC 内存占用、线程数、运行时长、主机与 .NET 运行时描述，
/// 以及可见磁盘卷的容量、可用空间与使用率；单块磁盘不可访问时自动跳过，不影响整体返回。
/// </summary>
[AutoService(AutoServiceLifetime.Singleton)]
public class ServerMonitorService
{
    /// <summary>
    /// 采集一次服务器运行指标快照：先记录当前进程累计 CPU 时间与 UTC 时间，等待 200 毫秒后刷新进程
    /// 再次采样，按“CPU 时间增量 /（采样时长 × 逻辑处理器数）”折算进程 CPU 使用率并钳制在 0~100%；
    /// 同时读取进程启动时间与运行时长、工作集和私有内存、GC 堆大小、线程数、可用内存总量，
    /// 并遍历所有已就绪磁盘计算总容量、可用容量及使用率。取消令牌触发时会终止采样等待。
    /// </summary>
    /// <param name="cancellationToken">用于取消 200 毫秒 CPU 采样等待的取消令牌。</param>
    /// <returns>包含主机、进程、内存、CPU 与磁盘信息的监控快照 DTO。</returns>
    public async Task<ServerMonitorDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var process = Process.GetCurrentProcess();
        var cpuStart = process.TotalProcessorTime;
        var timeStart = DateTime.UtcNow;
        // 通过 200ms 采样窗口观察进程 CPU 时间增量，避免瞬时计数器无法直接换算使用率。
        await Task.Delay(200, cancellationToken);
        process.Refresh();
        var cpuEnd = process.TotalProcessorTime;
        var timeEnd = DateTime.UtcNow;

        // 除以采样时长与逻辑核数得到进程级 CPU 占比，并用 1ms 下限避免除零。
        var elapsedMs = Math.Max(1, (timeEnd - timeStart).TotalMilliseconds);
        var cpuPercent = (cpuEnd - cpuStart).TotalMilliseconds / (elapsedMs * Math.Max(1, Environment.ProcessorCount)) * 100d;
        // 时钟抖动或浮点误差可能使结果略超边界，统一钳制到 0~100%。
        cpuPercent = Math.Clamp(cpuPercent, 0d, 100d);

        var startTime = process.StartTime;
        var disks = new List<DiskMonitorDto>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                // 跳过光驱、未挂载或未就绪的驱动器，只统计具有有效容量的磁盘卷。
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
                // 单个驱动器因权限或介质状态不可访问时忽略该卷，避免整个监控请求失败。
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
