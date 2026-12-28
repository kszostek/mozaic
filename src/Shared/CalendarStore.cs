using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mozaic.Core.Calendars;

namespace Mozaic.Calendars;

/// <summary>A calendar shown in the side column. The address is a secret: whoever knows it can read the calendar.</summary>
internal sealed record CalendarSource(string Name, uint Color, string Address)
{
    public bool IsGoogle => CalendarAddress.IsGoogle(Address);
}

/// <summary>
/// The addresses of the calendars and what was downloaded from them last, encrypted for the current Windows user
/// (DPAPI). They are not in the config file, which people like to share.
/// </summary>
internal sealed class CalendarStore(string dataDir)
{
    public string FilePath => Path.Combine(dataDir, "calendars.dat");

    private string CachePath(CalendarSource c) => Path.Combine(dataDir, "calendar-" + Encrypted.NameFor(c.Address) + ".dat");

    /// <summary>Colors for new calendars, one after the other; neighbors in the list are easy to tell apart.</summary>
    private static readonly uint[] Palette =
    {
        0x4285F4, 0x33B679, 0xF4511E, 0x8E24AA, 0xF6BF26, 0x00ACC1, 0xE67C73, 0x0B8043,
        0xD81B60, 0x7986CB, 0xC0CA33, 0x8D6E63, 0xB39DDB, 0xEF6C00, 0x4DB6AC, 0x90A4AE,
    };

    /// <summary>A color that is not used yet, or the one that is used least.</summary>
    public static uint NextColor(IEnumerable<uint> used)
    {
        var count = used.CountBy(c => c).ToDictionary();
        return Palette.MinBy(c => count.GetValueOrDefault(c));
    }

    public List<CalendarSource> Load()
    {
        var list = new List<CalendarSource>();
        if (Encrypted.Read(FilePath) is not { } json) return list;
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var e in doc.RootElement.EnumerateArray())
                list.Add(new CalendarSource(e.GetProperty("name").GetString() ?? "", e.GetProperty("color").GetUInt32(), e.GetProperty("address").GetString() ?? ""));
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            list.Clear();
        }
        return list;
    }

    public void Save(IReadOnlyList<CalendarSource> calendars)
    {
        Directory.CreateDirectory(dataDir);
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartArray();
            foreach (var c in calendars)
            {
                w.WriteStartObject();
                w.WriteString("name", c.Name);
                w.WriteNumber("color", c.Color);
                w.WriteString("address", c.Address);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        Encrypted.Write(FilePath, ms.ToArray());
        // What was downloaded from calendars that are gone goes too.
        var keep = calendars.Select(CachePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.GetFiles(dataDir, "calendar-*.dat"))
            if (!keep.Contains(file)) File.Delete(file);
    }

    public string? LoadCopy(CalendarSource c) => Encrypted.Read(CachePath(c)) is { } data ? Encoding.UTF8.GetString(data) : null;

    public void SaveCopy(CalendarSource c, string text) => Encrypted.Write(CachePath(c), Encoding.UTF8.GetBytes(text));
}

