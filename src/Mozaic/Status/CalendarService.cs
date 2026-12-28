using Mozaic.Calendars;
using Mozaic.Core.Calendars;
using Mozaic.Platform;
using Mozaic.UI;

namespace Mozaic.Status;

/// <summary>An event together with the name and color of its calendar.</summary>
internal sealed record DayEvent(CalendarEvent Event, string Calendar, uint Color, bool Google);

/// <summary>
/// Downloads the calendars now and then and looks up what happens when: everything in a Google account, and calendars with
/// an address of their own. All of that runs in the background; the main thread only gets finished lists. The last copy of
/// every calendar is kept, so there is something to show without a connection and right after the start.
/// </summary>
internal sealed class CalendarService(string dataDir)
{
    /// <param name="Key">Address, or the id in the Google account: never shown or logged.</param>
    private sealed record Source(string Key, string Name, uint Color, bool Google, Func<ICalendarEvents> Download, Func<ICalendarEvents?> Copy);
    private sealed record Loaded(Source Source, ICalendarEvents Events);

    private const int RetryMinutes = 2, AtOnce = 4;

    private readonly CalendarStore _store = new(dataDir);
    private readonly GoogleStore _google = new(dataDir);
    private readonly object _lock = new();
    private volatile Loaded[] _calendars = Array.Empty<Loaded>();
    private GoogleClient? _client; // of the thread that downloads
    private DateTime _from = DateTime.MaxValue, _to = DateTime.MinValue; // what to ask Google for, of the main thread
    private int _refreshMinutes = 15;
    private bool _hasAccount;
    private long _nextAt;
    private bool _copiesRead;
    private int _busy;

    /// <summary>Raised on the main thread when there is something new to show.</summary>
    public event Action? Changed;

    /// <summary>How many calendars are set up (known after the first load).</summary>
    public int Count { get; private set; }
    /// <summary>The first download is finished.</summary>
    public bool Ready { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    /// <summary>The calendars that could not be read last time, and why.</summary>
    public IReadOnlyList<(string Name, CalendarProblem Problem)> Problems { get; private set; } = Array.Empty<(string, CalendarProblem)>();

    /// <summary>Called every minute and when the side column appears: downloads when it is time to.</summary>
    public void Tick(int refreshMinutes)
    {
        if (Environment.TickCount64 >= _nextAt) Refresh(refreshMinutes);
    }

    /// <summary>Reads the list of calendars again and downloads them.</summary>
    public void Refresh(int refreshMinutes)
    {
        _refreshMinutes = refreshMinutes;
        _nextAt = Environment.TickCount64 + refreshMinutes * 60_000L;
        if (Interlocked.Exchange(ref _busy, 1) == 1)
        {
            _nextAt = Environment.TickCount64 + 5_000; // the list may just have changed
            return;
        }
        var month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        Widen(month.AddMonths(-6), month.AddMonths(13));
        var (from, to) = (_from, _to);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { Load(from, to); }
            catch (Exception e) { Log.Error("calendars", e); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        });
    }

    private bool Widen(DateTime from, DateTime to)
    {
        if (from >= _from && to <= _to) return false;
        (_from, _to) = (from < _from ? from : _from, to > _to ? to : _to);
        return true;
    }

