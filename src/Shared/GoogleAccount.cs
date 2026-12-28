using System.IO;
using System.Text;
using System.Text.Json;
using Mozaic.Core.Calendars;

namespace Mozaic.Calendars;

/// <summary>
/// The connection to a Google account: Google Calendar and the tasks, read-only. The password never gets here; what is
/// stored is a key that only works together with the client the person made, and that they can take back at any time.
/// </summary>
/// <param name="Off">Calendars that are not shown. New ones in the account appear by themselves.</param>
/// <param name="Server">Only for tests: a server on this computer that plays Google.</param>
internal sealed record GoogleAccount(string ClientId, string ClientSecret, string RefreshToken, string Scopes, IReadOnlyList<string> Off, string? Server = null)
{
    public bool HasTasks => Scopes.Contains(GoogleApi.TasksScope, StringComparison.Ordinal);
    public bool HasCalendars => Scopes.Contains(GoogleApi.CalendarScope, StringComparison.Ordinal);

    public string Address(string google, string path) => (Server ?? google) + path;

    /// <summary>The client from the file Google lets you download, or null.</summary>
    public static (string Id, string Secret)? ReadClient(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var kind in new[] { "installed", "web" })
                if (doc.RootElement.TryGetProperty(kind, out var c) && c.TryGetProperty("client_id", out var id) && id.GetString() is { Length: > 0 } text)
                    return (text, c.TryGetProperty("client_secret", out var s) ? s.GetString() ?? "" : "");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { }
        return null;
    }
}

/// <summary>Keeps the connection, encrypted for the current Windows user like the addresses of the calendars.</summary>
internal sealed class GoogleStore(string dataDir)
{
    private string FilePath => Path.Combine(dataDir, "google.dat");

    public GoogleAccount? Load()
    {
        if (Encrypted.Read(FilePath) is not { } json) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            string Text(string name) => r.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
            // Only a server on this very computer may stand in for Google.
            var server = Text("server");
            return new GoogleAccount(Text("client_id"), Text("client_secret"), Text("refresh_token"), Text("scope"),
                r.TryGetProperty("off", out var off) ? off.EnumerateArray().Select(e => e.GetString() ?? "").ToList() : new List<string>(),
                Uri.TryCreate(server, UriKind.Absolute, out var u) && u.Scheme == "http" && u.IsLoopback ? server : null);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    public void Save(GoogleAccount account)
    {
        Directory.CreateDirectory(dataDir);
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("client_id", account.ClientId);
            w.WriteString("client_secret", account.ClientSecret);
            w.WriteString("refresh_token", account.RefreshToken);
            w.WriteString("scope", account.Scopes);
            w.WriteStartArray("off");
            foreach (var id in account.Off) w.WriteStringValue(id);
            w.WriteEndArray();
            if (account.Server != null) w.WriteString("server", account.Server);
            w.WriteEndObject();
        }
        Encrypted.Write(FilePath, ms.ToArray());
    }

    /// <summary>Forgets the account and everything that was downloaded from it.</summary>
    public void Delete()
    {
        File.Delete(FilePath);
        DeleteCopies();
    }

    public void DeleteCopies()
    {
        if (!Directory.Exists(dataDir)) return;
        foreach (var file in Directory.GetFiles(dataDir, "google-*.dat")) File.Delete(file);
    }

    // ---- What was downloaded last

    private string CachePath(string id) => Path.Combine(dataDir, "google-" + Encrypted.NameFor(id) + ".dat");
    private string ListPath => Path.Combine(dataDir, "google-list.dat");

