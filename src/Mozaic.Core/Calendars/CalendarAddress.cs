namespace Mozaic.Core.Calendars;

/// <summary>What is an address of a calendar, and whose.</summary>
public static class CalendarAddress
{
    private const string Google = "https://calendar.google.com/", GoogleFeed = Google + "calendar/ical/";

    /// <summary>The address as it is used, or null when it is none: https, webcal or a file on this computer.</summary>
    public static string? Normalize(string address)
    {
        address = address.Trim().Trim('"');
        if (address.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase) || address.StartsWith("webcals://", StringComparison.OrdinalIgnoreCase))
            address = "https" + address[address.IndexOf(':')..];
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return null;
        if (uri.IsFile) return uri.LocalPath;
        return uri.Scheme is "https" or "http" && uri.Host.Length > 0 ? address : null;
    }

    public static bool IsGoogle(string address) => address.StartsWith(Google, StringComparison.OrdinalIgnoreCase);

    /// <summary>An address "in iCal format" from the settings of Google Calendar, secret or public.</summary>
    public static bool IsGoogleFeed(string address) =>
        address.StartsWith(GoogleFeed, StringComparison.OrdinalIgnoreCase) && address.Split('?')[0].EndsWith(".ics", StringComparison.OrdinalIgnoreCase);

    /// <summary>The public address: it only leads to something when the calendar is visible to everybody.</summary>
    public static bool IsGooglePublic(string address) => IsGoogleFeed(address) && address.Contains("/public/", StringComparison.OrdinalIgnoreCase);

    /// <summary>All addresses in a text, each once: one or several per line, also with something written next to them.</summary>
    public static List<string> FindAll(string text)
    {
        var found = new List<string>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // The name of a file can have spaces.
            var parts = Path.IsPathFullyQualified(line.Trim('"')) ? new[] { line } : line.Split(new[] { ' ', '\t', ';', '<', '>', '"' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
                if (Normalize(part) != null && !found.Contains(part.Trim('"'))) found.Add(part.Trim('"'));
        }
        return found;
    }
}