/// <summary>Files only the current Windows user can read (DPAPI).</summary>
internal static unsafe partial class Encrypted
{
    /// <summary>Part of a file name that says nothing about the secret it belongs to.</summary>
    public static string NameFor(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)))[..16].ToLowerInvariant();

    public static byte[]? Read(string path)
    {
        try
        {
            return File.Exists(path) ? Protect(File.ReadAllBytes(path), encrypt: false) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void Write(string path, byte[] data)
    {
        var secret = Protect(data, encrypt: true) ?? throw new IOException("Windows could not encrypt the calendar data");
        File.WriteAllBytes(path + ".tmp", secret);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public int Size;
        public byte* Data;
    }

    [LibraryImport("crypt32.dll")]
    private static partial int CryptProtectData(Blob* data, char* description, Blob* entropy, IntPtr reserved, IntPtr prompt, uint flags, Blob* result);

    [LibraryImport("crypt32.dll")]
    private static partial int CryptUnprotectData(Blob* data, char** description, Blob* entropy, IntPtr reserved, IntPtr prompt, uint flags, Blob* result);

    private static byte[]? Protect(byte[] data, bool encrypt)
    {
        const uint noDialogs = 1; // CRYPTPROTECT_UI_FORBIDDEN
        if (data.Length == 0) return null;
        fixed (byte* p = data)
        {
            var input = new Blob { Size = data.Length, Data = p };
            Blob output = default;
            int ok = encrypt ? CryptProtectData(&input, null, null, 0, 0, noDialogs, &output) : CryptUnprotectData(&input, null, null, 0, 0, noDialogs, &output);
            if (ok == 0 || output.Data == null) return null;
            var result = new ReadOnlySpan<byte>(output.Data, output.Size).ToArray();
            Marshal.FreeHGlobal((IntPtr)output.Data); // LocalFree
            return result;
        }
    }
}

/// <summary>Why a calendar could not be read. The last three are about a Google account.</summary>
internal enum CalendarProblem { None, BadAddress, NoConnection, NotFound, NoCalendar, TooLarge, SignIn, NotEnabled, BadClient }

/// <summary>Fetches a calendar from its address with WinHTTP (part of Windows, follows its proxy settings).</summary>
internal static unsafe partial class CalendarDownload
{
    private const int MaxBytes = 40 * 1024 * 1024;


    /// <summary>Blocks: call it on a background thread.</summary>
    public static (string? Text, CalendarProblem Problem) Get(string address)
    {
        if (CalendarAddress.Normalize(address) is not { } where) return (null, CalendarProblem.BadAddress);
        byte[]? data;
        CalendarProblem problem;
        if (Path.IsPathRooted(where))
        {
            try { (data, problem) = (File.ReadAllBytes(where), CalendarProblem.None); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (null, CalendarProblem.NotFound); }
        }
        else
        {
            (int status, data, problem) = Request(new Uri(where));
            if (status is 401 or 403 or 404 or 410 or 400) return (null, CalendarProblem.NotFound);
            if (status is not (0 or 200)) return (null, CalendarProblem.NoConnection);
        }
        if (data == null) return (null, problem);
        var text = Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
        // A page to sign in, for example, when the address is not the secret one.
        return text.TrimStart().StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase) ? (text, CalendarProblem.None) : (null, CalendarProblem.NoCalendar);
    }

    private const string Dll = "winhttp.dll";
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)] private static partial IntPtr WinHttpOpen(string agent, uint access, string? proxy, string? bypass, uint flags);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)] private static partial IntPtr WinHttpConnect(IntPtr session, string server, ushort port, uint reserved);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr WinHttpOpenRequest(IntPtr connection, string verb, string path, string? version, string? referrer, IntPtr types, uint flags);
    [LibraryImport(Dll)] private static partial int WinHttpSetTimeouts(IntPtr handle, int resolve, int connect, int send, int receive);
    [LibraryImport(Dll)] private static partial int WinHttpSetOption(IntPtr handle, uint option, uint* value, uint size);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WinHttpSendRequest(IntPtr request, string? headers, int headersLength, byte* body, uint bodyLength, uint total, IntPtr context);
    [LibraryImport(Dll)] private static partial int WinHttpReceiveResponse(IntPtr request, IntPtr reserved);
    [LibraryImport(Dll)] private static partial int WinHttpQueryHeaders(IntPtr request, uint level, IntPtr name, uint* buffer, ref uint length, IntPtr index);
    [LibraryImport(Dll)] private static partial int WinHttpReadData(IntPtr request, byte* buffer, uint size, out uint read);
    [LibraryImport(Dll)] private static partial int WinHttpCloseHandle(IntPtr handle);

    /// <summary>One request: GET, or POST with a body. Data is null when there was no complete answer.</summary>
    public static (int Status, byte[]? Data, CalendarProblem Problem) Request(Uri uri, string? headers = null, string? body = null)
    {
        const uint automaticProxy = 4, secure = 0x00800000, decompression = 118, gzipAndDeflate = 3, statusCode = 19 | 0x20000000;
        IntPtr session = 0, connection = 0, request = 0;
        try
        {
            session = WinHttpOpen("iCalendar reader", automaticProxy, null, null, 0);
            if (session == 0) return (0, null, CalendarProblem.NoConnection);
            WinHttpSetTimeouts(session, 10_000, 10_000, 15_000, 30_000);
            connection = WinHttpConnect(session, uri.IdnHost, (ushort)uri.Port, 0);
            if (connection == 0) return (0, null, CalendarProblem.NoConnection);
            request = WinHttpOpenRequest(connection, body == null ? "GET" : "POST", uri.PathAndQuery, null, null, 0, uri.Scheme == "https" ? secure : 0);
            if (request == 0) return (0, null, CalendarProblem.BadAddress);
            uint value = gzipAndDeflate;
            WinHttpSetOption(request, decompression, &value, 4);
            var bytes = body == null ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(body);
            fixed (byte* b = bytes)
                if (WinHttpSendRequest(request, headers, headers?.Length ?? 0, b, (uint)bytes.Length, (uint)bytes.Length, 0) == 0 || WinHttpReceiveResponse(request, 0) == 0)
                    return (0, null, CalendarProblem.NoConnection);
            uint status = 0, size = 4;
            WinHttpQueryHeaders(request, statusCode, 0, &status, ref size, 0);
            using var data = new MemoryStream();
            var buffer = new byte[64 * 1024];
            fixed (byte* p = buffer)
            {
                while (true)
                {
                    if (WinHttpReadData(request, p, (uint)buffer.Length, out uint read) == 0) return (0, null, CalendarProblem.NoConnection);
                    if (read == 0) return ((int)status, data.ToArray(), CalendarProblem.None);
                    data.Write(buffer, 0, (int)read);
                    if (data.Length > MaxBytes) return (0, null, CalendarProblem.TooLarge);
                }
            }
        }
        finally
        {
            if (request != 0) WinHttpCloseHandle(request);
            if (connection != 0) WinHttpCloseHandle(connection);
            if (session != 0) WinHttpCloseHandle(session);
        }
    }
}
