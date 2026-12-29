using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Common;

/// <summary>轻量 5 段 Cron 解析器：分 时 日 月 周，支持 *、*/n、a-b、a-b/n、列表。</summary>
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

    public static CronSchedule Parse(string expression)
    {
        if (!TryParse(expression, out var schedule, out var error))
        {
            throw new BusinessException(error);
        }

        return schedule!;
    }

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

        var daysOfWeek = rawWeekdays.Select(x => x == 7 ? 0 : x).ToHashSet();
        if (minutes.Count == 0 || hours.Count == 0 || daysOfMonth.Count == 0 || months.Count == 0 || daysOfWeek.Count == 0)
        {
            error = "Cron 表达式无效：字段不能为空";
            return false;
        }

        var domRestricted = !parts[2].TrimStart().StartsWith('*');
        var dowRestricted = !parts[4].TrimStart().StartsWith('*');
        schedule = new CronSchedule(minutes, hours, daysOfMonth, months, daysOfWeek, domRestricted, dowRestricted);
        return true;
    }

    public DateTime? GetNextOccurrence(DateTime from)
    {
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
