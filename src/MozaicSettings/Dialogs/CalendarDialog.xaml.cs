using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Mozaic.Calendars;

namespace Mozaic.Settings.Dialogs;

/// <summary>Changes the name, color or address of a calendar of the side column.</summary>
public partial class CalendarDialog : Window
{
    private readonly CalendarSource _before;

    internal CalendarSource? Result { get; private set; }

    internal CalendarDialog(CalendarSource calendar)
    {
        InitializeComponent();
        Soft.Dress(this);
        _before = calendar;
        AddressBox.Password = calendar.Address;
        NameBox.Text = calendar.Name;
        ColorPick.Color = calendar.Color;
        Loaded += (_, _) => NameBox.Focus();
    }

    private void Open_Click(object sender, RoutedEventArgs e) => OpenGoogleSettings();

    internal static void OpenGoogleSettings()
    {
        try { Process.Start(new ProcessStartInfo("https://calendar.google.com/calendar/r/settings") { UseShellExecute = true }); }
        catch (Exception) { }
    }

    private async void Check_Click(object sender, RoutedEventArgs e) => await CheckAsync();

    private async Task<bool> CheckAsync()
    {
        var address = AddressBox.Password;
        CheckButton.IsEnabled = OkButton.IsEnabled = false;
        Say(L.T("Downloading…"), null);
        var outcome = await CalendarCheck.RunAsync(address);
        CheckButton.IsEnabled = OkButton.IsEnabled = true;
        bool ok = outcome.Problem == CalendarProblem.None;
        if (ok && NameBox.Text.Trim().Length == 0) NameBox.Text = outcome.Name ?? L.T("Calendar");
        Say(CalendarCheck.Describe(outcome, address), ok ? "SystemFillColorSuccessBrush" : "SystemFillColorCriticalBrush");
        return ok;
    }

    private void Say(string text, string? brush)
    {
        CheckText.Text = text;
        if (brush == null) CheckText.ClearValue(System.Windows.Controls.TextBlock.ForegroundProperty);
        else CheckText.Foreground = TryFindResource(brush) as Brush ?? Brushes.Gray;
    }

    private async void Ok_Click(object sender, RoutedEventArgs e)
    {
        // Without a name the calendar is asked for its own, and a wrong address is noticed here instead of in the column.
        bool sameAddress = AddressBox.Password.Trim() == _before.Address && NameBox.Text.Trim().Length > 0;
        if (!sameAddress && !await CheckAsync()) return;
        Result = new CalendarSource(NameBox.Text.Trim(), ColorPick.Color, AddressBox.Password.Trim());
        DialogResult = true;
    }
}