    private void Load(DateTime from, DateTime to)
    {
        var problems = new List<(string, CalendarProblem)>();
        var own = _store.Load().Select(FromAddress).ToList();
        var account = _google.Load();
        if (account == null)
        {
            _client = null;
            _google.DeleteCopies(); // of an account that was disconnected while something was being downloaded
        }
        else if (_client == null || _client.Account with { Off = account.Off } != account) _client = new GoogleClient(account);

        if (!_copiesRead)
        {
            _copiesRead = true;
            var known = own.Concat(account == null ? Array.Empty<Source>() : FromGoogle(_google.LoadCalendars(), account, from, to)).ToList();
            Publish(known.Select(s => (s, s.Copy())).Where(x => x.Item2 != null).Select(x => new Loaded(x.s, x.Item2!)).ToList(), Math.Max(known.Count, account != null ? 1 : 0), account != null, null);
        }

        var before = _calendars;
        var ask = new List<Source>(own);
        var keep = new List<Source>(); // cannot be asked now
        if (account != null)
        {
            try
            {
                var list = _client!.Calendars();
                Try(() => _google.SaveCalendars(list));
                ask.InsertRange(0, FromGoogle(list, account, from, to));
            }
            catch (GoogleException e)
            {
                Log.Warn("Google account: " + e.Message);
                problems.Add((L.T("Google account"), e.Problem));
                keep.AddRange(FromGoogle(_google.LoadCalendars(), account, from, to));
            }
        }

        // Several at a time: with many calendars, one slow one would hold up all the others.
        var downloaded = new (ICalendarEvents? Events, CalendarProblem Problem)[ask.Count];
        Parallel.For(0, ask.Count, new ParallelOptions { MaxDegreeOfParallelism = AtOnce }, i =>
        {
            try { downloaded[i] = (ask[i].Download(), CalendarProblem.None); }
            catch (GoogleException e)
            {
                downloaded[i] = (null, e.Problem);
                // Never the address: the log is shared when something doesn't work.
                Log.Warn(ask[i].Google ? $"Google calendar {i + 1}: {e.Message}" : $"calendar \"{ask[i].Name}\": {e.Problem}");
            }
            catch (Exception e)
            {
                downloaded[i] = (null, CalendarProblem.NoCalendar);
                Log.Warn($"calendar {i + 1}: {e.GetType().Name}"); // the text could have the address in it
            }
        });
        var now = new List<Loaded>();
        foreach (var (s, (events, problem)) in ask.Zip(downloaded).Concat(keep.Select(k => (k, ((ICalendarEvents?)null, CalendarProblem.None)))))
        {
            if (events != null)
            {
                now.Add(new Loaded(s, events));
                continue;
            }
            // Some calendars somebody subscribed to exist only in the list: nothing anybody could do about it.
            if (problem != CalendarProblem.None && !(s.Google && problem == CalendarProblem.NotFound)) problems.Add((s.Name, problem));
            // What was there before is better than nothing.
            if (before.FirstOrDefault(b => b.Source.Key == s.Key) is { } old) now.Add(old with { Source = s });
        }
        Publish(now, Math.Max(ask.Count + keep.Count, account != null ? 1 : 0), account != null, problems);
    }

    private Source FromAddress(CalendarSource s) => new(s.Address, s.Name, s.Color, s.IsGoogle,
        () =>
        {
            var (text, problem) = CalendarDownload.Get(s.Address);
            if (text == null) throw new GoogleException(problem, "");
            var calendar = Parse(text) ?? throw new GoogleException(CalendarProblem.NoCalendar, "");
            Try(() => _store.SaveCopy(s, text));
            return calendar;
        },
        () => _store.LoadCopy(s) is { } text ? Parse(text) : null);

    private IEnumerable<Source> FromGoogle(List<GoogleCalendar> calendars, GoogleAccount account, DateTime from, DateTime to)
    {
        var client = _client!;
        return calendars.Where(c => !account.Off.Contains(c.Id)).Select(c => new Source("google:" + c.Id, c.Name, c.Color, true,
            () =>
            {
                var events = client.Events(c.Id, from, to);
                Try(() => _google.SaveEvents(c.Id, events));
                return events;
            },
            () => _google.LoadEvents(c.Id)));
    }

    /// <summary>A copy that cannot be written is no reason to show nothing.</summary>
    private static void Try(Action save)
    {
        try { save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("calendar copy: " + e.Message); }
    }

    private static ICalendar? Parse(string text)
    {
        try { return ICalendar.Parse(text); }
        catch (FormatException) { return null; }
    }

    /// <param name="problems">null: only the copies of the last time so far.</param>
    private void Publish(List<Loaded> calendars, int count, bool account, List<(string, CalendarProblem)>? problems)
    {
        _calendars = calendars.ToArray();
        Dispatcher.Post(() =>
        {
            Count = count;
            _hasAccount = account;
            if (problems != null)
            {
                Ready = true;
                Problems = problems;
                if (problems.Count < count) UpdatedAt = DateTime.Now;
                if (problems.Count > 0) _nextAt = Math.Min(_nextAt, Environment.TickCount64 + RetryMinutes * 60_000L);
            }
            Changed?.Invoke();
        });
    }

    /// <summary>Looks up the events between two days and hands them over on the main thread.</summary>
    public void Find(DateTime from, DateTime to, Action<List<DayEvent>> found)
    {
        // Google was only asked for the months around today. Somebody who looks further gets more; it is asked for once.
        if (_hasAccount && Widen(from.AddMonths(-2), to.AddMonths(2))) Refresh(_refreshMinutes);
        var calendars = _calendars;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            var list = new List<DayEvent>();
            try
            {
                lock (_lock)
                    foreach (var c in calendars)
                        list.AddRange(c.Events.Between(from, to).Select(e => new DayEvent(e, c.Source.Name, c.Source.Color, c.Source.Google)));
            }
            catch (Exception e)
            {
                Log.Error("calendar events", e);
            }
            // Several calendars: in order again.
            list = list.OrderBy(e => e.Event.Start.Date).ThenByDescending(e => e.Event.AllDay).ThenBy(e => e.Event.Start).ToList();
            Dispatcher.Post(() => found(list));
        });
    }
}
