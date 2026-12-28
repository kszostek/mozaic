using System.Globalization;

namespace Mozaic;

/// <summary>
/// Tiny localization: English text is the key, translations live in a table.
/// The UI language follows Windows (Polish if the display language is Polish); override with MOZAIC_LANG=en|pl.
/// </summary>
internal static partial class L
{
    public static bool Polish { get; } = Detect();

    private static bool Detect()
    {
        var env = Environment.GetEnvironmentVariable("MOZAIC_LANG");
        if (!string.IsNullOrEmpty(env)) return env.StartsWith("pl", StringComparison.OrdinalIgnoreCase);
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pl";
    }

    static L() => AddTranslations(Pl);

    /// <summary>Implemented by apps that need more strings (the settings app).</summary>
    static partial void AddTranslations(Dictionary<string, string> pl);

    public static string T(string en) => Polish && Pl.TryGetValue(en, out var pl) ? pl : en;

    public static string F(string en, params object[] args) => string.Format(CultureInfo.CurrentCulture, T(en), args);

    private static readonly Dictionary<string, string> Pl = new(StringComparer.Ordinal)
    {
        // ---- Mozaic (tray, bar, notifications, launcher)
        ["Settings…"] = "Ustawienia…",
        ["Launch application…"] = "Uruchom aplikację…",
        ["Pause tiling"] = "Wstrzymaj kafelkowanie",
        ["Reload configuration"] = "Przeładuj konfigurację",
        ["Edit configuration file"] = "Edytuj plik konfiguracji",
        ["Open log"] = "Otwórz log",
        ["Start with Windows"] = "Uruchamiaj z Windows",
        ["Restart"] = "Uruchom ponownie",
        ["Exit"] = "Zakończ",
        ["{0} window(s)"] = "okna: {0}",
        ["tiling paused"] = "kafelkowanie wstrzymane",
        ["tiling resumed"] = "kafelkowanie wznowione",
        ["config error"] = "błąd konfiguracji",
        ["{0} config errors"] = "błędy konfiguracji: {0}",
        ["Mozaic config"] = "Konfiguracja Mozaic",
        ["{0} errors. First: {1}"] = "Błędów: {0}. Pierwszy: {1}",
        ["Could not run: {0}"] = "Nie można uruchomić: {0}",
        ["Could not start {0}"] = "Nie można uruchomić {0}",
        ["Mozaic (tiling paused)"] = "Mozaic (kafelkowanie wstrzymane)",
        ["The settings app (MozaicSettings.exe) was not found next to Mozaic.exe."] = "Nie znaleziono aplikacji ustawień (MozaicSettings.exe) obok Mozaic.exe.",
        ["run › "] = "uruchom › ",
        ["window › "] = "okno › ",
        ["command › "] = "polecenie › ",
        ["indexing applications…"] = "indeksowanie aplikacji…",
        ["no matches"] = "brak wyników",
        ["run as a command"] = "uruchom jako polecenie",
        ["Run: "] = "Uruchom: ",
        ["Run command: "] = "Wykonaj polecenie: ",
        ["minimized"] = "zminimalizowane",
        ["app"] = "aplikacja",
        ["start menu"] = "menu Start",
        ["settings"] = "ustawienia",
        ["command"] = "polecenie",
        ["Mozaic is already running.\n\nUse the tray icon, \"mozaic-msg exit\", or start with --replace."] =
            "Mozaic już działa.\n\nUżyj ikony w zasobniku, \"mozaic-msg exit\" albo uruchom z --replace.",

        // ---- Keyboard pictures (settings guide and the cheat sheet): categories and labels
        ["Workspaces"] = "Obszary robocze",
        ["Focus"] = "Fokus",
        ["Move window"] = "Przesuwanie okna",
        ["Move to workspace"] = "Na obszar roboczy",
        ["Layout & size"] = "Układ i rozmiar",
        ["Window"] = "Okno",
        ["Launch"] = "Uruchamianie",
        ["Modes"] = "Tryby",
        ["Other"] = "Inne",
        ["focus"] = "fokus",
        ["parent"] = "rodzic",
        ["child"] = "dziecko",
        ["tiled ↔ floating"] = "kafel ↔ pływające",
        ["last window"] = "ostatnie okno",
        ["monitor"] = "monitor",
        ["move"] = "przesuń",
        ["ws to"] = "obszar na",
        ["ws"] = "obszar",
        ["scratchpad"] = "schowek",
        ["center"] = "wyśrodkuj",
        ["next ws"] = "nast. obszar",
        ["prev ws"] = "poprz. obszar",
        ["ws ⇄"] = "obszar ⇄",
        ["split ⇆"] = "podział ⇆",
        ["split ⇅"] = "podział ⇅",
        ["split"] = "podział",
        ["stacked"] = "stos",
        ["tabbed"] = "karty",
        ["next layout"] = "nast. układ",
        ["toggle split"] = "zmień podział",
        ["layout"] = "układ",
        ["balance"] = "wyrównaj",
        ["full screen"] = "pełny ekran",
        ["floating"] = "pływające",
        ["sticky"] = "przypięte",
        ["close"] = "zamknij",
        ["wider"] = "szersze",
        ["narrower"] = "węższe",
        ["taller"] = "wyższe",
        ["shorter"] = "niższe",
        ["resize"] = "rozmiar",
        ["gaps +"] = "odstępy +",
        ["gaps −"] = "odstępy −",
        ["gaps"] = "odstępy",
        ["terminal"] = "terminal",
        ["files"] = "pliki",
        ["run"] = "uruchom",
        ["windows"] = "okna",
        ["shortcuts"] = "skróty",
        ["launcher"] = "programy",
        ["exit mode"] = "wyjdź z trybu",
        ["skin"] = "skórka",
        ["mode"] = "tryb",
        ["reload"] = "przeładuj",
        ["restart"] = "restart",
        ["exit"] = "zakończ",
        ["confirm"] = "potwierdź",
        ["settings"] = "ustawienia",
        ["pause"] = "wstrzymaj",
        ["Space"] = "Spacja",
        ["cheat sheet"] = "ściągawka",

        // ---- Cheat sheet overlay
        ["release to hide"] = "puść, aby ukryć",
        ["{0} mode"] = "tryb {0}",
        ["no shortcuts on this layer"] = "brak skrótów na tej warstwie",

        // ---- Bar graphs
        ["no sensor"] = "brak czujnika",

        // ---- Dock
        ["Processor usage"] = "Użycie procesora",
        ["Processor frequency"] = "Częstotliwość procesora",
        ["Processor temperature"] = "Temperatura procesora",
        ["Graphics card usage"] = "Użycie karty graficznej",
        ["Memory usage"] = "Użycie pamięci",
        ["Network: download and upload"] = "Sieć: pobieranie i wysyłanie",
        ["Sound"] = "Dźwięk",
        ["No sound device"] = "Brak urządzenia dźwiękowego",
        ["Sound off"] = "Dźwięk wyłączony",
        ["Volume: {0}%"] = "Głośność: {0}%",
        ["Battery: {0}%"] = "Bateria: {0}%",
        ["Connected"] = "Połączono",
        ["Not connected"] = "Brak połączenia",
        ["Open"] = "Otwórz",
        ["New window"] = "Nowe okno",
        ["Close window"] = "Zamknij okno",
        ["Close all windows"] = "Zamknij wszystkie okna",
        ["Pin to the dock"] = "Przypnij do docka",
        ["Unpin from the dock"] = "Odepnij od docka",
        ["Move left"] = "Przesuń w lewo",
        ["Move right"] = "Przesuń w prawo",
        ["Dock settings…"] = "Ustawienia docka…",
        ["Task Manager"] = "Menedżer zadań",
        ["Show the Windows taskbar"] = "Pokaż pasek zadań Windows",
        ["Hide the dock"] = "Ukryj dock",
        ["Show the dock"] = "Pokaż dock",
        ["The dock is hidden. To bring it back: \"Show the dock\" in Mozaic's menu, or the command: dock show"] =
            "Dock jest ukryty. Aby go przywrócić: „Pokaż dock” w menu Mozaica albo polecenie: dock show",
        ["Sound settings"] = "Ustawienia dźwięku",
        ["Volume mixer"] = "Mikser głośności",
        ["Network settings"] = "Ustawienia sieci",
        ["The configuration could not be saved: {0}"] = "Nie udało się zapisać konfiguracji: {0}",
        ["nothing to undo"] = "nie ma czego cofnąć",
        ["nothing to redo"] = "nie ma czego ponowić",
        ["undo"] = "cofnij",
        ["redo"] = "ponów",
        ["swap"] = "zamień",
        ["main window"] = "okno główne",
        ["make main"] = "na główne",
        ["game mode"] = "tryb gry",
        ["Game mode"] = "Tryb gry",
        ["game mode on"] = "tryb gry włączony",
        ["game mode off"] = "tryb gry wyłączony",
        ["Mozaic (game mode)"] = "Mozaic (tryb gry)",
        ["side column"] = "kolumna",
        ["Side column"] = "Kolumna boczna",
        ["Side column settings…"] = "Ustawienia kolumny bocznej…",
        ["Hide the side column"] = "Ukryj kolumnę boczną",
        ["Go to today"] = "Przejdź do dzisiaj",
        ["Open Google Calendar"] = "Otwórz Kalendarz Google",
        ["Download the events now"] = "Pobierz wydarzenia teraz",
        ["Connect Google Calendar…"] = "Podłącz Kalendarz Google…",
        ["No calendar is connected yet."] = "Nie podłączono jeszcze żadnego kalendarza.",
        ["loading…"] = "wczytywanie…",
        ["no events"] = "brak wydarzeń",
        ["(no title)"] = "(bez tytułu)",
        ["all day"] = "cały dzień",
        ["from {0}"] = "od {0}",
        ["until {0}"] = "do {0}",
        ["today"] = "dziś",
        ["tomorrow"] = "jutro",
        ["yesterday"] = "wczoraj",
        ["the address is not valid"] = "adres jest nieprawidłowy",
        ["no connection"] = "brak połączenia",
        ["there is no calendar at this address"] = "pod tym adresem nie ma kalendarza",
        ["the address does not lead to a calendar"] = "adres nie prowadzi do kalendarza",
        ["the calendar is too large"] = "kalendarz jest za duży",
        ["sign in again (settings)"] = "zaloguj się ponownie (ustawienia)",
        ["not switched on in the Google project"] = "wyłączone w projekcie Google",
        ["Google account"] = "Konto Google",
        ["My calendar"] = "Mój kalendarz",
        ["Tasks"] = "Zadania",
        ["busy"] = "zajęte",
    };
}
