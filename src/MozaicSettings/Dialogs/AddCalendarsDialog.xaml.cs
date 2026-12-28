using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Mozaic.Calendars;
using Mozaic.Core.Calendars;

namespace Mozaic.Settings.Dialogs;

/// <summary>A calendar about to be added. Its address is a secret and never shown.</summary>
internal sealed class FoundCalendar(string address, uint color) : INotifyPropertyChanged
{
    private string _name = "", _status = "";
    private uint _color = color;
    private Brush? _brush;

    public string Address => address;
    public CalendarProblem? Problem { get; set; } // null = not known yet

    public string Name
    {
        get => _name;
        // An address pasted into the wrong box would end up on the screen and in the log.
        set => Set(ref _name, CalendarAddress.FindAll(value).Count > 0 ? _name : value, nameof(Name));
    }

    public uint Color { get => _color; set => Set(ref _color, value, nameof(Color)); }
    public string Status { get => _status; set => Set(ref _status, value, nameof(Status)); }
    public Brush? StatusBrush { get => _brush; set => Set(ref _brush, value, nameof(StatusBrush)); }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, string name)
    {
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>
/// Adds any number of calendars: while it is open, every calendar address copied in Google Calendar is picked up from the
/// clipboard. Nothing else from the clipboard is looked at, except when "Paste addresses" is clicked.
/// </summary>
public partial class AddCalendarsDialog : Window
{
    private const int WM_CLIPBOARDUPDATE = 0x031D;
    [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    private readonly List<CalendarSource> _existing;
    private readonly ObservableCollection<FoundCalendar> _found = new();

    /// <summary>The calendars to add, after OK.</summary>
    internal List<CalendarSource> Result { get; private set; } = new();

    internal AddCalendarsDialog(IEnumerable<CalendarSource> existing)
    {
        InitializeComponent();
        Soft.Dress(this);
        _existing = existing.ToList();
        FoundList.ItemsSource = _found;
        Hint(null);
        Update();
        Loaded += (_, _) =>
        {
            PasteButton.Focus();
            var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!;
            source.AddHook(OnMessage);
            AddClipboardFormatListener(source.Handle);
            PickUp(); // the first address may have been copied before
        };
        Closed += (_, _) => RemoveClipboardFormatListener(new WindowInteropHelper(this).Handle);
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        // Not inside the message: the program that copied may still hold the clipboard.
        if (msg == WM_CLIPBOARDUPDATE) Dispatcher.BeginInvoke(PickUp);
        return IntPtr.Zero;
    }

    private static string ClipboardText()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
        catch (ExternalException) { return ""; } // another program holds the clipboard
    }

    private void PickUp()
    {
        if (!IsVisible) return; // closed in the meantime
        var addresses = CalendarAddress.FindAll(ClipboardText()).Where(CalendarAddress.IsGoogleFeed).ToList();
        if (addresses.Count > 0) Add(addresses);
    }

    private void Paste_Click(object sender, RoutedEventArgs e) => Paste();
    private void Paste_Executed(object sender, ExecutedRoutedEventArgs e) => Paste();

    private void Paste()
    {
        var addresses = CalendarAddress.FindAll(ClipboardText());
        if (addresses.Count == 0) Hint(L.T("There is no address of a calendar in the clipboard."));
        else Add(addresses);
    }

    internal void Add(IEnumerable<string> addresses)
    {
        int known = 0;
        foreach (var address in addresses)
        {
            if (_existing.Any(c => c.Address == address))
            {
                known++;
                continue;
            }
            var item = _found.FirstOrDefault(f => f.Address == address);
            if (item is { Problem: null or CalendarProblem.None }) continue; // copied twice
            if (item == null)
            {
                item = new FoundCalendar(address, CalendarStore.NextColor(_existing.Select(c => c.Color).Concat(_found.Select(f => f.Color))));
                _found.Add(item);
            }
            _ = CheckAsync(item);
        }
        Hint(known > 0 ? L.T("This calendar is already in Mozaic.") : null);
        Update();
        if (_found.Count > 0) Dispatcher.BeginInvoke(Scroll.ScrollToEnd, System.Windows.Threading.DispatcherPriority.Background);
    }

    private async Task CheckAsync(FoundCalendar item)
    {
        item.Problem = null;
        Say(item, L.T("Downloading…"), "TextFillColorSecondaryBrush");
        var outcome = await CalendarCheck.RunAsync(item.Address);
        item.Problem = outcome.Problem;
        bool ok = outcome.Problem == CalendarProblem.None;
        if (item.Name.Trim().Length == 0) item.Name = ok ? outcome.Name ?? L.T("Calendar") : CalendarCheck.KindOf(item.Address);
        Say(item, CalendarCheck.Describe(outcome, item.Address), ok ? "SystemFillColorSuccessBrush" : "SystemFillColorCriticalBrush");
        Update();
    }

    private void Say(FoundCalendar item, string text, string brush) => (item.Status, item.StatusBrush) = (text, TryFindResource(brush) as Brush ?? Brushes.Gray);

    private void Hint(string? text) =>
        HintText.Text = text ?? L.T("Whoever knows these addresses can read the calendars, so they are not shown here and are stored encrypted. Other calendars in the iCal format and .ics files work too: copy the address and click “Paste addresses”.");

    /// <summary>Only what works can be added, and only when everything is checked.</summary>
    private void Update()
    {
        int good = _found.Count(f => f.Problem == CalendarProblem.None);
        EmptyText.Visibility = _found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        OkButton.Content = L.F("Add ({0})", good);
        OkButton.IsEnabled = good > 0 && _found.All(f => f.Problem != null);
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is FoundCalendar item) _found.Remove(item);
        Update();
    }

    private void Open_Click(object sender, RoutedEventArgs e) => CalendarDialog.OpenGoogleSettings();

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        Result = _found.Where(f => f.Problem == CalendarProblem.None)
            .Select(f => new CalendarSource(f.Name.Trim().Length > 0 ? f.Name.Trim() : L.T("Calendar"), f.Color, f.Address)).ToList();
        DialogResult = true;
    }
}
