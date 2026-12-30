// Cron 表达式解析与时区无关的下一次触发时间计算工具，供定时任务调度器（JobSchedulerHostedService）与任务配置校验使用。
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Common;

/// <summary>
/// 轻量 5 段 Cron 表达式解析器（分 时 日 月 周）：支持通配符 *、步长 */n、范围 a-b、范围步长 a-b/n 与逗号列表；
/// 解析后预先展开各字段可选数值集合，用于快速计算下一次触发时间与预览多次执行时间。
/// </summary>
public sealed class CronSchedule
{
    private readonly HashSet<int> _minutes;
    private readonly HashSet<int> _hours;
    private readonly HashSet<int> _daysOfMonth;
    private readonly HashSet<int> _months;
    private readonly HashSet<int> _daysOfWeek;
    private readonly bool _domRestricted;
    private readonly bool _dowRestricted;
    private readonly int[] _sortedHours;
    private readonly int[] _sortedMinutes;

    /// <summary>
    /// 私有构造：保存解析后的各字段取值集合，并预先对小时/分钟排序，
    /// 使 GetNextOccurrence 按时间递增顺序直接命中最近时间点；dom/dow 标记用于处理 Cron 的日/周组合语义。
    /// </summary>
    private CronSchedule(
        HashSet<int> minutes,
        HashSet<int> hours,
        HashSet<int> daysOfMonth,
        HashSet<int> months,
        HashSet<int> daysOfWeek,
        bool domRestricted,
        bool dowRestricted)
    {
        _minutes = minutes;
        _hours = hours;
        _daysOfMonth = daysOfMonth;
        _months = months;
        _daysOfWeek = daysOfWeek;
        _domRestricted = domRestricted;
        _dowRestricted = dowRestricted;
        _sortedHours = hours.OrderBy(x => x).ToArray();
        _sortedMinutes = minutes.OrderBy(x => x).ToArray();
    }

    /// <summary>
    /// 解析 Cron 表达式；格式非法时抛出 <see cref="BusinessException"/>，供保存定时任务配置时直接提示用户。
    /// </summary>
    public static CronSchedule Parse(string expression)
    {
        if (!TryParse(expression, out var schedule, out var error))
        {
            throw new BusinessException(error);
        }

        return schedule!;
    }

    /// <summary>
    /// 尝试解析 5 段 Cron 表达式：校验段数、分/时/日/月/周的取值范围与步长（周字段允许 0-7，7 归一化为 0 表示周日），
    /// 解析失败时返回中文错误原因而不抛异常，供配置保存和界面校验复用。
    /// </summary>
    public static bool TryParse(string? expression, out CronSchedule? schedule, out string error)
    {
        schedule = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(expression))
        {
            error = "Cron 表达式不能为空";
            return false;
        }

