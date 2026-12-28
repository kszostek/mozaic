using System.Globalization;
using System.Text;

namespace Mozaic.Core.Calendars;

/// <summary>One event in local time. All-day events end at midnight after their last day.</summary>
public sealed record CalendarEvent(string Title, DateTime Start, DateTime End, bool AllDay, string? Location)
{
    /// <summary>Whether it takes place on a day (an event that ends at midnight does not touch the next day).</summary>
    public bool IsOn(DateTime day) => Start < day.Date.AddDays(1) && (End > day.Date || (End == Start && Start >= day.Date));
}

/// <summary>
/// Reads a calendar in the iCalendar format (RFC 5545), the one Google Calendar, Outlook and iCloud give out under a
/// secret address: single, all-day and repeating events with their exceptions, in any time zone.
/// </summary>
public sealed class ICalendar : ICalendarEvents
{
    private sealed record Property(string Name, Dictionary<string, string> Parameters, string Value);

    private sealed class Entry
    {
        public string Uid = "", Title = "";
        public string? Location;
        public DateTime Start, End; // in the event's own time zone
        public bool AllDay, Cancelled;
        public TimeZoneInfo? Zone; // null = "floating": the same time of day everywhere
        public Recurrence? Rule;
        public List<DateTime> Extra = new(); // RDATE
        public HashSet<DateTime> Without = new(); // as UTC (or as a date)
        public DateTime? Replaces; // RECURRENCE-ID, as UTC (or as a date)
    }

    private readonly TimeZoneInfo _local;
    private readonly List<Entry> _entries = new();
    private readonly Dictionary<string, TimeZoneInfo?> _zones = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Property>> _zoneDefinitions = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Name the calendar gives itself, if any.</summary>
    public string? Name { get; private set; }
    public int Count => _entries.Count;

    private ICalendar(TimeZoneInfo local) => _local = local;

    /// <exception cref="FormatException">The text is not a calendar.</exception>
    public static ICalendar Parse(string text, TimeZoneInfo? local = null)
    {
        var calendar = new ICalendar(local ?? TimeZoneInfo.Local);
        calendar.Read(text);
        return calendar;
    }

    // =====================================================================================
    // Reading
    // =====================================================================================

    /// <summary>Joins the lines that were folded after 75 characters.</summary>
    private static IEnumerable<string> Unfold(string text)
    {
        var line = new StringBuilder();
        foreach (var raw in text.Split('\n'))
        {
            var part = raw.TrimEnd('\r');
            if (part.Length > 0 && part[0] is ' ' or '\t')
            {
                line.Append(part, 1, part.Length - 1);
                continue;
            }
            if (line.Length > 0) yield return line.ToString();
            line.Clear().Append(part);
        }
        if (line.Length > 0) yield return line.ToString();
    }

