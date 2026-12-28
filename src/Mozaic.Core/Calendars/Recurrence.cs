using System.Globalization;

namespace Mozaic.Core.Calendars;

/// <summary>A repeating date (RRULE of RFC 5545): "every second Tuesday", "the last Friday of the month", ...</summary>
public sealed class Recurrence
{
    private enum Frequency { Daily, Weekly, Monthly, Yearly }

    private const int MaxPeriods = 200_000;

    private Frequency _frequency;
    private int _interval = 1;
    private int? _count;
    private readonly List<(int Ordinal, DayOfWeek Day)> _byDay = new();
    private readonly List<int> _byMonthDay = new(), _byMonth = new(), _bySetPos = new(), _byWeekNo = new(), _byYearDay = new();
    private DayOfWeek _weekStart = DayOfWeek.Monday;

    /// <summary>The end as it is written in the rule ("20261231T225959Z"), or null.</summary>
    public string? Until { get; private set; }

    /// <summary>Null when the rule repeats more often than daily or cannot be read.</summary>
    public static Recurrence? Parse(string rule)
    {
        var r = new Recurrence();
        bool known = false;
        foreach (var part in rule.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq < 0) continue;
            string value = part[(eq + 1)..].Trim().ToUpperInvariant();
            IEnumerable<int> Numbers() => value.Split(',').Select(v => int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ? n : 0).Where(n => n != 0);
            switch (part[..eq].Trim().ToUpperInvariant())
            {
                case "FREQ":
                    known = true;
                    switch (value)
                    {
                        case "DAILY": r._frequency = Frequency.Daily; break;
                        case "WEEKLY": r._frequency = Frequency.Weekly; break;
                        case "MONTHLY": r._frequency = Frequency.Monthly; break;
                        case "YEARLY": r._frequency = Frequency.Yearly; break;
                        default: return null;
                    }
                    break;
                case "INTERVAL": r._interval = Math.Max(1, Numbers().FirstOrDefault(1)); break;
                case "COUNT": r._count = Numbers().FirstOrDefault(1); break;
                case "UNTIL": r.Until = value; break;
                case "BYMONTHDAY": r._byMonthDay.AddRange(Numbers()); break;
                case "BYMONTH": r._byMonth.AddRange(Numbers()); break;
                case "BYSETPOS": r._bySetPos.AddRange(Numbers()); break;
                case "BYWEEKNO": r._byWeekNo.AddRange(Numbers()); break;
                case "BYYEARDAY": r._byYearDay.AddRange(Numbers()); break;
                case "WKST": r._weekStart = Day(value) ?? DayOfWeek.Monday; break;
                case "BYDAY":
                    foreach (var d in value.Split(','))
                    {
                        if (d.Length < 2 || Day(d[^2..]) is not { } day) continue;
                        r._byDay.Add((int.TryParse(d[..^2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ? n : 0, day));
                    }
                    break;
            }
        }
        return known ? r : null;
    }

    private static DayOfWeek? Day(string s) => s switch
    {
        "MO" => DayOfWeek.Monday, "TU" => DayOfWeek.Tuesday, "WE" => DayOfWeek.Wednesday, "TH" => DayOfWeek.Thursday,
        "FR" => DayOfWeek.Friday, "SA" => DayOfWeek.Saturday, "SU" => DayOfWeek.Sunday, _ => null,
    };

    /// <summary>
    /// The occurrences from <paramref name="from"/> on, in order, beginning with <paramref name="start"/> itself.
    /// The time of day is the one of the start. Stop enumerating when you have enough.
    /// </summary>
    /// <param name="until">Last possible occurrence (the caller knows the time zone of UNTIL).</param>
    public IEnumerable<DateTime> Occurrences(DateTime start, DateTime from, DateTime? until)
    {
        var time = start.TimeOfDay;
        int count = 0;
        // Without COUNT nothing before "from" has to be looked at.
        int period = _count == null && from > start ? Math.Max(0, PeriodsBetween(start.Date, from.Date) / _interval - 1) : 0;
        bool startSeen = period > 0;
        for (int i = 0; i < MaxPeriods; i++, period++)
        {
            DateTime first;
            try { first = PeriodStart(start.Date, period * _interval); }
            catch (ArgumentOutOfRangeException) { yield break; } // the end of time
            if (until != null && first > until.Value.Date.AddDays(1)) yield break;
            foreach (var day in Days(first, start))
            {
                var at = day + time;
                if (at < start) continue;
                if (!startSeen)
                {
                    startSeen = true;
                    // The start counts even when the rule does not describe it.
                    if (at != start)
                    {
                        if (start >= from) yield return start;
                        if (++count >= _count) yield break;
                    }
                }
                if (at > until) yield break;
                if (at >= from) yield return at;
                if (++count >= _count) yield break;
            }
        }
    }

    private int PeriodsBetween(DateTime start, DateTime to) => _frequency switch
    {
        Frequency.Daily => (to - start).Days,
        Frequency.Weekly => (to - start).Days / 7,
        Frequency.Monthly => (to.Year - start.Year) * 12 + to.Month - start.Month,
        _ => to.Year - start.Year,
    };

    private DateTime PeriodStart(DateTime start, int n) => _frequency switch
    {
        Frequency.Daily => start.AddDays(n),
        Frequency.Weekly => start.AddDays(-(((int)start.DayOfWeek - (int)_weekStart + 7) % 7) + 7 * n),
        Frequency.Monthly => new DateTime(start.Year, start.Month, 1).AddMonths(n),
        _ => new DateTime(start.Year, 1, 1).AddYears(n),
    };

    /// <summary>The days of one period (a day, week, month or year) the rule selects.</summary>
    private IEnumerable<DateTime> Days(DateTime first, DateTime start)
    {
        IEnumerable<DateTime> days = _frequency switch
        {
            Frequency.Daily => ByMonth(first) && ByMonthDay(first) && ByWeekday(first) ? new[] { first } : Array.Empty<DateTime>(),
            Frequency.Weekly => Enumerable.Range(0, 7).Select(i => first.AddDays(i))
                .Where(d => (_byDay.Count > 0 ? ByWeekday(d) : d.DayOfWeek == start.DayOfWeek) && ByMonth(d)),
            Frequency.Monthly => ByMonth(first) ? InMonth(first, start) : Array.Empty<DateTime>(),
            _ => InYear(first, start),
        };
        if (_bySetPos.Count == 0) return days;
        var all = days.ToList();
        return _bySetPos.Select(p => p > 0 ? p - 1 : all.Count + p).Where(p => p >= 0 && p < all.Count).Distinct().Order().Select(p => all[p]);
    }

    private bool ByMonth(DateTime d) => _byMonth.Count == 0 || _byMonth.Contains(d.Month);
    private bool ByWeekday(DateTime d) => _byDay.Count == 0 || _byDay.Any(b => b.Day == d.DayOfWeek);
    private bool ByMonthDay(DateTime d) =>
        _byMonthDay.Count == 0 || _byMonthDay.Any(m => m == d.Day || (m < 0 && DateTime.DaysInMonth(d.Year, d.Month) + m + 1 == d.Day));

    private IEnumerable<DateTime> InMonth(DateTime first, DateTime start)
    {
        int length = DateTime.DaysInMonth(first.Year, first.Month);
        var days = Enumerable.Range(0, length).Select(i => first.AddDays(i));
        if (_byDay.Count > 0) return days.Where(d => ByMonthDay(d) && _byDay.Any(b => b.Day == d.DayOfWeek && Nth(b.Ordinal, d.Day, length)));
        // The 31st simply does not happen in shorter months.
        return _byMonthDay.Count > 0 ? days.Where(ByMonthDay) : days.Where(d => d.Day == start.Day);
    }

    private IEnumerable<DateTime> InYear(DateTime first, DateTime start)
    {
        int length = DateTime.IsLeapYear(first.Year) ? 366 : 365;
        if (_byYearDay.Count > 0 || _byWeekNo.Count > 0)
            return Enumerable.Range(0, length).Select(i => first.AddDays(i)).Where(d => ByMonth(d) && ByWeekday(d) &&
                (_byYearDay.Count == 0 || _byYearDay.Contains(d.DayOfYear) || _byYearDay.Contains(d.DayOfYear - length - 1)) &&
                (_byWeekNo.Count == 0 || (_byWeekNo.Contains(ISOWeek.GetWeekOfYear(d)) && (_byDay.Count > 0 || d.DayOfWeek == start.DayOfWeek))));
        if (_byMonth.Count == 0 && _byDay.Count > 0 && _byMonthDay.Count == 0)
            return Enumerable.Range(0, length).Select(i => first.AddDays(i)).Where(d => _byDay.Any(b => b.Day == d.DayOfWeek && Nth(b.Ordinal, d.DayOfYear, length)));
        var months = _byMonth.Count > 0 ? _byMonth.Where(m => m is >= 1 and <= 12).Distinct().Order() : _byMonthDay.Count > 0 ? Enumerable.Range(1, 12) : new[] { start.Month }.AsEnumerable();
        return months.SelectMany(m => InMonth(new DateTime(first.Year, m, 1), start));
    }

    /// <summary>"2MO" is the second Monday, "-1FR" the last Friday, "TU" every Tuesday.</summary>
    private static bool Nth(int ordinal, int day, int length) =>
        ordinal == 0 || (ordinal > 0 ? (day - 1) / 7 + 1 == ordinal : (length - day) / 7 + 1 == -ordinal);
}
