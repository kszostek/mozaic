using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Mozaic.Core.Calendars;

/// <summary>Something that knows what happens when.</summary>
public interface ICalendarEvents
{
    List<CalendarEvent> Between(DateTime from, DateTime to);
}

/// <summary>Events that are already single ones, in local time.</summary>
public sealed class EventList(List<CalendarEvent> events) : ICalendarEvents
{
    public IReadOnlyList<CalendarEvent> All => events;

    public List<CalendarEvent> Between(DateTime from, DateTime to) =>
        events.Where(e => e.Start < to && (e.End > from || (e.End == e.Start && e.Start >= from))).OrderBy(e => e.Start).ToList();

    /// <summary>A compact copy to keep on the disk.</summary>
    public string Save()
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartArray();
            foreach (var e in events)
            {
                w.WriteStartArray();
                w.WriteStringValue(e.Title);
                w.WriteStringValue(e.Start.ToString("s", CultureInfo.InvariantCulture));
                w.WriteStringValue(e.End.ToString("s", CultureInfo.InvariantCulture));
                w.WriteBooleanValue(e.AllDay);
                w.WriteStringValue(e.Location);
                w.WriteEndArray();
            }
            w.WriteEndArray();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <exception cref="FormatException">The text is no saved copy.</exception>
    public static EventList Load(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            return new EventList(doc.RootElement.EnumerateArray().Select(e => new CalendarEvent(e[0].GetString() ?? "",
                DateTime.ParseExact(e[1].GetString()!, "s", CultureInfo.InvariantCulture), DateTime.ParseExact(e[2].GetString()!, "s", CultureInfo.InvariantCulture),
                e[3].GetBoolean(), e[4].GetString())).ToList());
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or IndexOutOfRangeException or ArgumentNullException)
        {
            throw new FormatException("not a saved list of events", e);
        }
    }
}

/// <summary>A calendar in somebody's Google account.</summary>
public sealed record GoogleCalendar(string Id, string Name, uint Color, bool Primary)
{
    /// <summary>The tasks are not a calendar for Google, but they are shown like one.</summary>
    public const string Tasks = "@tasks";
    public const uint TasksColor = 0x5C7CFA;
}

/// <summary>
/// The language of the Google Calendar and Google Tasks API: the addresses to ask and what the answers mean. Read-only,
/// and without any network access of its own.
/// </summary>
public static class GoogleApi
{
    public const string CalendarScope = "https://www.googleapis.com/auth/calendar.readonly", TasksScope = "https://www.googleapis.com/auth/tasks.readonly";

    /// <summary>One page of an answer.</summary>
    public sealed record Page<T>(List<T> Items, string? Next);

    // ---- Addresses (the part behind the server)

    public static string CalendarsPath(string? page) =>
        "/calendar/v3/users/me/calendarList?maxResults=250&fields=" + Escape("nextPageToken,items(id,summary,summaryOverride,backgroundColor,primary,deleted)") + PagePart(page);

    /// <summary>Everything between two days; repeating events come as single ones.</summary>
    public static string EventsPath(string calendar, DateTime from, DateTime to, string? page) =>
        $"/calendar/v3/calendars/{Escape(calendar)}/events?singleEvents=true&maxResults=2500&timeMin={Time(from)}&timeMax={Time(to)}&fields=" +
        Escape("nextPageToken,items(status,summary,location,eventType,visibility,start(date,dateTime),end(date,dateTime),attendees(self,responseStatus))") + PagePart(page);

    public static string TaskListsPath(string? page) => "/tasks/v1/users/@me/lists?maxResults=1000" + PagePart(page);

    public static string TasksPath(string list, DateTime from, DateTime to, string? page) =>
        // Google keeps only the day, as midnight UTC.
        $"/tasks/v1/lists/{Escape(list)}/tasks?showCompleted=false&maxResults=100&dueMin={from:yyyy-MM-dd}T00%3A00%3A00Z&dueMax={to:yyyy-MM-dd}T00%3A00%3A00Z" + PagePart(page);

