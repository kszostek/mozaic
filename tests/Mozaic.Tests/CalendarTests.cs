using Mozaic.Core.Calendars;

namespace Mozaic.Tests;

public class CalendarTests
{
    [Fact]
    public void Google_calendars_are_read()
    {
        var page = GoogleApi.ReadCalendars("""
            {"nextPageToken":"p 2","items":[
              {"id":"me@example.com","summary":"me@example.com","backgroundColor":"#9fe1e7","primary":true},
              {"id":"pl#holiday@group.v.calendar.google.com","summary":"Holidays in Poland","summaryOverride":"Święta"},
              {"id":"gone","summary":"Gone","deleted":true}]}
            """);
        Assert.Equal("p 2", page.Next);
        Assert.Equal(new[] { new GoogleCalendar("me@example.com", "me@example.com", 0x9FE1E7, true), new GoogleCalendar("pl#holiday@group.v.calendar.google.com", "Święta", 0x4285F4, false) }, page.Items);
        // The '#' in an id would cut off the rest of the address.
        var path = GoogleApi.EventsPath("pl#holiday@group.v.calendar.google.com", new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc), "p 2");
        Assert.StartsWith("/calendar/v3/calendars/pl%23holiday%40group.v.calendar.google.com/events?singleEvents=true&", path);
        Assert.Contains("&timeMin=2027-01-01T00%3A00%3A00Z&timeMax=2027-02-01T00%3A00%3A00Z&", path);
        Assert.EndsWith("&pageToken=p%202", path);
        Assert.Throws<FormatException>(() => GoogleApi.ReadCalendars("<html>"));
        Assert.Throws<FormatException>(() => GoogleApi.ReadCalendars("[]"));
    }

    [Fact]
    public void Google_events_are_read()
    {
        var events = GoogleApi.ReadEvents("""
            {"items":[
              {"status":"confirmed","summary":"Urlop","eventType":"default","start":{"date":"2027-01-04"},"end":{"date":"2027-01-06"}},
              {"status":"confirmed","summary":" Rozmowa ","location":"Pokój 3\nPiętro 2","eventType":"default","start":{"dateTime":"2027-01-04T10:00:00-05:00"},"end":{"dateTime":"2027-01-04T10:45:00-05:00"}},
              {"status":"cancelled","start":{"date":"2027-01-04"},"end":{"date":"2027-01-05"}},
              {"status":"confirmed","summary":"Biuro","eventType":"workingLocation","start":{"date":"2027-01-04"},"end":{"date":"2027-01-05"}},
              {"status":"confirmed","summary":"Odrzucone","eventType":"default","attendees":[{"responseStatus":"accepted"},{"self":true,"responseStatus":"declined"}],"start":{"date":"2027-01-04"},"end":{"date":"2027-01-05"}},
              {"status":"confirmed","summary":"Zaproszenie","eventType":"default","attendees":[{"responseStatus":"declined"},{"self":true,"responseStatus":"needsAction"}],"start":{"dateTime":"2027-07-01T06:00:00Z"},"end":{"dateTime":"2027-07-01T06:00:00Z"}},
              {"status":"confirmed","visibility":"private","start":{"dateTime":"2027-01-05T12:00:00Z"},"end":{"dateTime":"2027-01-05T13:00:00Z"}},
              {"status":"confirmed","summary":"Babcia","eventType":"birthday","start":{"date":"2027-01-07"},"end":{"date":"2027-01-08"}}]}
            """, "zajęte", Warsaw).Items;
        Assert.Equal(new[]
        {
            new CalendarEvent("Urlop", At(2027, 1, 4), At(2027, 1, 6), true, null),
            new CalendarEvent("Rozmowa", At(2027, 1, 4).AddHours(16), At(2027, 1, 4).AddHours(16.75), false, "Pokój 3, Piętro 2"),
            new CalendarEvent("Zaproszenie", At(2027, 7, 1).AddHours(8), At(2027, 7, 1).AddHours(8), false, null),
            new CalendarEvent("zajęte", At(2027, 1, 5).AddHours(13), At(2027, 1, 5).AddHours(14), false, null),
            new CalendarEvent("Babcia", At(2027, 1, 7), At(2027, 1, 8), true, null),
        }, events);

        var list = EventList.Load(new EventList(events).Save());
        Assert.Equal(events, list.All);
        Assert.Equal("Urlop, zajęte", string.Join(", ", list.Between(At(2027, 1, 5), At(2027, 1, 6)).Select(e => e.Title)));
        Assert.Equal("Zaproszenie", list.Between(At(2027, 7, 1), At(2027, 7, 2)).Single().Title);
        Assert.Throws<FormatException>(() => EventList.Load("{}"));
        Assert.Throws<FormatException>(() => EventList.Load("[[1]]"));
    }

    [Fact]
    public void Google_tasks_and_errors_are_read()
    {
        var tasks = GoogleApi.ReadTasks("""
            {"items":[{"title":"Oddać książki","status":"needsAction","due":"2027-01-04T00:00:00.000Z"},
              {"title":"Kiedyś","status":"needsAction"},{"title":"Zrobione","status":"completed","due":"2027-01-04T00:00:00.000Z"}]}
            """).Items;
        Assert.Equal(new CalendarEvent("Oddać książki", At(2027, 1, 4), At(2027, 1, 5), true, null), Assert.Single(tasks));
        Assert.Empty(GoogleApi.ReadTasks("{}").Items);
        Assert.Equal("authError", GoogleApi.ReadError("""{"error":{"errors":[{"domain":"global","reason":"authError","message":"Invalid Credentials"}],"code":401}}"""));
        Assert.Equal("invalid_grant", GoogleApi.ReadError("""{"error":"invalid_grant","error_description":"Token has been expired or revoked."}"""));
        Assert.Equal("PERMISSION_DENIED", GoogleApi.ReadError("""{"error":{"code":403,"status":"PERMISSION_DENIED"}}"""));
        Assert.Equal("", GoogleApi.ReadError("<html>Bad gateway</html>"));
    }

    [Fact]
    public void Addresses_are_found_in_a_text()
    {
        const string a = "https://calendar.google.com/calendar/ical/me%40example.com/private-0a1b/basic.ics", b = "https://calendar.google.com/calendar/ical/c_1%40group.calendar.google.com/private-2c3d/basic.ics";
        Assert.Equal(new[] { a, b }, CalendarAddress.FindAll($"{a}\r\n{b}\r\n\r\n{a}\r\n"));
        Assert.Equal(new[] { a, b }, CalendarAddress.FindAll($"Work: {a} Home: <{b}>;"));
        Assert.Equal(new[] { "webcal://example.com/x.ics", @"C:\My calendars\a b.ics" }, CalendarAddress.FindAll("webcal://example.com/x.ics\n\"C:\\My calendars\\a b.ics\""));
        Assert.Empty(CalendarAddress.FindAll("Meeting at 10:30, room: 5; me@example.com\nmailto:me@example.com javascript:alert(1)"));
        Assert.Empty(CalendarAddress.FindAll(""));
    }

    [Fact]
    public void Only_addresses_of_google_calendars_are_picked_up_by_themselves()
    {
        const string secret = "https://calendar.google.com/calendar/ical/me%40example.com/private-0a1b/basic.ics", open = "https://calendar.google.com/calendar/ical/me%40example.com/public/basic.ics";
        Assert.True(CalendarAddress.IsGoogleFeed(secret) && !CalendarAddress.IsGooglePublic(secret));
        Assert.True(CalendarAddress.IsGoogleFeed(open) && CalendarAddress.IsGooglePublic(open));
        Assert.False(CalendarAddress.IsGoogleFeed("https://calendar.google.com/calendar/embed?src=me%40example.com"));
        Assert.False(CalendarAddress.IsGoogleFeed("https://calendar.google.com.example.com/calendar/ical/x/basic.ics"));
        Assert.False(CalendarAddress.IsGoogleFeed("https://example.com/calendar.ics"));
        Assert.Equal("https://example.com/x.ics", CalendarAddress.Normalize(" webcal://example.com/x.ics "));
    }

    private static readonly TimeZoneInfo Warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    private static ICalendar Calendar(params string[] events) => ICalendar.Parse(
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nX-WR-CALNAME:Praca\\, dom\r\n" +
        string.Concat(events.Select(e => "BEGIN:VEVENT\r\n" + e.Trim().Replace("\r", "").Replace("\n", "\r\n") + "\r\nEND:VEVENT\r\n")) +
        "END:VCALENDAR\r\n", Warsaw);

    private static DateTime At(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0);

    private static string Days(ICalendar c, DateTime from, DateTime to) =>
        string.Join(' ', c.Between(from, to).Select(e => e.Start.ToString(e.AllDay ? "MM-dd" : "MM-dd'T'HH:mm")));

    /// <summary>Like Days, for a rule that starts on 2027-01-04 (a Monday) at 9:00.</summary>
    private static string Rule(string rule, int days = 60, string start = "20270104T090000") =>
        Days(Calendar($"UID:a\nDTSTART;TZID=Europe/Warsaw:{start}\nDTEND;TZID=Europe/Warsaw:{start[..9]}100000\nRRULE:{rule}\nSUMMARY:x"), At(2027, 1, 1), At(2027, 1, 1).AddDays(days));

    [Fact]
    public void Reads_a_single_event()
    {
        var c = Calendar("""
            UID:1@google.com
            DTSTART:20261228T130000Z
            DTEND:20261228T143000Z
            SUMMARY:Spotkanie\, które ma bardzo długą nazwę i dlatego jest zapisane w dwó
             ch wierszach\; naprawdę
            LOCATION:Sala 3\nWarszawa
            DESCRIPTION:DTSTART:20200101T000000Z
            BEGIN:VALARM
            TRIGGER:-PT10M
            SUMMARY:alarm
            END:VALARM
            """);
        Assert.Equal("Praca, dom", c.Name);
        var e = Assert.Single(c.Between(At(2026, 12, 28), At(2026, 12, 29)));
        Assert.Equal("Spotkanie, które ma bardzo długą nazwę i dlatego jest zapisane w dwóch wierszach; naprawdę", e.Title);
        Assert.Equal("Sala 3, Warszawa", e.Location);
        Assert.Equal(At(2026, 12, 28, 14), e.Start);
        Assert.Equal(At(2026, 12, 28, 15, 30), e.End);
        Assert.False(e.AllDay);
        Assert.Empty(c.Between(At(2026, 12, 29), At(2026, 12, 30)));
    }

    [Fact]
    public void All_day_events_end_before_their_last_day()
    {
        var c = Calendar("UID:1\nDTSTART;VALUE=DATE:20261224\nDTEND;VALUE=DATE:20261227\nSUMMARY:Święta", "UID:2\nDTSTART;VALUE=DATE:20261231\nSUMMARY:Sylwester");
        var e = c.Between(At(2026, 12, 1), At(2026, 12, 31))[0];
        Assert.True(e.AllDay);
        Assert.False(e.IsOn(At(2026, 12, 23)));
        Assert.True(e.IsOn(At(2026, 12, 24)));
        Assert.True(e.IsOn(At(2026, 12, 26)));
        Assert.False(e.IsOn(At(2026, 12, 27)));
        Assert.Equal("Sylwester", Assert.Single(c.Between(At(2026, 12, 31), At(2027, 1, 1))).Title);
        Assert.Empty(c.Between(At(2027, 1, 1), At(2027, 1, 2)));
    }

    [Fact]
    public void Times_in_other_zones_are_shown_in_local_time()
    {
        var c = Calendar("UID:1\nDTSTART;TZID=America/New_York:20260315T100000\nDTEND;TZID=America/New_York:20260315T110000\nSUMMARY:x",
            "UID:2\nDTSTART;TZID=Pacific Standard Time:20260601T090000\nDURATION:PT1H30M\nSUMMARY:y",
            "UID:3\nDTSTART:20260601T070000\nDTEND:20260601T080000\nSUMMARY:the same time everywhere");
        // New York is already in summer time, Warsaw not yet: 5 hours.
        Assert.Equal("03-15T15:00", Days(c, At(2026, 3, 15), At(2026, 3, 16)));
        var june = c.Between(At(2026, 6, 1), At(2026, 6, 2));
        Assert.Equal(At(2026, 6, 1, 7), june[0].Start);
        Assert.Equal(At(2026, 6, 1, 18), june[1].Start);
        Assert.Equal(At(2026, 6, 1, 19, 30), june[1].End);
    }

    [Fact]
    public void A_zone_only_the_calendar_knows()
    {
        var c = ICalendar.Parse("""
            BEGIN:VCALENDAR
            BEGIN:VTIMEZONE
            TZID:Biuro
            BEGIN:STANDARD
            DTSTART:16010101T030000
            TZOFFSETFROM:+0300
            TZOFFSETTO:+0200
            RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=10
            END:STANDARD
            BEGIN:DAYLIGHT
            DTSTART:16010101T020000
            TZOFFSETFROM:+0200
            TZOFFSETTO:+0300
            RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=3
            END:DAYLIGHT
            END:VTIMEZONE
            BEGIN:VEVENT
            UID:1
            DTSTART;TZID=Biuro:20260110T120000
            RRULE:FREQ=MONTHLY;BYMONTHDAY=10
            END:VEVENT
            END:VCALENDAR
            """, TimeZoneInfo.Utc);
        Assert.Equal("01-10T10:00", Days(c, At(2026, 1, 1), At(2026, 2, 1)));
        Assert.Equal("07-10T09:00", Days(c, At(2026, 7, 1), At(2026, 8, 1)));
    }

    [Theory]
    [InlineData("FREQ=DAILY;COUNT=3", "01-04T09:00 01-05T09:00 01-06T09:00")]
    [InlineData("FREQ=DAILY;INTERVAL=10;UNTIL=20270125T080000Z", "01-04T09:00 01-14T09:00 01-24T09:00")]
    [InlineData("FREQ=DAILY;INTERVAL=7;UNTIL=20270118T080000Z", "01-04T09:00 01-11T09:00 01-18T09:00")]
    [InlineData("FREQ=DAILY;INTERVAL=7;UNTIL=20270118", "01-04T09:00 01-11T09:00 01-18T09:00")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,WE;COUNT=4", "01-04T09:00 01-06T09:00 01-11T09:00 01-13T09:00")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=TU,SU;WKST=MO;COUNT=4", "01-04T09:00 01-05T09:00 01-10T09:00 01-19T09:00")]
    [InlineData("FREQ=WEEKLY;INTERVAL=3", "01-04T09:00 01-25T09:00 02-15T09:00")]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR;COUNT=3", "01-04T09:00 01-29T09:00 02-26T09:00")]
    [InlineData("FREQ=MONTHLY;BYDAY=1MO", "01-04T09:00 02-01T09:00 03-01T09:00")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=-1", "01-04T09:00 01-31T09:00 02-28T09:00")]
    [InlineData("FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1", "01-04T09:00 01-29T09:00 02-26T09:00")]
    [InlineData("FREQ=YEARLY;BYMONTH=1,2;BYMONTHDAY=4", "01-04T09:00 02-04T09:00")]
    public void Repeats(string rule, string expected) => Assert.Equal(expected, Rule(rule));

    [Fact]
    public void Repeats_far_in_the_future()
    {
        var c = Calendar("UID:1\nDTSTART;TZID=Europe/Warsaw:19990531T200000\nDTEND;TZID=Europe/Warsaw:19990531T210000\nRRULE:FREQ=MONTHLY",
            "UID:2\nDTSTART;VALUE=DATE:19840229\nRRULE:FREQ=YEARLY", "UID:3\nDTSTART;TZID=Europe/Warsaw:20100101T070000\nRRULE:FREQ=WEEKLY;BYDAY=TU");
        // The 31st does not exist in every month, February 29 not in every year.
        Assert.Equal("05-31T20:00", Days(c, At(2027, 5, 30), At(2027, 6, 1)));
        Assert.Equal("", Days(c, At(2027, 6, 30), At(2027, 7, 1)));
        Assert.Equal("", Days(c, At(2027, 2, 28), At(2027, 3, 2)));
        Assert.Equal("02-29 02-29T07:00", Days(c, At(2028, 2, 29), At(2028, 3, 1)));
    }

    [Fact]
    public void The_time_of_day_stays_when_the_clocks_change()
    {
        var c = Calendar("UID:1\nDTSTART;TZID=Europe/Warsaw:20260325T090000\nRRULE:FREQ=WEEKLY\nSUMMARY:x");
        Assert.Equal("03-25T09:00 04-01T09:00", Days(c, At(2026, 3, 20), At(2026, 4, 5)));
    }

    [Fact]
    public void Exceptions_of_a_repeating_event()
    {
        var c = Calendar("""
            UID:a
            DTSTART;TZID=Europe/Warsaw:20270104T090000
            DTEND;TZID=Europe/Warsaw:20270104T093000
            RRULE:FREQ=DAILY;COUNT=6
            EXDATE;TZID=Europe/Warsaw:20270105T090000
            EXDATE:20270106T080000Z
            RDATE;TZID=Europe/Warsaw:20270120T120000
            SUMMARY:Stand-up
            """, """
            UID:a
            RECURRENCE-ID;TZID=Europe/Warsaw:20270107T090000
            DTSTART;TZID=Europe/Warsaw:20270107T150000
            DTEND;TZID=Europe/Warsaw:20270107T153000
            SUMMARY:Stand-up później
            """, """
            UID:a
            RECURRENCE-ID:20270108T080000Z
            DTSTART;TZID=Europe/Warsaw:20270108T090000
            STATUS:CANCELLED
            SUMMARY:Stand-up
            """);
        Assert.Equal("01-04T09:00 01-07T15:00 01-09T09:00 01-20T12:00", Days(c, At(2027, 1, 1), At(2027, 2, 1)));
        Assert.Equal("Stand-up później", c.Between(At(2027, 1, 7), At(2027, 1, 8))[0].Title);
    }

    [Fact]
    public void Long_events_that_began_before()
    {
        var c = Calendar("UID:1\nDTSTART;TZID=Europe/Warsaw:20270104T220000\nDTEND;TZID=Europe/Warsaw:20270105T060000\nRRULE:FREQ=DAILY;COUNT=2\nSUMMARY:Dyżur");
        var on5 = c.Between(At(2027, 1, 5), At(2027, 1, 6));
        Assert.Equal(2, on5.Count);
        Assert.All(on5, e => Assert.True(e.IsOn(At(2027, 1, 5))));
        Assert.Single(c.Between(At(2027, 1, 6), At(2027, 1, 7)));
    }

    [Fact]
    public void All_day_events_come_first()
    {
        var c = Calendar("UID:1\nDTSTART:20270104T060000Z\nSUMMARY:a", "UID:2\nDTSTART;VALUE=DATE:20270104\nSUMMARY:b", "UID:3\nDTSTART:20270104T050000Z\nSUMMARY:c");
        Assert.Equal("b c a", string.Join(' ', c.Between(At(2027, 1, 4), At(2027, 1, 5)).Select(e => e.Title)));
    }

    [Fact]
    public void Broken_input()
    {
        Assert.Throws<FormatException>(() => ICalendar.Parse("<html>Zaloguj się</html>"));
        Assert.Throws<FormatException>(() => ICalendar.Parse(""));
        var c = Calendar("UID:1\nDTSTART:pojutrze\nSUMMARY:x", "SUMMARY:bez daty", "UID:2\nDTSTART:20270104T060000Z\nRRULE:FREQ=SECONDLY\nSUMMARY:dobre");
        Assert.Equal("dobre", Assert.Single(c.Between(At(2027, 1, 1), At(2027, 2, 1))).Title);
    }

    [Fact]
    public void A_large_calendar_is_read_quickly()
    {
        var events = Enumerable.Range(0, 5000).Select(i => $"UID:{i}\nDTSTART;TZID=Europe/Warsaw:{At(2010, 1, 1).AddDays(i):yyyyMMdd}T090000\nDTEND;TZID=Europe/Warsaw:{At(2010, 1, 1).AddDays(i):yyyyMMdd}T100000\nRRULE:FREQ=WEEKLY{(i % 2 == 0 ? ";UNTIL=20270101T000000Z" : "")}\nSUMMARY:e{i}").ToArray();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var c = Calendar(events);
        Assert.True(c.Between(At(2026, 12, 1), At(2027, 1, 1)).Count > 5000);
        Assert.True(watch.ElapsedMilliseconds < 3000, $"{watch.ElapsedMilliseconds} ms");
    }
}
