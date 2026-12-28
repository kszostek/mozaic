using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Mozaic.Calendars;

namespace Mozaic.Settings.Dialogs;

/// <summary>Connects a Google account: a client of the person's own, then the sign-in in the browser.</summary>
public partial class GoogleDialog : Window
{
    // "Personal mode": no verification by Google, and the sign-in does not end after a week.
    private const string CreatePage = "https://console.cloud.google.com/auth/overview/personal";
    private const string EnablePage = "https://console.cloud.google.com/flows/enableapi?apiid=calendar-json.googleapis.com,tasks.googleapis.com";

    private readonly CancellationTokenSource _cancel = new();
    private readonly string? _server;
    private (string Id, string Secret)? _client;

    internal GoogleAccount? Result { get; private set; }

    /// <param name="before">The account that was connected: its client is used again.</param>
    internal GoogleDialog(GoogleAccount? before)
    {
        InitializeComponent();
        Soft.Dress(this);
        _server = before?.Server;
        if (before is { ClientId.Length: > 0 })
        {
            _client = (before.ClientId, before.ClientSecret);
            SignInButton.IsEnabled = true;
            Say(L.T("The access from last time is still here: just sign in. Only if that does not work, start with step 1."), null);
        }
        Closed += (_, _) => _cancel.Cancel();
    }

    internal static string ProblemText(CalendarProblem p) => L.T(p switch
    {
        CalendarProblem.SignIn => "Google does not accept the sign-in any more. Sign in again.",
        CalendarProblem.BadClient => "Google does not know the access from step 1 any more. Connect the account again.",
        CalendarProblem.NotEnabled => "The calendar is not switched on in the Google project (step 2). After switching it on, it can take a few minutes.",
        CalendarProblem.NoConnection => "Google could not be reached. Is there an internet connection?",
        _ => "Google gave an answer Mozaic does not understand.",
    });

    private void Say(string text, string? brush)
    {
        StatusText.Text = text;
        if (brush == null) StatusText.ClearValue(System.Windows.Controls.TextBlock.ForegroundProperty);
        else StatusText.Foreground = TryFindResource(brush) as Brush ?? Brushes.Gray;
    }

    private static void Open(string page)
    {
        try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); }
        catch (Exception) { }
    }

    private void Create_Click(object sender, RoutedEventArgs e) => Open(CreatePage);
    private void Enable_Click(object sender, RoutedEventArgs e) => Open(EnablePage);

    private void File_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = L.T("The file from Google"), Filter = L.T("File from Google") + "|*.json", InitialDirectory = Downloads() };
        if (dlg.ShowDialog(this) == true) UseFile(dlg.FileName);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = false)]
    private static extern string SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token);

    private static string Downloads()
    {
        try { return SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero); }
        catch (Exception e) when (e is COMException or IOException) { return ""; }
    }

    internal void UseFile(string path)
    {
        try { _client = new FileInfo(path).Length < 64 * 1024 ? GoogleAccount.ReadClient(File.ReadAllText(path)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _client = null; }
        SignInButton.IsEnabled = _client != null;
        if (_client == null) Say(L.T("This is not the file from step 1. Its name usually begins with client_secret."), "SystemFillColorCriticalBrush");
        else Say(L.T("The file fits. Now sign in."), "SystemFillColorSuccessBrush");
    }

    private void SignIn_Click(object sender, RoutedEventArgs e) => _ = SignInAsync(Open);

    internal async Task SignInAsync(Action<string> open)
    {
        if (_client is not { } client) return;
        SignInButton.IsEnabled = FileButton.IsEnabled = false;
        Say(L.T("Waiting for you to sign in in the browser…"), null);
        try
        {
            var account = await GoogleSignIn.RunAsync(client.Id, client.Secret, open, _cancel.Token, _server);
            if (!account.HasCalendars) Say(L.T("Google did not allow Mozaic to see the calendars. Sign in again and tick all the boxes on Google’s page."), "SystemFillColorCriticalBrush");
            else
            {
                Result = account;
                DialogResult = true;
                return;
            }
        }
        catch (OperationCanceledException) { return; }
        catch (GoogleException x)
        {
            Say(x.Problem == CalendarProblem.SignIn ? L.T("Google did not let Mozaic in. Use the account you created the access with, and allow both the calendars and the tasks.") : ProblemText(x.Problem),
                "SystemFillColorCriticalBrush");
        }
        SignInButton.IsEnabled = FileButton.IsEnabled = true;
        Activate();
    }
}