    /// <summary>The calendars as they were last time.</summary>
    public List<GoogleCalendar> LoadCalendars()
    {
        var list = new List<GoogleCalendar>();
        if (Encrypted.Read(ListPath) is not { } json) return list;
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var e in doc.RootElement.EnumerateArray()) list.Add(new GoogleCalendar(e[0].GetString() ?? "", e[1].GetString() ?? "", e[2].GetUInt32(), e[3].GetBoolean()));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or IndexOutOfRangeException or FormatException) { list.Clear(); }
        return list;
    }

    public void SaveCalendars(IReadOnlyList<GoogleCalendar> calendars)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartArray();
            foreach (var c in calendars)
            {
                w.WriteStartArray();
                w.WriteStringValue(c.Id);
                w.WriteStringValue(c.Name);
                w.WriteNumberValue(c.Color);
                w.WriteBooleanValue(c.Primary);
                w.WriteEndArray();
            }
            w.WriteEndArray();
        }
        Encrypted.Write(ListPath, ms.ToArray());
        // The events of calendars that are gone go too.
        var keep = calendars.Select(c => CachePath(c.Id)).Append(ListPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.GetFiles(dataDir, "google-*.dat"))
            if (!keep.Contains(file)) File.Delete(file);
    }

    public EventList? LoadEvents(string id)
    {
        if (Encrypted.Read(CachePath(id)) is not { } data) return null;
        try { return EventList.Load(Encoding.UTF8.GetString(data)); }
        catch (FormatException) { return null; }
    }

    public void SaveEvents(string id, EventList events) => Encrypted.Write(CachePath(id), Encoding.UTF8.GetBytes(events.Save()));
}

/// <summary>A calendar could not be read. The message has nothing secret in it.</summary>
internal sealed class GoogleException(CalendarProblem problem, string reason) : Exception(problem + (reason.Length > 0 ? " (" + reason + ")" : ""))
{
    public CalendarProblem Problem => problem;
}

/// <summary>Asks Google. Every call blocks: on a background thread only.</summary>
internal sealed class GoogleClient(GoogleAccount account)
{
    private const string Calendar = "https://www.googleapis.com", TaskServer = "https://tasks.googleapis.com", SignIn = "https://oauth2.googleapis.com";
    private const int MaxPages = 60;

    private readonly object _lock = new();
    private string? _token; // works for an hour
    private long _tokenEnds;

    public GoogleAccount Account => account;

    /// <summary>All calendars of the account, the person's own first, and the tasks.</summary>
    public List<GoogleCalendar> Calendars()
    {
        var list = new List<GoogleCalendar>();
        if (account.HasCalendars) list.AddRange(All(p => Get(Calendar, GoogleApi.CalendarsPath(p)), GoogleApi.ReadCalendars));
        // The first calendar of an account is called like its e-mail address, which is not nice to read all day.
        list = list.OrderByDescending(c => c.Primary).Select(c => c.Primary && c.Name.Contains('@') ? c with { Name = L.T("My calendar") } : c).ToList();
        if (account.HasTasks) list.Add(new GoogleCalendar(GoogleCalendar.Tasks, L.T("Tasks"), GoogleCalendar.TasksColor, false));
        return list;
    }

    public EventList Events(string calendar, DateTime from, DateTime to)
    {
        if (calendar != GoogleCalendar.Tasks)
        {
            var busy = L.T("busy");
            return new EventList(All(p => Get(Calendar, GoogleApi.EventsPath(calendar, from, to, p)), json => GoogleApi.ReadEvents(json, busy)));
        }
        var tasks = new List<CalendarEvent>();
        foreach (var list in All(p => Get(TaskServer, GoogleApi.TaskListsPath(p)), GoogleApi.ReadTaskLists))
            tasks.AddRange(All(p => Get(TaskServer, GoogleApi.TasksPath(list, from, to, p)), GoogleApi.ReadTasks));
        return new EventList(tasks);
    }

    private static List<T> All<T>(Func<string?, string> get, Func<string, GoogleApi.Page<T>> read)
    {
        var items = new List<T>();
        string? page = null;
        for (int i = 0; i < MaxPages; i++)
        {
            GoogleApi.Page<T> answer;
            try { answer = read(get(page)); }
            catch (FormatException) { throw new GoogleException(CalendarProblem.NoCalendar, "answer"); }
            items.AddRange(answer.Items);
            if ((page = answer.Next) == null) break;
        }
        return items;
    }