        var parts = expression.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 5)
        {
            error = "Cron 表达式必须为 5 段（分 时 日 月 周）";
            return false;
        }

        if (!TryParseField(parts[0], 0, 59, out var minutes, out error)
            || !TryParseField(parts[1], 0, 23, out var hours, out error)
            || !TryParseField(parts[2], 1, 31, out var daysOfMonth, out error)
            || !TryParseField(parts[3], 1, 12, out var months, out error)
            || !TryParseField(parts[4], 0, 7, out var rawWeekdays, out error))
        {
            return false;
        }

        // 周字段 7 视为周日 0，便于与 .NET DayOfWeek 枚举（0-6）对齐
        var daysOfWeek = rawWeekdays.Select(x => x == 7 ? 0 : x).ToHashSet();
        if (minutes.Count == 0 || hours.Count == 0 || daysOfMonth.Count == 0 || months.Count == 0 || daysOfWeek.Count == 0)
        {
            error = "Cron 表达式无效：字段不能为空";
            return false;
        }

        // 记录“日/周字段是否被显式限制”，用于按标准 Cron 语义在两者同时限制时取并集
        var domRestricted = !parts[2].TrimStart().StartsWith('*');
        var dowRestricted = !parts[4].TrimStart().StartsWith('*');
        schedule = new CronSchedule(minutes, hours, daysOfMonth, months, daysOfWeek, domRestricted, dowRestricted);
        return true;
    }

    /// <summary>
    /// 计算严格晚于 <paramref name="from"/> 的下一次触发时间：按天向后最多搜索 5 年，
    /// 命中月份与日期后遍历排序后的小时/分钟，返回第一个大于起始时间的候选时间；无匹配则返回 null（如 2 月 30 日）。
    /// </summary>
    public DateTime? GetNextOccurrence(DateTime from)
    {
        // 秒数归零，避免同一分钟内的毫秒/秒影响“严格大于”的判断
        var cursor = new DateTime(from.Year, from.Month, from.Day, from.Hour, from.Minute, 0, from.Kind);
        var limit = cursor.AddYears(5);
        for (var day = cursor.Date; day < limit; day = day.AddDays(1))
        {
            if (!_months.Contains(day.Month) || !IsDayMatched(day))
            {
                continue;
            }

            foreach (var hour in _sortedHours)
            {
                foreach (var minute in _sortedMinutes)
                {
                    var candidate = day.AddHours(hour).AddMinutes(minute);
                    if (candidate > cursor)
                    {
                        return candidate;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 从指定时间开始连续计算 <paramref name="count"/> 次触发时间并写入 <paramref name="occurrences"/>，
    /// 返回最后一次触发时间（一次都算不出时返回 null），供定时任务页面预览后续执行计划。
    /// </summary>
    public DateTime? GetNextOccurrence(DateTime from, int count, out List<DateTime> occurrences)
    {
        occurrences = [];
        var current = from;
        for (var i = 0; i < count; i++)
        {
            var next = GetNextOccurrence(current);
            if (next is null)
            {
                return null;
            }

            occurrences.Add(next.Value);
            current = next.Value;
        }

        return occurrences.Count > 0 ? occurrences[^1] : null;
    }

    /// <summary>
    /// 判断某一天是否满足“日/周”字段条件：两者都显式配置时任一命中即可（OR 语义），
    /// 只配置其一时按对应字段匹配，两者都未限制（均为 *）时每天匹配。
    /// </summary>
    private bool IsDayMatched(DateTime day)
    {
        var domMatch = _daysOfMonth.Contains(day.Day);
        var dowMatch = _daysOfWeek.Contains((int)day.DayOfWeek);
        if (_domRestricted && _dowRestricted)
        {
            return domMatch || dowMatch;
        }

        if (_domRestricted)
        {
            return domMatch;
        }

        if (_dowRestricted)
        {
            return dowMatch;
        }

        return true;
    }

    /// <summary>
    /// 解析单个 Cron 字段：支持逗号分隔多段，每段可为 *、*/步长、数字、数字-数字、数字-数字/步长或数字/步长；
    /// 校验步长为正数、范围在 [min,max] 内且起点不大于终点，并把所有命中数值写入集合。
    /// </summary>
    private static bool TryParseField(string field, int min, int max, out HashSet<int> values, out string error)
    {
        values = [];
        error = string.Empty;
        var text = field.Trim();
        if (text.Length == 0)
        {
            error = "Cron 表达式字段不能为空";
            return false;
        }

        foreach (var segment in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var token = segment.Trim();
            if (token.Length == 0)
            {
                error = $"Cron 表达式字段无效：{field}";
                return false;
            }

            // 分离 /步长 部分，后续 rangePart 只负责起点与终点
            var step = 1;
            var rangePart = token;
            var slashIndex = token.IndexOf('/');
            if (slashIndex >= 0)
            {
                var stepText = token[(slashIndex + 1)..];
                if (!int.TryParse(stepText, out step) || step <= 0)
                {
                    error = $"Cron 表达式步长无效：{token}";
                    return false;
                }

                rangePart = token[..slashIndex];
            }

            int start;
            int end;
            if (rangePart == "*")
            {
                start = min;
                end = max;
            }
            else if (rangePart.Contains('-'))
            {
                var bounds = rangePart.Split('-');
                if (bounds.Length != 2 || !int.TryParse(bounds[0], out start) || !int.TryParse(bounds[1], out end))
                {
                    error = $"Cron 表达式范围无效：{token}";
                    return false;
                }
            }
            else
            {
                if (!int.TryParse(rangePart, out start))
                {
                    error = $"Cron 表达式数值无效：{token}";
                    return false;
                }

                // 形如 5/10 表示从 5 开始按步长 10 延伸到字段上界，而非只取单值
                end = slashIndex >= 0 ? max : start;
            }

            if (start < min || end > max || start > end)
            {
                error = $"Cron 表达式超出范围（{min}-{max}）：{token}";
                return false;
            }

            for (var value = start; value <= end; value += step)
            {
                values.Add(value);
            }
        }

        if (values.Count == 0)
        {
            error = $"Cron 表达式字段无效：{field}";
            return false;
        }

        return true;
    }
}
