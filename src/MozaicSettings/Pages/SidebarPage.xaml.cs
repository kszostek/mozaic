using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Mozaic.Calendars;
using Mozaic.Core.Calendars;
using Mozaic.Settings.Dialogs;

namespace Mozaic.Settings.Pages;

/// <summary>A calendar in the list: never with its address, which is a secret.</summary>
internal sealed record CalendarItem(CalendarSource Source, string Status)
{
    public string Name => Source.Name;
    public Brush Brush { get; } = new SolidColorBrush(Color.FromRgb((byte)(Source.Color >> 16), (byte)(Source.Color >> 8), (byte)Source.Color));
}

/// <summary>A calendar of the Google account, which can be switched off.</summary>
internal sealed class GoogleItem(GoogleCalendar calendar, bool shown, Action<GoogleItem> changed)
{
    private bool _shown = shown;

    public string Id => calendar.Id;
    public string Name => calendar.Name;
    public Brush Brush { get; } = new SolidColorBrush(Color.FromRgb((byte)(calendar.Color >> 16), (byte)(calendar.Color >> 8), (byte)calendar.Color));

    public bool Shown
    {
        get => _shown;
        set
        {
            _shown = value;
            changed(this);
        }
    }
}

public partial class SidebarPage : UserControl, IPage
{
    private readonly CalendarStore _store = new(App.DataDir);
    private readonly GoogleStore _google = new(App.DataDir);
    private List<CalendarSource> _calendars = new();
    private GoogleAccount? _account;
    private int _request;

    public SidebarPage() => InitializeComponent();

    public void OnShown()
    {
        _calendars = _store.Load();
        ShowCalendars();
        _account = _google.Load();
        _ = ShowGoogleAsync();
    }

    // =====================================================================================
    // Google account
    // =====================================================================================

    /// <summary>Asks Google which calendars there are. What was there last time is visible at once.</summary>
    private async Task ShowGoogleAsync()
    {
        int request = ++_request;
        bool connected = _account != null;
        ConnectButton.Content = L.T("Connect a Google account");
        ConnectButton.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;
        DisconnectButton.Visibility = GoogleCard.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Collapsed;
        if (_account is not { } account)
        {
            GoogleList.ItemsSource = null;
            return;
        }
        ShowGoogleCalendars(_google.LoadCalendars());
        GoogleText.Text = L.T("Asking Google for the calendars…");
        var (calendars, problem) = await Task.Run(() =>
        {
            try { return (new GoogleClient(account).Calendars(), CalendarProblem.None); }
            catch (GoogleException e) { return ((List<GoogleCalendar>?)null, e.Problem); }
        });
        if (request != _request) return; // something else happened in the meantime
        if (calendars != null)
        {
            ShowGoogleCalendars(calendars);
            GoogleText.Text = L.T("Connected. The side column shows the calendars that are ticked:");
            return;
        }
        GoogleText.Text = GoogleDialog.ProblemText(problem);
        if (problem is CalendarProblem.SignIn or CalendarProblem.BadClient)
        {
            ConnectButton.Content = L.T("Sign in again");
            ConnectButton.Visibility = Visibility.Visible;
        }
        else RetryButton.Visibility = Visibility.Visible;
    }

    private void ShowGoogleCalendars(List<GoogleCalendar> calendars) =>
        GoogleList.ItemsSource = calendars.Select(c => new GoogleItem(c, !_account!.Off.Contains(c.Id), Switched)).ToList();

    private void Switched(GoogleItem item)
    {
        if (_account == null) return;
        _account = _account with { Off = item.Shown ? _account.Off.Where(id => id != item.Id).ToList() : _account.Off.Append(item.Id).Distinct().ToList() };
        SaveGoogle();
    }

    private void SaveGoogle()
    {
        Try(() => _google.Save(_account!));
        MozaicClient.Post("sidebar refresh");
    }

    private void Try(Action save)
    {
        try { save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Window.GetWindow(this)!, L.T("Could not save: ") + e.Message, "Mozaic", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Retry_Click(object sender, RoutedEventArgs e) => _ = ShowGoogleAsync();

    private void Connect_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new GoogleDialog(_account) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() != true) return;
        _account = dlg.Result! with { Off = _account?.Off ?? Array.Empty<string>() };
        SaveGoogle();
        dlg.Owner?.Activate();
        _ = ShowGoogleAsync();
    }

    private void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        if (_account is not { } account) return;
        if (MessageBox.Show(Window.GetWindow(this)!, L.T("Disconnect the Google account from Mozaic? Nothing changes in Google Calendar. To connect it again you need the file from Google, or a new access."), "Mozaic",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        _account = null;
        Try(_google.Delete);
        MozaicClient.Post("sidebar refresh");
        Task.Run(() => new GoogleClient(account).Revoke()); // without a connection the key stays valid at Google, but nobody has it any more
        _ = ShowGoogleAsync();
    }

    // =====================================================================================
    // Calendars with an address
    // =====================================================================================

    private void ShowCalendars()
    {
        Calendars.ItemsSource = _calendars.Select(c => new CalendarItem(c, CalendarCheck.KindOf(c.Address))).ToList();
        NoCalendars.Visibility = _calendars.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Save()
    {
        Try(() => _store.Save(_calendars));
        ShowCalendars();
        MozaicClient.Post("sidebar refresh");
    }

    private void AddCalendar_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new AddCalendarsDialog(_calendars) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() != true) return;
        _calendars.AddRange(dlg.Result);
        Save();
    }

    private void EditCalendar_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CalendarItem item) return;
        var dlg = new CalendarDialog(item.Source) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() != true) return;
        _calendars[_calendars.IndexOf(item.Source)] = dlg.Result!;
        Save();
    }

    private void RemoveCalendar_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CalendarItem item) return;
        if (MessageBox.Show(Window.GetWindow(this)!, L.F("Remove the calendar \"{0}\" from Mozaic? Nothing changes in Google Calendar.", item.Name), "Mozaic",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        _calendars.Remove(item.Source);
        Save();
    }
}