    private static Property? ParseLine(string line)
    {
        bool quoted = false;
        int nameEnd = -1;
        var starts = new List<int>(2);
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"') quoted = !quoted;
            if (quoted) continue;
            if (c == ';')
            {
                if (nameEnd < 0) nameEnd = i;
                starts.Add(i + 1);
            }
            else if (c == ':')
            {
                if (nameEnd < 0) nameEnd = i;
                var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int p = 0; p < starts.Count; p++)
                {
                    var one = line[starts[p]..(p + 1 < starts.Count ? starts[p + 1] - 1 : i)];
                    int eq = one.IndexOf('=');
                    if (eq > 0) parameters[one[..eq]] = one[(eq + 1)..].Trim('"');
                }
                return new Property(line[..nameEnd].ToUpperInvariant(), parameters, line[(i + 1)..]);
            }
        }
        return null;
    }

    private void Read(string text)
    {
        bool calendar = false;
        var blocks = new Stack<string>();
        List<Property>? current = null; // of the VEVENT or VTIMEZONE that is being read
        var events = new List<List<Property>>();
        foreach (var line in Unfold(text))
        {
            if (ParseLine(line) is not { } p) continue;
            if (p.Name == "BEGIN")
            {
                var kind = p.Value.Trim().ToUpperInvariant();
                calendar |= kind == "VCALENDAR";
                blocks.Push(kind);
                if (kind is "VEVENT" or "VTIMEZONE") current = new List<Property>();
                else if (kind is "STANDARD" or "DAYLIGHT") current?.Add(p);
                continue;
            }
            if (p.Name == "END")
            {
                if (blocks.Count > 0) blocks.Pop();
                var kind = p.Value.Trim().ToUpperInvariant();
                if (kind == "VEVENT" && current != null) events.Add(current);
                if (kind == "VTIMEZONE" && current?.Find(x => x.Name == "TZID") is { } id) _zoneDefinitions[id.Value] = current;
                if (kind is "VEVENT" or "VTIMEZONE") current = null;
                continue;
            }
            if (blocks.Count == 0) continue;
            // Alarms inside of events have descriptions and times of their own.
            if (blocks.Peek() is "VEVENT" or "VTIMEZONE" or "STANDARD" or "DAYLIGHT") current?.Add(p);
            else if (blocks.Peek() == "VCALENDAR" && p.Name == "X-WR-CALNAME") Name = Unescape(p.Value);
        }
        if (!calendar) throw new FormatException("not a calendar in the iCalendar format");
        foreach (var e in events)
        {
            try
            {
                if (ReadEvent(e) is { } entry) _entries.Add(entry);
            }
            catch (Exception x) when (x is FormatException or ArgumentOutOfRangeException or OverflowException)
            {
                // One unreadable event must not hide the others.
            }
        }
    }

    private static string Unescape(string s)
    {
        if (!s.Contains('\\')) return s.Trim();
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 == s.Length) { sb.Append(s[i]); continue; }
            sb.Append(s[++i] is 'n' or 'N' ? '\n' : s[i]);
        }
        return sb.ToString().Trim();
    }

    private Entry? ReadEvent(List<Property> properties)
    {
        Property? Get(string name) => properties.Find(p => p.Name == name);
        if (Get("DTSTART") is not { } start) return null;
        var e = new Entry
        {
            Uid = Get("UID")?.Value ?? "",
            Title = Unescape(Get("SUMMARY")?.Value ?? "").Replace('\n', ' '),
            Location = Get("LOCATION") is { } l && Unescape(l.Value) is { Length: > 0 } where ? where.Replace("\n", ", ") : null,
            Cancelled = Get("STATUS")?.Value.Trim().Equals("CANCELLED", StringComparison.OrdinalIgnoreCase) == true,
        };
        (e.Start, e.AllDay, e.Zone) = ReadTime(start, start.Value);
        if (Get("DTEND") is { } end)
        {
            var (at, day, zone) = ReadTime(end, end.Value);
            // Flights end in another time zone than they started in.
            e.End = day || zone == e.Zone || zone == null || e.Zone == null ? at : TimeZoneInfo.ConvertTimeFromUtc(ToUtc(at, zone), e.Zone);
        }
        else if (Get("DURATION") is { } duration) e.End = e.Start + ReadDuration(duration.Value);
        else e.End = e.AllDay ? e.Start.AddDays(1) : e.Start;
        if (e.End < e.Start) e.End = e.Start;
        if (e.AllDay && e.End == e.Start) e.End = e.Start.AddDays(1);

        if (Get("RRULE") is { } rule) e.Rule = Recurrence.Parse(rule.Value);
        foreach (var p in properties.Where(p => p.Name == "EXDATE"))
            foreach (var v in p.Value.Split(',')) e.Without.Add(Key(ReadTime(p, v), e));
        foreach (var p in properties.Where(p => p.Name == "RDATE"))
        {
            foreach (var v in p.Value.Split(','))
            {
                var (at, _, zone) = ReadTime(p, v.Split('/')[0]);
                e.Extra.Add(zone == null || e.Zone == null || zone == e.Zone ? at : TimeZoneInfo.ConvertTimeFromUtc(ToUtc(at, zone), e.Zone));
            }
        }
        if (Get("RECURRENCE-ID") is { } id) e.Replaces = Key(ReadTime(id, id.Value), e);
        return e;
    }

    /// <summary>A moment that can be compared: UTC, or the date for all-day events.</summary>
    private DateTime Key((DateTime At, bool AllDay, TimeZoneInfo? Zone) t, Entry e) =>
        e.AllDay || t.AllDay ? t.At.Date : ToUtc(t.At, t.Zone ?? e.Zone);

    private (DateTime At, bool AllDay, TimeZoneInfo? Zone) ReadTime(Property p, string value)
    {
        value = value.Trim();
        var inv = CultureInfo.InvariantCulture;
        if (value.Length == 8) return (DateTime.ParseExact(value, "yyyyMMdd", inv), true, null);
        if (value.EndsWith('Z')) return (DateTime.ParseExact(value[..^1], "yyyyMMdd'T'HHmmss", inv), false, TimeZoneInfo.Utc);
        var at = DateTime.ParseExact(value, "yyyyMMdd'T'HHmmss", inv);
        return (at, false, p.Parameters.TryGetValue("TZID", out var id) ? Zone(id) : null);
    }

    private static TimeSpan ReadDuration(string s)
    {
        int sign = 1, number = 0;
        var total = TimeSpan.Zero;
        foreach (char c in s.Trim().ToUpperInvariant())
        {
            if (c == '-') sign = -1;
            else if (char.IsAsciiDigit(c)) number = number * 10 + (c - '0');
            else
            {
                total += c switch
                {
                    'W' => TimeSpan.FromDays(7 * number), 'D' => TimeSpan.FromDays(number), 'H' => TimeSpan.FromHours(number),
                    'M' => TimeSpan.FromMinutes(number), 'S' => TimeSpan.FromSeconds(number), _ => TimeSpan.Zero,
                };
                number = 0;
            }
        }
        return total * sign;
    }

    // =====================================================================================
    // Time zones
    // =====================================================================================

    private TimeZoneInfo Zone(string id)
    {
        if (!_zones.TryGetValue(id, out var zone))
        {
            // "Europe/Warsaw" (Google), "Central European Standard Time" (Outlook), "/freeassociation.sourceforge.net/Europe/Warsaw"
            foreach (var name in new[] { id, id.Split('/') is { Length: > 2 } parts ? parts[^2] + "/" + parts[^1] : id })
                if (TimeZoneInfo.TryFindSystemTimeZoneById(name, out zone)) break;
            zone ??= FromDefinition(id);
            _zones[id] = zone;
        }
        return zone ?? _local;
    }

    /// <summary>A time zone only the calendar itself describes: its offsets and when they begin.</summary>
    private TimeZoneInfo? FromDefinition(string id)
    {
        if (!_zoneDefinitions.TryGetValue(id, out var lines)) return null;
        var parts = new List<(bool Daylight, DateTime Start, TimeSpan To, (int Month, int Week, DayOfWeek Day)? Rule)>();
        (bool Daylight, DateTime Start, TimeSpan To, (int, int, DayOfWeek)?) part = default;
        bool open = false;
        foreach (var p in lines)
        {
            if (p.Name == "BEGIN")
            {
                if (open) parts.Add(part);
                part = (p.Value.Trim().Equals("DAYLIGHT", StringComparison.OrdinalIgnoreCase), default, default, null);
                open = true;
            }
            else if (p.Name == "DTSTART" && DateTime.TryParseExact(p.Value.TrimEnd('Z'), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)) part.Start = start;
            else if (p.Name == "TZOFFSETTO" && p.Value.Trim() is { Length: >= 5 } o && int.TryParse(o[1..3], out int h) && int.TryParse(o[3..5], out int m))
                part.To = new TimeSpan(h, m, 0) * (o[0] == '-' ? -1 : 1);
            else if (p.Name == "RRULE") part.Item4 = YearlyRule(p.Value);
        }
        if (open) parts.Add(part);
        if (parts.Count == 0) return null;
        var standard = parts.Where(p => !p.Daylight).DefaultIfEmpty(parts[0]).MaxBy(p => p.Start);
        var daylight = parts.Where(p => p.Daylight).OrderByDescending(p => p.Start).FirstOrDefault();
        try
        {
            if (standard.Rule is not { } toStandard || daylight.Rule is not { } toDaylight || daylight.To == standard.To)
                return TimeZoneInfo.CreateCustomTimeZone(id, standard.To, id, id);
            static TimeZoneInfo.TransitionTime At((int Month, int Week, DayOfWeek Day) r, DateTime start) =>
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1) + start.TimeOfDay, r.Month, r.Week, r.Day);
            var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date,
                daylight.To - standard.To, At(toDaylight, daylight.Start), At(toStandard, standard.Start));
            return TimeZoneInfo.CreateCustomTimeZone(id, standard.To, id, id, id, new[] { rule });
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>"FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU"</summary>
    private static (int, int, DayOfWeek)? YearlyRule(string rule)
    {
        int month = 0, week = 0;
        DayOfWeek day = DayOfWeek.Sunday;
        foreach (var part in rule.ToUpperInvariant().Split(';'))
        {
            if (part.StartsWith("BYMONTH=", StringComparison.Ordinal)) int.TryParse(part[8..], out month);
            else if (part.StartsWith("BYDAY=", StringComparison.Ordinal) && part.Length >= 9 && int.TryParse(part[6..^2], out week))
                day = (DayOfWeek)Array.IndexOf(new[] { "SU", "MO", "TU", "WE", "TH", "FR", "SA" }, part[^2..]);
        }
        if (week < 0) week = 5; // the last one
        return month is >= 1 and <= 12 && week is >= 1 and <= 5 && (int)day >= 0 ? (month, week, day) : null;
    }

    private DateTime ToUtc(DateTime at, TimeZoneInfo? zone)
    {
        zone ??= _local;
        at = DateTime.SpecifyKind(at, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(at)) at = at.AddHours(1); // skipped when the clocks go forward
        return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeToUtc(at, zone), DateTimeKind.Unspecified);
    }

    private DateTime ToLocal(DateTime at, TimeZoneInfo? zone) =>
        zone == null || zone.Equals(_local) ? at : DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(ToUtc(at, zone), DateTimeKind.Utc), _local), DateTimeKind.Unspecified);

    // =====================================================================================
    // Asking
    // =====================================================================================

    /// <summary>The events that take place between two local times, in order (all-day events first on each day).</summary>
    public List<CalendarEvent> Between(DateTime from, DateTime to)
    {
        var result = new List<CalendarEvent>();
        // Single occurrences that were moved, changed or cancelled.
        var replaced = _entries.Where(e => e.Replaces != null).Select(e => (e.Uid, e.Replaces!.Value)).ToHashSet();
        foreach (var e in _entries)
        {
            if (e.Cancelled) continue;
            if (e.Replaces != null || (e.Rule == null && e.Extra.Count == 0))
            {
                Add(e, e.Start);
                continue;
            }
            var length = e.End - e.Start;
            // A day more on both sides, because of the time zones.
            var first = from - length - TimeSpan.FromDays(1);
            var last = to.AddDays(1);
            var starts = e.Rule?.Occurrences(e.Start, first, Until(e)).TakeWhile(s => s < last) ?? new[] { e.Start };
            foreach (var s in starts.Concat(e.Extra.Where(x => x < last)).Distinct())
            {
                var key = e.AllDay ? s.Date : ToUtc(s, e.Zone);
                if (!e.Without.Contains(key) && !replaced.Contains((e.Uid, key))) Add(e, s);
            }
        }
        result.Sort((a, b) =>
        {
            int c = a.Start.Date.CompareTo(b.Start.Date);
            if (c == 0) c = b.AllDay.CompareTo(a.AllDay);
            if (c == 0) c = a.Start.CompareTo(b.Start);
            return c != 0 ? c : string.Compare(a.Title, b.Title, StringComparison.CurrentCulture);
        });
        return result;

        void Add(Entry e, DateTime start)
        {
            var end = start + (e.End - e.Start);
            if (!e.AllDay) (start, end) = (ToLocal(start, e.Zone), ToLocal(end, e.Zone));
            if (start < to && (end > from || (end == start && start >= from))) result.Add(new CalendarEvent(e.Title, start, end, e.AllDay, e.Location));
        }
    }

    private DateTime? Until(Entry e)
    {
        if (e.Rule?.Until is not { } text) return null;
        try
        {
            var (at, day, zone) = ReadTime(new Property("UNTIL", new Dictionary<string, string>(), text), text);
            if (day) return at.Date.AddDays(1).AddTicks(-1);
            if (e.AllDay) return at;
            return zone == null || e.Zone == null ? ToLocalOf(at, zone, e) : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(ToUtc(at, zone), DateTimeKind.Utc), e.Zone);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private DateTime ToLocalOf(DateTime at, TimeZoneInfo? zone, Entry e) => zone == null || e.Zone != null ? at : ToLocal(at, zone);
}