    private string Get(string server, string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            var (status, data, problem) = CalendarDownload.Request(new Uri(account.Address(server, path)), "Authorization: Bearer " + Token(attempt > 0));
            if (data == null) throw new GoogleException(problem, "");
            var text = Encoding.UTF8.GetString(data);
            if (status == 200) return text;
            var reason = GoogleApi.ReadError(text);
            // The key for this hour may have been taken back early: once more with a new one.
            if (status == 401 && attempt == 0) continue;
            throw new GoogleException(status switch
            {
                401 => CalendarProblem.SignIn,
                403 when reason is "accessNotConfigured" or "SERVICE_DISABLED" => CalendarProblem.NotEnabled,
                403 when reason is "insufficientPermissions" or "ACCESS_TOKEN_SCOPE_INSUFFICIENT" => CalendarProblem.SignIn,
                404 or 410 => CalendarProblem.NotFound,
                _ => CalendarProblem.NoConnection, // too many questions, or trouble at Google: later again
            }, status + " " + reason);
        }
    }

    private string Token(bool renew)
    {
        lock (_lock) // several calendars at a time, one sign-in
        {
            if (_token != null && !renew && Environment.TickCount64 < _tokenEnds) return _token;
            var answer = Post(account, "/token", new()
            {
                ["client_id"] = account.ClientId, ["client_secret"] = account.ClientSecret, ["grant_type"] = "refresh_token", ["refresh_token"] = account.RefreshToken,
            });
            _tokenEnds = Environment.TickCount64 + Math.Max(60, answer.Seconds - 120) * 1000L;
            return _token = answer.Access;
        }
    }

    // =====================================================================================
    // Signing in
    // =====================================================================================

    private sealed record Tokens(string Access, string? Refresh, string Scopes, int Seconds);

    /// <summary>The page on which the person signs in, in their own browser.</summary>
    public static string SignInPage(string clientId, string redirect, string state, string challenge, string? server = null) =>
        (server ?? "https://accounts.google.com") + "/o/oauth2/v2/auth?" + Form(new()
        {
            ["client_id"] = clientId, ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = GoogleApi.CalendarScope + " " + GoogleApi.TasksScope,
            ["code_challenge"] = challenge, ["code_challenge_method"] = "S256", ["state"] = state, ["access_type"] = "offline", ["prompt"] = "consent",
        });

    /// <summary>Turns the code from the sign-in page into a lasting connection.</summary>
    public static GoogleAccount Finish(string clientId, string clientSecret, string code, string verifier, string redirect, string? server = null)
    {
        var account = new GoogleAccount(clientId, clientSecret, "", "", Array.Empty<string>(), server);
        var answer = Post(account, "/token", new()
        {
            ["client_id"] = clientId, ["client_secret"] = clientSecret, ["grant_type"] = "authorization_code", ["code"] = code, ["code_verifier"] = verifier, ["redirect_uri"] = redirect,
        });
        if (answer.Refresh is not { Length: > 0 } refresh) throw new GoogleException(CalendarProblem.SignIn, "no refresh token");
        return account with { RefreshToken = refresh, Scopes = answer.Scopes };
    }

    /// <summary>Tells Google that the key is not needed any more.</summary>
    public bool Revoke()
    {
        var (status, _, _) = CalendarDownload.Request(new Uri(account.Address(SignIn, "/revoke")), "Content-Type: application/x-www-form-urlencoded", Form(new() { ["token"] = account.RefreshToken }));
        return status == 200;
    }

    private static Tokens Post(GoogleAccount account, string path, Dictionary<string, string> form)
    {
        if (form["client_secret"].Length == 0) form.Remove("client_secret");
        var (status, data, problem) = CalendarDownload.Request(new Uri(account.Address(SignIn, path)), "Content-Type: application/x-www-form-urlencoded", Form(form));
        if (data == null) throw new GoogleException(problem, "");
        var text = Encoding.UTF8.GetString(data);
        if (status != 200)
        {
            var reason = GoogleApi.ReadError(text);
            throw new GoogleException(reason switch
            {
                "invalid_client" or "unauthorized_client" or "deleted_client" => CalendarProblem.BadClient,
                "invalid_grant" or "invalid_scope" or "access_denied" => CalendarProblem.SignIn,
                _ => CalendarProblem.NoConnection,
            }, status + " " + reason);
        }
        try
        {
            using var doc = JsonDocument.Parse(text);
            var r = doc.RootElement;
            return new Tokens(r.GetProperty("access_token").GetString()!, r.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString() : null,
                r.TryGetProperty("scope", out var scope) ? scope.GetString() ?? "" : "", r.TryGetProperty("expires_in", out var s) ? s.GetInt32() : 3600);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new GoogleException(CalendarProblem.NoConnection, "answer");
        }
    }

    private static string Form(Dictionary<string, string> values) =>
        string.Join('&', values.Select(v => Uri.EscapeDataString(v.Key) + "=" + Uri.EscapeDataString(v.Value)));
}