    private static string Escape(string s) => Uri.EscapeDataString(s);
    private static string PagePart(string? page) => page == null ? "" : "&pageToken=" + Escape(page);
    private static string Time(DateTime local) => local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH'%3A'mm'%3A'ss'Z'", CultureInfo.InvariantCulture);

    // ---- Answers

    /// <exception cref="FormatException">Not the answer of the calendar API.</exception>
    public static Page<GoogleCalendar> ReadCalendars(string json) => Read(json, e =>
    {
        if (Text(e, "id") is not { Length: > 0 } id || Flag(e, "deleted")) return null;
        var name = Text(e, "summaryOverride") is { Length: > 0 } own ? own : Text(e, "summary") ?? "";
        return new GoogleCalendar(id, name, Color(Text(e, "backgroundColor")), Flag(e, "primary"));
    });

    /// <param name="busy">Title for events of which only the time may be seen.</param>
    public static Page<CalendarEvent> ReadEvents(string json, string busy, TimeZoneInfo? local = null) => Read(json, e =>
    {
        // Where somebody works is no event; what was declined does not take place for this person.
        if (Text(e, "status") == "cancelled" || Text(e, "eventType") == "workingLocation") return null;
        if (e.TryGetProperty("attendees", out var people) && people.EnumerateArray().Any(p => Flag(p, "self") && Text(p, "responseStatus") == "declined")) return null;
        if (Moment(e, "start", local) is not { } start) return null;
        var end = Moment(e, "end", local) ?? start;
        var title = Text(e, "summary") ?? (Text(e, "visibility") is "private" or "confidential" || !e.TryGetProperty("eventType", out _) ? busy : "");
        // The end of an all-day event is the day after it, as in this program.
        return new CalendarEvent(title.Trim(), start.Time, end.Time < start.Time ? start.Time : end.Time, start.AllDay, Text(e, "location")?.Trim() is { Length: > 0 } l ? l.ReplaceLineEndings(", ") : null);
    });

    public static Page<string> ReadTaskLists(string json) => Read(json, e => Text(e, "id"));

    public static Page<CalendarEvent> ReadTasks(string json) => Read(json, e =>
    {
        if (Text(e, "status") == "completed" || Flag(e, "deleted") || Text(e, "title") is not { } title || Text(e, "due") is not { Length: >= 10 } due) return null;
        return DateTime.TryParseExact(due[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? new CalendarEvent(title.Trim(), day, day.AddDays(1), true, null) : null;
    });

    /// <summary>The reason in an answer that is an error ("authError", "accessNotConfigured", "invalid_grant" …), or "".</summary>
    public static string ReadError(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("error", out var error)) return "";
            if (error.ValueKind == JsonValueKind.String) return error.GetString() ?? ""; // from the sign-in
            if (error.TryGetProperty("errors", out var list) && list.GetArrayLength() > 0 && Text(list[0], "reason") is { } reason) return reason;
            return Text(error, "status") ?? "";
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return ""; }
    }

    private static Page<T> Read<T>(string json, Func<JsonElement, T?> read) where T : class
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var items = new List<T>();
            if (doc.RootElement.TryGetProperty("items", out var list))
                foreach (var e in list.EnumerateArray())
                    if (read(e) is { } item) items.Add(item);
            return new Page<T>(items, Text(doc.RootElement, "nextPageToken"));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new FormatException("not an answer of Google", e); }
    }

    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static uint Color(string? hex) =>
        hex is { Length: 7 } && uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint c) ? c : 0x4285F4;

    private static (DateTime Time, bool AllDay)? Moment(JsonElement e, string name, TimeZoneInfo? local)
    {
        if (!e.TryGetProperty(name, out var m)) return null;
        if (Text(m, "date") is { } date)
            return DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? (day, true) : null;
        if (!DateTimeOffset.TryParse(Text(m, "dateTime"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var time)) return null;
        return (DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(time, local ?? TimeZoneInfo.Local).DateTime, DateTimeKind.Unspecified), false);
    }
}
