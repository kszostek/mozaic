using System.IO;
using Mozaic.Calendars;
using Mozaic.Core.Calendars;

namespace Mozaic.Settings.Dialogs;

/// <summary>Tries out the address of a calendar, and says in words what came of it (never the address).</summary>
internal static class CalendarCheck
{
    internal sealed record Outcome(string? Name, int Events, CalendarProblem Problem);

    /// <summary>Downloads the calendar: its own name and how much there is in the next 30 days.</summary>
    public static Task<Outcome> RunAsync(string address)
    {
        var today = DateTime.Today;
        return Task.Run(() =>
        {
            var (text, problem) = CalendarDownload.Get(address);
            if (text == null) return new Outcome(null, 0, problem);
            try
            {
                var calendar = ICalendar.Parse(text);
                return new Outcome(calendar.Name, calendar.Between(today, today.AddDays(30)).Count, CalendarProblem.None);
            }
            catch (FormatException) { return new Outcome(null, 0, CalendarProblem.NoCalendar); }
        });
    }

    public static string Describe(Outcome o, string address) => o.Problem switch
    {
        CalendarProblem.None => L.F("It works. Events in the next 30 days: {0}", o.Events),
        CalendarProblem.BadAddress => L.T("This is not an address of a calendar."),
        CalendarProblem.NoConnection => L.T("The calendar could not be downloaded. Is there an internet connection?"),
        CalendarProblem.NotFound when CalendarAddress.IsGooglePublic(address) => L.T("This is the public address, but the calendar is not public. Copy the secret address instead."),
        CalendarProblem.NotFound => L.T("There is no calendar at this address. Was it copied completely?"),
        CalendarProblem.TooLarge => L.T("This calendar is too large."),
        _ => L.T("The address does not lead to a calendar. You need the secret address in iCal format (it ends with .ics)."),
    };

    /// <summary>What an address leads to, without the address.</summary>
    public static string KindOf(string address) => CalendarAddress.Normalize(address) switch
    {
        null => L.T("the address is not valid"),
        var file when Path.IsPathRooted(file) => L.F("File {0}", Path.GetFileName(file)),
        var url when CalendarAddress.IsGoogle(url) => L.T("Google Calendar"),
        var url => L.F("Calendar from {0}", new Uri(url).Host),
    };
}
