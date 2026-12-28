using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Mozaic.Calendars;
using Mozaic.Core.Calendars;

namespace Mozaic.Settings;

/// <summary>
/// Signing in to Google the way it is meant for programs on a computer (RFC 8252 with PKCE): the person signs in on
/// Google's own page in their own browser, and Google hands a one-time code to a port of this computer that is open just
/// for that. Mozaic never sees the password.
/// </summary>
internal static class GoogleSignIn
{
    /// <exception cref="GoogleException">It did not work, or the person said no.</exception>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public static async Task<GoogleAccount> RunAsync(string clientId, string clientSecret, Action<string> openBrowser, CancellationToken cancel, string? server = null)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var redirect = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
        string state = Random(24), verifier = Random(48);
        openBrowser(GoogleClient.SignInPage(clientId, redirect, state, Base64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), server));
        while (true)
        {
            using var browser = await listener.AcceptTcpClientAsync(cancel);
            var query = await ReadRequestAsync(browser, cancel);
            // Browsers also ask for an icon, and anything else on this computer could knock too: only the right answer counts.
            if (query == null || query.GetValueOrDefault("state") != state)
            {
                await AnswerAsync(browser, 404, "", cancel);
                continue;
            }
            if (query.GetValueOrDefault("code") is not { Length: > 0 } code)
            {
                await AnswerAsync(browser, 200, L.T("Google Calendar was not connected. You can close this page."), cancel);
                throw new GoogleException(CalendarProblem.SignIn, query.GetValueOrDefault("error") == "access_denied" ? "access_denied" : "no code");
            }
            await AnswerAsync(browser, 200, L.T("Done. You can close this page and go back to Mozaic."), cancel);
            return await Task.Run(() => GoogleClient.Finish(clientId, clientSecret, code, verifier, redirect, server), cancel);
        }
    }

    private static string Random(int bytes) => Base64(RandomNumberGenerator.GetBytes(bytes));
    private static string Base64(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>What stands behind the question mark in the first line of the request.</summary>
    private static async Task<Dictionary<string, string>?> ReadRequestAsync(TcpClient browser, CancellationToken cancel)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        patience.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var buffer = new byte[16 * 1024];
            int length = 0;
            while (length < buffer.Length)
            {
                int read = await browser.GetStream().ReadAsync(buffer.AsMemory(length), patience.Token);
                if (read == 0) break;
                length += read;
                if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n")) break;
            }
            var parts = Encoding.ASCII.GetString(buffer, 0, length).Split("\r\n")[0].Split(' ');
            if (parts.Length < 2 || parts[0] != "GET" || !parts[1].StartsWith("/?", StringComparison.Ordinal)) return null;
            var query = new Dictionary<string, string>();
            foreach (var pair in parts[1][2..].Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0) query[WebUtility.UrlDecode(pair[..eq])] = WebUtility.UrlDecode(pair[(eq + 1)..]);
            }
            return query;
        }
        catch (Exception e) when (e is System.IO.IOException or SocketException || (e is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            return null;
        }
    }

    private static async Task AnswerAsync(TcpClient browser, int status, string text, CancellationToken cancel)
    {
        var page = text.Length == 0 ? "" : "<!doctype html><html><head><meta charset=\"utf-8\"><title>Mozaic</title></head>" +
            "<body style=\"font:18px 'Segoe UI',sans-serif;display:grid;place-items:center;height:90vh;margin:0;color-scheme:light dark\"><p>" + WebUtility.HtmlEncode(text) + "</p></body></html>";
        var body = Encoding.UTF8.GetBytes(page);
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {(status == 200 ? "200 OK" : "404 Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n");
        try
        {
            await browser.GetStream().WriteAsync(head.Concat(body).ToArray(), cancel);
            await browser.GetStream().FlushAsync(cancel);
        }
        catch (Exception e) when (e is System.IO.IOException or SocketException) { }
    }
}
