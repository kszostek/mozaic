namespace Mozaic;

/// <summary>Polish texts of the settings app (English text is the key).</summary>
internal static partial class L
{
    static partial void AddTranslations(Dictionary<string, string> pl)
    {
        void A(string en, string text) => pl[en] = text;

        // ---- Window, navigation, save bar
        A("Mozaic Settings", "Ustawienia Mozaic");
        A("Tiling window manager", "Kafelkowy menedżer okien");
        A("Guide", "Przewodnik");
        A("General", "Ogólne");
        A("Appearance", "Wygląd");
        A("Bar", "Pasek");
        A("Keyboard shortcuts", "Skróty klawiszowe");
        A("Window rules", "Reguły okien");
        A("Workspaces", "Obszary robocze");
        A("Startup", "Uruchamianie");
        A("Config file", "Plik konfiguracji");
        A("Diagnostics", "Diagnostyka");
        A("Discard changes", "Odrzuć zmiany");
        A("Save and apply", "Zapisz i zastosuj");
        A("Saved and applied.", "Zapisano i zastosowano.");
        A("Saved. Mozaic is not running.", "Zapisano. Mozaic nie jest uruchomiony.");
        A("Could not save: ", "Nie można zapisać: ");
        A("Changes discarded.", "Zmiany odrzucone.");
        A("Save the changes before closing?", "Zapisać zmiany przed zamknięciem?");
        A("1 problem in the configuration", "1 problem w konfiguracji");
        A("{0} problems in the configuration", "Problemy w konfiguracji: {0}");
        A("Mozaic is running ({0} windows)", "Mozaic działa (okna: {0})");
        A("Mozaic is paused", "Mozaic jest wstrzymany");
        A("Mozaic is not running", "Mozaic nie jest uruchomiony");
        A("Start Mozaic", "Uruchom Mozaic");
        A("On", "Wł.");
        A("Off", "Wył.");
        A("OK", "OK");
        A("Cancel", "Anuluj");
        A("Edit", "Edytuj");
        A("Delete", "Usuń");
        A("Refresh", "Odśwież");

        // ---- Guide
        A("Welcome to Mozaic", "Witaj w Mozaic");
        A("Mozaic arranges your windows automatically, side by side and without overlapping, the way the i3 window manager does on Linux. Everything works from the keyboard, and the mouse works too.",
            "Mozaic sam układa okna obok siebie, bez nakładania się — tak jak menedżer okien i3 w Linuksie. Wszystko zrobisz z klawiatury, a mysz też działa.");
        A("Mozaic is not running. The shortcuts below work while it runs.", "Mozaic nie jest uruchomiony. Poniższe skróty działają, gdy Mozaic działa.");
        A("Hold {0} and press a key:", "Przytrzymaj {0} i naciśnij klawisz:");
        A("After {0} the keys below do this (Esc leaves the mode):", "Po {0} poniższe klawisze działają tak (Esc kończy tryb):");
        A("Hover a key to see the exact command.", "Najedź na klawisz, aby zobaczyć dokładne polecenie.");
        A("{0} mode", "tryb {0}");
        A("The basics", "Podstawy");
        A("Tiling", "Kafelkowanie");
        A("Layouts", "Układy");
        A("Floating windows", "Okna pływające");
        A("Mouse", "Mysz");
        A("Launcher", "Uruchamianie programów");
        A("New windows open next to the focused one and share the space. {split h} and {split v} decide whether the next window opens beside or below. {focus left} {focus down} {focus up} {focus right} move the focus; add Shift to move the window itself.",
            "Nowe okna otwierają się obok aktywnego i dzielą się miejscem. {split h} i {split v} decydują, czy następne okno otworzy się obok, czy pod spodem. {focus left} {focus down} {focus up} {focus right} przenoszą fokus; z Shiftem przesuwają samo okno.");
        A("{workspace number 1} … {workspace number 10} switch between workspaces, {move container to workspace number 1} … moves the window there. Windows on hidden workspaces stay out of sight until you come back.",
            "{workspace number 1} … {workspace number 10} przełączają obszary robocze, {move container to workspace number 1} … przenosi tam okno. Okna z ukrytych obszarów są niewidoczne, dopóki nie wrócisz.");
        A("{layout tabbed} shows windows as tabs, {layout stacking} stacks their titles, {layout toggle split} goes back to side by side. {focus parent} selects the whole container, so you can move several windows at once.",
            "{layout tabbed} pokazuje okna jako karty, {layout stacking} układa ich tytuły w stos, {layout toggle split} wraca do układu obok siebie. {focus parent} zaznacza cały kontener, więc możesz przenieść kilka okien naraz.");
        A("{floating toggle} lets a window float above the others and {focus mode_toggle} switches between floating and tiled windows. Dialogs float automatically. {move scratchpad} hides a window in the scratchpad, {scratchpad show} brings it back.",
            "{floating toggle} sprawia, że okno pływa nad innymi, a {focus mode_toggle} przełącza fokus między oknami pływającymi i kafelkami. Okna dialogowe pływają automatycznie. {move scratchpad} chowa okno do schowka, {scratchpad show} je przywraca.");
        A("Drag a window by its title bar onto another window to place it there; a blue preview shows where it will land. Drag an edge to resize. Hold $mod and drag with the left button to move a window, with the right button to resize it.",
            "Przeciągnij okno za pasek tytułu na inne okno, aby je tam umieścić — niebieski podgląd pokazuje, gdzie wyląduje. Przeciągnij krawędź, aby zmienić rozmiar. Przytrzymaj $mod i przeciągnij lewym przyciskiem, aby przesunąć okno, prawym — aby zmienić rozmiar.");
        A("{launcher} starts any application, {launcher windows} jumps to any window, {launcher commands} lists every shortcut. {exec $term} opens a terminal and {kill} closes the focused window.",
            "{launcher} uruchamia dowolny program, {launcher windows} przeskakuje do dowolnego okna, {launcher commands} wyświetla wszystkie skróty. {exec $term} otwiera terminal, a {kill} zamyka aktywne okno.");
        A("Show this guide when Mozaic starts", "Pokazuj ten przewodnik przy starcie Mozaic");
        A("Takes effect after saving. You can always open it from the tray icon.", "Działa po zapisaniu. Zawsze możesz go otworzyć z ikony w zasobniku.");
        A("Change shortcuts", "Zmień skróty");
        A("Documentation on GitHub", "Dokumentacja na GitHubie");
        A("i3 User Guide", "Podręcznik i3");
        A("Resize mode", "Tryb zmiany rozmiaru");
        A("Cheat sheet", "Ściągawka");
        A("Hold {cheatsheet} anywhere to see this keyboard on top of your windows; press Shift as well for the $mod + Shift keys. It disappears as soon as you let go.",
            "Przytrzymaj {cheatsheet} w dowolnym miejscu, a ta klawiatura pojawi się nad oknami; wciśnij też Shift, aby zobaczyć skróty $mod + Shift. Znika, gdy tylko puścisz klawisze.");
        A("Groups and focus", "Grupy i fokus");
        A("Lines in the gaps join the windows of one tile (the part of the screen you split with {split v} or {split h}), and a current runs along them when the focus moves or while $mod is held. Windows you haven't used for a while fade a little, so the active one stands out.",
            "Linie w odstępach łączą okna jednego kafelka (części ekranu podzielonej przez {split v} lub {split h}), a gdy przenosisz fokus albo trzymasz $mod, płynie po nich prąd. Okna nieużywane od dłuższego czasu lekko przygasają, więc aktywne się wyróżnia.");

        // ---- General
        A("How Mozaic behaves. Changes are applied when you save.", "Jak zachowuje się Mozaic. Zmiany zostaną zastosowane po zapisaniu.");
        A("Keyboard", "Klawiatura");
        A("Modifier key ($mod)", "Klawisz modyfikatora ($mod)");
        A("All shortcuts start with this key. Alt avoids conflicts with Windows (Win+L cannot be changed).",
            "Wszystkie skróty zaczynają się od tego klawisza. Alt unika konfliktów z Windows (Win+L nie da się zmienić).");
        A("Terminal ($term)", "Terminal ($term)");
        A("Program started by $mod+Enter.", "Program uruchamiany przez $mod+Enter.");
        A("Autotiling", "Autokafelkowanie");
        A("New windows split the focused window along its longer side (spiral). Off: classic i3 behaviour.",
            "Nowe okna dzielą aktywne okno wzdłuż dłuższego boku (spirala). Wyłączone: klasyczne zachowanie i3.");
        A("Default split direction", "Domyślny kierunek podziału");
        A("Direction of windows on a new workspace.", "Kierunek układania okien na nowym obszarze roboczym.");
        A("Automatic (by monitor shape)", "Automatycznie (wg kształtu monitora)");
        A("Side by side", "Obok siebie");
        A("Stacked vertically", "Jedno pod drugim");
        A("Layout of new workspaces", "Układ nowych obszarów roboczych");
        A("Tabbed or stacked workspaces show one window at a time.", "W kartach lub w stosie widać jedno okno naraz.");
        A("Split", "Podział");
        A("Tabbed", "Karty");
        A("Stacked", "Stos");
        A("Remove unnecessary containers", "Usuwaj zbędne kontenery");
        A("Containers left with a single window are removed automatically.", "Kontenery z jednym oknem są usuwane automatycznie.");
        A("Focus follows mouse", "Fokus podąża za myszą");
        A("The window under the mouse pointer gets the focus.", "Fokus dostaje okno pod kursorem myszy.");
        A("Move the mouse to the focused monitor", "Przenoś kursor na aktywny monitor");
        A("When the keyboard moves the focus to another monitor, the mouse pointer follows.", "Gdy klawiatura przeniesie fokus na inny monitor, kursor myszy podąży za nim.");
        A("Wrap around at the edges", "Zawijanie na krawędziach");
        A("Moving the focus past the last window jumps to the first one.", "Przejście za ostatnie okno wraca do pierwszego.");
        A("Workspace back and forth", "Powrót do poprzedniego obszaru");
        A("Pressing the key of the current workspace returns to the previous one.", "Naciśnięcie klawisza bieżącego obszaru wraca do poprzedniego.");
        A("When an application activates itself", "Gdy aplikacja sama się aktywuje");
        A("For example a chat window that pops up on another workspace.", "Na przykład okno czatu, które wyskakuje na innym obszarze roboczym.");
        A("Focus it if visible, otherwise mark it urgent", "Aktywuj, jeśli widoczne, w przeciwnym razie oznacz jako pilne");
        A("Only mark it urgent", "Tylko oznacz jako pilne");
        A("Always focus it (switches workspace)", "Zawsze aktywuj (przełącza obszar)");
        A("Ignore it", "Ignoruj");
        A("Drag tiled windows", "Przeciąganie kafelków");
        A("Drop a window on another one to rearrange; drag an edge to resize the split.", "Upuść okno na inne, aby zmienić układ; przeciągnij krawędź, aby zmienić podział.");
        A("$mod + drag", "$mod + przeciąganie");
        A("Hold $mod and drag with the left button to move, with the right button to resize.", "Przytrzymaj $mod i przeciągnij lewym przyciskiem, aby przesunąć, prawym — aby zmienić rozmiar.");
        A("Windows", "Okna");
        A("Remember the layout", "Zapamiętuj układ");
        A("After restarting Mozaic, windows that still exist return to their places.", "Po ponownym uruchomieniu Mozaic istniejące okna wracają na swoje miejsca.");
        A("Keep floating windows on top", "Okna pływające zawsze na wierzchu");
        A("Floating windows stay above tiled windows (like i3).", "Okna pływające pozostają nad kafelkami (jak w i3).");
        A("On-screen display", "Komunikat na ekranie");
        A("Briefly show the workspace name or mode in the middle of the screen.", "Na chwilę pokaż nazwę obszaru lub trybu na środku ekranu.");
        A("Show the guide at startup", "Pokazuj przewodnik przy starcie");
        A("Open the shortcut guide every time Mozaic starts.", "Otwieraj przewodnik po skrótach przy każdym starcie Mozaic.");

        // ---- Appearance
        A("Gaps, borders, colors and font. The preview updates as you change things.", "Odstępy, ramki, kolory i czcionka. Podgląd zmienia się na bieżąco.");
        A("Skin", "Skórka");
        A("Classic", "Klasyczna");
        A("Neumorphism", "Neumorfizm");
        A("Neumorphism: everything is pressed out of one soft material. The active window is raised, the others are recessed.",
            "Neumorfizm: wszystko jest wytłoczone w jednym miękkim materiale. Aktywne okno jest wyniesione, pozostałe wklęsłe.");
        A("Material", "Materiał");
        A("The shadows and the color of the texts follow the color of the material.", "Cienie i kolor tekstów dopasowują się do koloru materiału.");
        A("Like Windows", "Jak w Windows");
        A("Light", "Jasny");
        A("Dark", "Ciemny");
        A("Own color", "Własny kolor");
        A("Accent color", "Kolor akcentu");
        A("Color of what is active. Off = the indicator color of client.focused.", "Kolor tego, co aktywne. Wył. = kolor wskaźnika z client.focused.");
        A("Depth", "Głębokość");
        A("How far things rise and sink, in pixels.", "Jak mocno elementy wystają i zapadają się, w pikselach.");
        A("Light and shadow", "Światło i cień");
        A("How strong they are.", "Ich siła.");
        A("Rounding", "Zaokrąglenie");
        A("Corner radius of the frames around windows, in pixels.", "Promień narożników obramowań okien, w pikselach.");
        A("Frame around windows", "Obramowanie okien");
        A("How much of the material is visible around every window, in pixels.", "Ile materiału widać wokół każdego okna, w pikselach.");
        A("Windows without the focus", "Nieaktywne okna");
        A("Recessed", "Wklęsłe");
        A("Flat", "Płaskie");
        A("Line around the active window", "Linia wokół aktywnego okna");
        A("A thin line in the accent color.", "Cienka linia w kolorze akcentu.");
        A("Cover the desktop", "Zakryj pulpit");
        A("The material also lies behind the windows. Off = the wallpaper is visible between them.", "Materiał jest też pod oknami. Wył. = między oknami widać tapetę.");
        A("Animation", "Animacja");
        A("Windows rise and sink smoothly when the focus moves.", "Okna płynnie wynoszą się i zapadają przy zmianie aktywnego okna.");
        A("The skin draws its own frames around windows, so the options below it does not use are off.", "Skórka rysuje własne obramowania okien, więc opcje, których nie używa, są wyłączone.");
        A("Gaps", "Odstępy");
        A("Between windows", "Między oknami");
        A("Space between neighbouring windows, in pixels at 100% scaling.", "Odstęp między sąsiednimi oknami, w pikselach przy skali 100%.");
        A("At the screen edges", "Przy krawędziach ekranu");
        A("Added to the gap between windows.", "Dodawany do odstępu między oknami.");
        A("Smart gaps", "Inteligentne odstępy");
        A("No gaps when a workspace has only one window.", "Bez odstępów, gdy na obszarze jest tylko jedno okno.");
        A("Borders", "Ramki");
        A("Colored window borders", "Kolorowe ramki okien");
        A("Windows 11 draws the border of each window in the colors below (focused / unfocused).", "Windows 11 rysuje ramkę każdego okna w kolorach poniżej (aktywne / nieaktywne).");
        A("Thick focus frame", "Gruba ramka aktywnego okna");
        A("Extra frame around the focused window, like i3 (0 = off).", "Dodatkowa ramka wokół aktywnego okna, jak w i3 (0 = wyłączona).");
        A("Window corners", "Narożniki okien");
        A("Effects", "Efekty");
        A("Group lines", "Linie grup");
        A("Lines in the gaps between windows of the same tile show which windows belong together. A current flows along them when the focus or layout changes.",
            "Linie w odstępach między oknami tego samego kafelka pokazują, które okna są razem. Gdy zmienia się fokus lub układ, płynie po nich prąd.");
        A("Color of the current", "Kolor prądu");
        A("Color of the group lines and the current flowing along them.", "Kolor linii grup i płynącego po nich prądu.");
        A("Rounding of the focus frame", "Zaokrąglenie ramki");
        A("Corner radius of the frame above, in pixels (0 = square).", "Promień narożników ramki powyżej, w pikselach (0 = kwadratowe).");
        A("Title bars", "Nagłówki okien");
        A("Title bars above windows", "Nagłówki nad oknami");
        A("Mozaic draws a title bar above every tiled window. Tabbed and stacked containers always have tabs, which look the same.",
            "Mozaic rysuje nagłówek nad każdym oknem w kafelkach. Kontenery z kartami i stosem zawsze mają karty, które wyglądają tak samo.");
        A("Application icon", "Ikona aplikacji");
        A("Show the icon of the application at the start of title bars and tabs.", "Pokazuj ikonę aplikacji na początku nagłówków i kart.");
        A("Rounding of title bars", "Zaokrąglenie nagłówków");
        A("Corner radius of title bars and tabs, in pixels (0 = square).", "Promień narożników nagłówków i kart, w pikselach (0 = kwadratowe).");
        A("Buttons", "Przyciski");
        A("Buttons on title bars and on the active tab. Each acts on its own tile.", "Przyciski na nagłówkach i na aktywnej karcie. Każdy działa na swój kafelek.");
        A("Split (where the next window opens)", "Podział (gdzie otworzy się następne okno)");
        A("Layout (split, stacked, tabbed)", "Układ (podział, stos, karty)");
        A("Floating", "Pływające");
        A("Full screen", "Pełny ekran");
        A("Close", "Zamknij");
        A("Outline the windows of one tile", "Obrysuj okna jednego kafelka");
        A("Icons of windows that share a tile get a common frame in the color of the current.", "Ikony okien z tego samego kafelka dostają wspólną ramkę w kolorze prądu.");
        A("Performance graphs", "Wykresy wydajności");
        A("Graphs on the bar, between the window title and the status. Click one to open Task Manager.",
            "Wykresy na pasku, między tytułem okna a statusem. Kliknięcie wykresu otwiera Menedżera zadań.");
        A("CPU usage", "Użycie CPU");
        A("CPU frequency", "Taktowanie CPU");
        A("CPU temperature", "Temperatura CPU");
        A("GPU (usage and temperature)", "GPU (użycie i temperatura)");
        A("Network (download / upload)", "Sieć (pobieranie / wysyłanie)");
        A("Sound", "Dźwięk");
        A("The CPU temperature needs HWiNFO (Shared Memory Support on) or LibreHardwareMonitor (Remote Web Server on) running: Windows has no API for it. On many laptops it works without them.",
            "Temperatura CPU wymaga działającego HWiNFO (z włączonym Shared Memory Support) albo LibreHardwareMonitor (z włączonym Remote Web Server): Windows nie ma do tego API. Na wielu laptopach działa bez nich.");
        A("Width of each graph", "Szerokość wykresu");
        A("Update", "Odświeżanie");
        A("Every 0.5 s", "Co 0,5 s");
        A("Every second", "Co sekundę");
        A("Every 2 s", "Co 2 s");
        A("Every 5 s", "Co 5 s");
        A("Graph colors", "Kolory wykresów");
        A("Background", "Tło");
        A("Text", "Tekst");
        A("Download", "Pobieranie");
        A("Upload", "Wysyłanie");
        A("Flowing after changes and while $mod is held", "Prąd po zmianach i gdy trzymasz $mod");
        A("Always flowing", "Prąd przez cały czas");
        A("Fade windows you are not using", "Przygaszaj nieużywane okna");
        A("The active window is opaque; the longer ago a window was used, the more transparent it gets.",
            "Aktywne okno jest w pełni widoczne; im dawniej używane okno, tym bardziej przezroczyste.");
        A("Previously used window", "Poprzednio używane okno");
        A("Opacity of the window you used before the active one.", "Krycie okna używanego tuż przed aktywnym.");
        A("Windows used long ago", "Okna używane dawno");
        A("Older windows fade down to this opacity.", "Starsze okna stopniowo przygasają do tego krycia.");
        A("Windows default", "Domyślne Windows");
        A("Rounded", "Zaokrąglone");
        A("Slightly rounded", "Lekko zaokrąglone");
        A("Square (like i3)", "Kwadratowe (jak w i3)");
        A("Font", "Czcionka");
        A("Font of the bar, tabs and launcher", "Czcionka paska, kart i launchera");
        A("Window colors", "Kolory okien");
        A("Window border", "Ramka okna");
        A("Tab background", "Tło karty");
        A("Tab border", "Obramowanie karty");
        A("Tab text", "Tekst karty");
        A("Focused", "Aktywne");
        A("Focused on another monitor", "Aktywne na innym monitorze");
        A("Unfocused", "Nieaktywne");
        A("Urgent", "Pilne");
        A("Click to choose a color", "Kliknij, aby wybrać kolor");

        // ---- Bar
        A("The i3bar-style bar with workspaces, the focused window and status information.", "Pasek w stylu i3bar z obszarami roboczymi, aktywnym oknem i informacjami o stanie.");
        A("Show the bar", "Pokazuj pasek");
        A("Position", "Położenie");
        A("Top", "Na górze");
        A("Bottom", "Na dole");
        A("Height", "Wysokość");
        A("0 = automatic, from the font size.", "0 = automatycznie, wg rozmiaru czcionki.");
        A("Contents", "Zawartość");
        A("Workspace buttons", "Przyciski obszarów roboczych");
        A("Application icons on workspace buttons", "Ikony aplikacji na przyciskach obszarów");
        A("Hide workspace numbers", "Ukryj numery obszarów");
        A("Show only the name of workspaces such as 2:web.", "Pokazuj tylko nazwę obszarów typu 2:web.");
        A("Title of the focused window", "Tytuł aktywnego okna");
        A("Binding mode indicator", "Wskaźnik trybu");
        A("Shows resize when the resize mode is active.", "Pokazuje resize, gdy aktywny jest tryb zmiany rozmiaru.");
        A("Status", "Stan");
        A("Processor", "Procesor");
        A("Memory", "Pamięć");
        A("Battery", "Bateria");
        A("Disk space", "Miejsce na dysku");
        A("Date and time", "Data i godzina");
        A("Date and time format (.NET format, e.g. ddd d MMM HH:mm)", "Format daty i godziny (format .NET, np. ddd d MMM HH:mm)");
        A("invalid format", "nieprawidłowy format");
        A("Status program (optional, i3bar protocol or plain text lines; replaces the blocks above)",
            "Program stanu (opcjonalnie, protokół i3bar lub zwykłe linie tekstu; zastępuje bloki powyżej)");
        A("Colors", "Kolory");
        A("Background", "Tło");
        A("Text", "Tekst");
        A("Separator", "Separator");
        A("Border", "Obramowanie");
        A("Focused workspace", "Aktywny obszar");
        A("Visible on another monitor", "Widoczny na innym monitorze");
        A("Hidden workspace", "Ukryty obszar");
        A("Urgent workspace", "Pilny obszar");
        A("Binding mode", "Tryb");
        A("Windows taskbar", "Pasek zadań Windows");
        A("Automatically hide the Windows taskbar", "Automatycznie ukrywaj pasek zadań Windows");
        A("A Windows setting, applied immediately. Gives the tiled windows the whole screen.", "Ustawienie Windows, stosowane od razu. Daje kafelkom cały ekran.");

        // ---- Keys
        A("Each shortcut runs an i3 command. Double-click a shortcut to change it. A red mark means the same keys are used twice.",
            "Każdy skrót uruchamia polecenie i3. Kliknij dwukrotnie, aby go zmienić. Czerwony znak oznacza, że te same klawisze są użyte dwa razy.");
        A("Add shortcut", "Dodaj skrót");
        A("Mode", "Tryb");
        A("Search by key or command", "Szukaj po klawiszu lub poleceniu");
        A("These keys are used by another shortcut too", "Te klawisze są używane także przez inny skrót");
        A("Shortcut", "Skrót");
        A("Keys", "Klawisze");
        A("Command", "Polecenie");
        A("Click here and press the shortcut…", "Kliknij tutaj i naciśnij skrót…");
        A("Press the keys…", "Naciśnij klawisze…");
        A("Click the box and press the keys. Mozaic shortcuts are paused meanwhile. Win+L is reserved by Windows.",
            "Kliknij pole i naciśnij klawisze. Skróty Mozaic są w tym czasie wstrzymane. Win+L jest zarezerwowany przez Windows.");
        A("Run when the keys are released", "Uruchamiaj po puszczeniu klawiszy");
        A("Press the keys first.", "Najpierw naciśnij klawisze.");
        A("These keys are not valid.", "Te klawisze są nieprawidłowe.");
        A("Win+L is reserved by Windows and cannot be used.", "Win+L jest zarezerwowany przez Windows i nie można go użyć.");
        A("Enter a command.", "Wpisz polecenie.");
        A("The command is not valid: ", "Polecenie jest nieprawidłowe: ");
        A("{0} is already used by: {1}\n\nUse it anyway?", "{0} jest już używane przez: {1}\n\nUżyć mimo to?");

        // ---- Rules
        A("Decide what happens to particular applications: float them, open them on a workspace or leave them alone. Pick a running window to fill in the details.",
            "Zdecyduj, co się dzieje z konkretnymi aplikacjami: niech pływają, otwierają się na danym obszarze albo zostaną pominięte. Wybierz działające okno, aby wypełnić dane.");
        A("Add rule", "Dodaj regułę");
        A("When it opens", "Po otwarciu");
        A("Open on", "Otwieraj na");
        A("Do not manage", "Nie zarządzaj");
        A("Do not focus", "Nie aktywuj");
        A("workspace", "obszar");
        A("Window rule", "Reguła okna");
        A("Pick a window (optional)", "Wybierz okno (opcjonalnie)");
        A("(Mozaic is not running — type the details below)", "(Mozaic nie działa — wpisz dane poniżej)");
        A("Which windows", "Których okien dotyczy");
        A("Program", "Program");
        A("Window class", "Klasa okna");
        A("Title contains", "Tytuł zawiera");
        A("What to do", "Co zrobić");
        A("Float (do not tile)", "Pływające (nie kafelkuj)");
        A("Float and show on every workspace", "Pływające i widoczne na każdym obszarze");
        A("Always open on workspace", "Zawsze otwieraj na obszarze");
        A("Do not focus it when it opens", "Nie aktywuj po otwarciu");
        A("Do not manage it at all", "Nie zarządzaj nim wcale");
        A("Run commands", "Wykonaj polecenia");
        A("Choose at least one way to recognise the window.", "Wybierz co najmniej jeden sposób rozpoznania okna.");

        // ---- Workspaces
        A("Give workspaces names (for example 2:web; the number keeps the shortcut working) and pin them to a monitor.",
            "Nadaj obszarom nazwy (np. 2:web — numer zachowuje działanie skrótu) i przypnij je do monitora.");
        A("Name", "Nazwa");
        A("Monitor", "Monitor");
        A("Any monitor", "Dowolny monitor");
        A("Monitor names (DISPLAY1, DISPLAY2…) come from the running Mozaic. primary is the main monitor.",
            "Nazwy monitorów (DISPLAY1, DISPLAY2…) pochodzą z działającego Mozaic. primary to monitor główny.");

        // ---- Startup
        A("Start Mozaic with Windows and run programs when it starts.", "Uruchamiaj Mozaic z Windows i startuj programy razem z nim.");
        A("Start Mozaic with Windows", "Uruchamiaj Mozaic z Windows");
        A("Applied immediately (current user only).", "Stosowane od razu (tylko bieżący użytkownik).");
        A("Programs started with Mozaic", "Programy uruchamiane z Mozaic");
        A("Add program", "Dodaj program");
        A("A command line such as notepad.exe or wt.exe. Also on reload: run again every time the configuration is reloaded.",
            "Wiersz polecenia, np. notepad.exe albo wt.exe. „Także przy przeładowaniu”: uruchamiaj ponownie przy każdym przeładowaniu konfiguracji.");
        A("Also on reload", "Także przy przeładowaniu");

        // ---- Editor
        A("Open folder", "Otwórz folder");
        A("Restore defaults", "Przywróć domyślne");
        A("Double-click to go to the line", "Kliknij dwukrotnie, aby przejść do linii");
        A("Replace the whole configuration with the defaults? You can still discard the change before saving.",
            "Zastąpić całą konfigurację domyślną? Przed zapisaniem nadal możesz odrzucić tę zmianę.");

        // ---- Diagnostics
        A("See which windows Mozaic manages and why others are left alone. Run any i3 command.",
            "Zobacz, którymi oknami zarządza Mozaic i dlaczego inne są pomijane. Wykonaj dowolne polecenie i3.");
        A("Reload", "Przeładuj");
        A("Restart", "Uruchom ponownie");
        A("Open log", "Otwórz log");
        A("Run", "Wykonaj");
        A("Create a rule for this window", "Utwórz regułę dla tego okna");
        A("Open windows", "Otwarte okna");
        A("Title", "Tytuł");
        A("Reason", "Powód");
        A("Class", "Klasa");
        A("{0} managed windows", "zarządzane okna: {0}");
        A("tiled", "kafelek");
        A("waiting", "oczekuje");
        A("not managed", "pominięte");
        A("not a window", "to nie jest okno");
        A("Mozaic's own window", "okno Mozaic");
        A("child window", "okno podrzędne");
        A("system window", "okno systemowe");
        A("tool window", "okno narzędziowe");
        A("window that cannot be focused", "okno, którego nie można aktywować");
        A("popup without a frame", "wyskakujące okno bez ramki");
        A("invisible", "niewidoczne");
        A("cloaked (another virtual desktop or suspended)", "ukryte przez system (inny pulpit wirtualny lub uśpione)");
        A("no title yet", "jeszcze bez tytułu");
        A("too small", "za małe");
        A("excluded by --manage-only", "wykluczone przez --manage-only");
        A("matches an ignore rule", "pasuje do reguły ignore");
        A("runs as administrator (start Mozaic elevated to manage it)", "działa jako administrator (uruchom Mozaic jako administrator, aby nim zarządzać)");
        A("dialog", "okno dialogowe");
        A("not resizable", "bez zmiany rozmiaru");
        A("always on top", "zawsze na wierzchu");

        // ---- Dock
        A("Dock", "Dock");
        A("A glass dock at the bottom of the screen instead of the Windows taskbar: your programs, performance graphs and the notification area.",
            "Szklany dock na dole ekranu zamiast paska zadań Windows: Twoje programy, wykresy wydajności i zasobnik systemowy.");
        A("Hide the Windows taskbar", "Ukryj pasek zadań Windows");
        A("Completely, while Mozaic runs. It comes back when Mozaic exits.", "Całkowicie, gdy Mozaic działa. Wraca po zamknięciu Mozaica.");
        A("Start button", "Przycisk Start");
        A("Programs", "Programy");
        A("Notification area (icons of running programs, network, sound)", "Zasobnik (ikony działających programów, sieć, dźwięk)");
        A("Clock", "Zegar");
        A("Arrangement", "Ułożenie");
        A("Programs in the middle, the rest at the edges", "Programy na środku, reszta przy krawędziach");
        A("Everything together in the middle", "Wszystko razem na środku");
        A("Primary monitor", "Monitor główny");
        A("All monitors", "Wszystkie monitory");
        A("Running programs", "Działające programy");
        A("Also show running programs that are not pinned.", "Pokazuj też działające programy, które nie są przypięte.");
        A("Pinned programs", "Przypięte programy");
        A("Same as the Windows taskbar", "Takie jak na pasku Windows");
        A("The dock shows the programs pinned to the Windows taskbar. Changing anything here gives it a list of its own.",
            "Dock pokazuje programy przypięte do paska zadań Windows. Po dowolnej zmianie tutaj dostanie własną listę.");
        A("The dock has its own list, independent of the Windows taskbar.", "Dock ma własną listę, niezależną od paska zadań Windows.");
        A("Programs and shortcuts", "Programy i skróty");
        A("Look", "Wygląd");
        A("Icon size", "Rozmiar ikon");
        A("Magnification", "Powiększanie");
        A("Size of the icon under the mouse. 100% = icons do not grow.", "Rozmiar ikony pod myszą. 100% = ikony się nie powiększają.");
        A("Tint of the glass", "Przyciemnienie szkła");
        A("0% = clear glass, 100% = solid color.", "0% = przezroczyste szkło, 100% = jednolity kolor.");
        A("Distance from the edge of the screen", "Odległość od krawędzi ekranu");
        A("Glass", "Szkło");
        A("Light under running programs", "Światełko pod działającymi programami");
        A("Wants attention", "Wymaga uwagi");
        A("The colors and the update interval are shared with the graphs of the bar (page Bar).",
            "Kolory i częstość odświeżania są wspólne z wykresami na pasku (strona Pasek).");
        A("Restore window positions on exit", "Przywracaj pozycje okien przy wyjściu");
        A("When Mozaic exits, every window returns to the size and position it had before.",
            "Po zamknięciu Mozaica każde okno wraca do rozmiaru i położenia, które miało wcześniej.");

        // Keyboard lights
        A("Lights of a Corsair keyboard", "Podświetlenie klawiatury Corsair");
        A("Show the shortcuts on the keys", "Pokazuj skróty na klawiszach");
        A("The keys light up in the colors of the shortcut keyboard, the others go dark. Afterwards your lighting from iCUE returns.",
            "Klawisze skrótów świecą w kolorach panelu pomocy, pozostałe gasną. Potem wraca Twoje podświetlenie z iCUE.");
        A("While $mod is held and with the shortcut keyboard", "Przy wciśniętym $mod i przy panelu pomocy");
        A("While $mod is held", "Przy wciśniętym $mod");
        A("While the shortcut keyboard is on the screen", "Gdy panel pomocy jest na ekranie");
        A("Download page", "Strona pobierania");
        A("Add library…", "Dodaj bibliotekę…");
        A("Connected through iCUE {0}: {1}", "Połączono przez iCUE {0}: {1}");
        A("Connected to iCUE, but it finds no Corsair keyboard.", "Połączono z iCUE, ale nie widzi ono klawiatury Corsair.");
        A("iCUE does not let other programs control the lights. Allow it in the settings of iCUE (SDK).",
            "iCUE nie pozwala innym programom sterować podświetleniem. Włącz to w ustawieniach iCUE (SDK).");
        A("iCUE does not answer. When it runs, Mozaic connects by itself.", "iCUE nie odpowiada. Gdy zostanie uruchomione, Mozaic połączy się sam.");
        A("The iCUE SDK library cannot be used:", "Nie można użyć biblioteki iCUE SDK:");
        A("Switched off.", "Wyłączone.");
        A("The iCUE SDK library is needed. Its license does not allow Mozaic to include it: download iCUESDK_….zip from Corsair and add it here.",
            "Potrzebna jest biblioteka iCUE SDK. Jej licencja nie pozwala dołączyć jej do Mozaica: pobierz iCUESDK_….zip ze strony Corsaira i dodaj tutaj.");
        A("This file does not contain the 64-bit iCUE SDK library (iCUESDK.x64….dll).",
            "Ten plik nie zawiera 64-bitowej biblioteki iCUE SDK (iCUESDK.x64….dll).");
        A("Mozaic is not running.", "Mozaic nie jest uruchomiony.");

        // ---- Layout with a main window, undo
        A("With a main window", "Z oknem głównym");
        A("Layout with a main window", "Układ z oknem głównym");
        A("One large window, the others in columns beside it. $mod+m switches it on for a workspace, $mod+Shift+m makes the active window the main one.",
            "Jedno duże okno, a pozostałe w kolumnach obok. $mod+m włącza ten układ na obszarze roboczym, $mod+Shift+m robi z aktywnego okna główne.");
        A("Place of the main window", "Miejsce okna głównego");
        A("In the middle, columns on both sides", "Na środku, kolumny po obu stronach");
        A("On the left, a column on the right", "Po lewej, kolumna po prawej");
        A("On the right, a column on the left", "Po prawej, kolumna po lewej");
        A("Width of the main window", "Szerokość okna głównego");
        A("New windows", "Nowe okna");
        A("Go to a column at the side", "Trafiają do kolumny z boku");
        A("Become the main window", "Stają się oknem głównym");
        A("Undo and large windows", "Cofanie i duże okno");
        A("{undo} takes back the last change of the layout (a move, a split, a new size), {redo} brings it back. {layout main toggle} puts one large window in the middle and the others beside it, {swap main} makes the active window the large one.",
            "{undo} cofa ostatnią zmianę układu (przesunięcie, podział, rozmiar), {redo} ją przywraca. {layout main toggle} ustawia jedno duże okno na środku, a pozostałe obok, {swap main} robi z aktywnego okna to duże.");
        A("Side column and games", "Kolumna boczna i gry");
        A("{sidebar toggle} shows a column with performance graphs, a calendar and the events of the selected day. While a game runs in fullscreen, Mozaic stays out of its way; {game_mode toggle} switches that by hand.",
            "{sidebar toggle} pokazuje kolumnę z wykresami wydajności, kalendarzem i wydarzeniami wybranego dnia. Gdy gra działa na pełnym ekranie, Mozaic schodzi jej z drogi; {game_mode toggle} przełącza to ręcznie.");
        A("The dock takes the place of the Windows taskbar: Start, your programs, performance graphs and the notification area. Right-click an icon to pin, unpin or move it. Mozaic's own icon among the notification icons opens these settings; right-click it for the menu.",
            "Dock zastępuje pasek zadań Windows: Start, Twoje programy, wykresy wydajności i obszar powiadomień. Kliknij ikonę prawym przyciskiem, aby ją przypiąć, odpiąć lub przesunąć. Ikona Mozaic w obszarze powiadomień otwiera te ustawienia, a prawy przycisk pokazuje jej menu.");
        A("Leaving Mozaic", "Wyjście z Mozaic");
        A("{exit} exits Mozaic. Every window returns to the size and place it had before, and the Windows taskbar comes back. {restart} restarts Mozaic and keeps the layout, {reload} applies changes made in the config file.",
            "{exit} kończy działanie Mozaic. Każde okno wraca do rozmiaru i miejsca sprzed uruchomienia, wraca też pasek zadań Windows. {restart} uruchamia Mozaic ponownie z zachowaniem układu, a {reload} wczytuje zmiany z pliku konfiguracji.");

        // ---- Game mode
        A("Notice games", "Wykrywaj gry");
        A("While a game runs in fullscreen, Mozaic stays out of its way. Afterwards everything returns by itself. $mod+g switches it on and off by hand.",
            "Gdy gra działa na pełnym ekranie, Mozaic schodzi jej z drogi. Potem wszystko samo wraca. $mod+g włącza i wyłącza ten tryb ręcznie.");
        A("Switched off while playing", "Wyłączane na czas gry");
        A("Shortcuts and mouse control", "Skróty i sterowanie myszą");
        A("Animations", "Animacje");
        A("Keyboard lights", "Podświetlenie klawiatury");
        A("Add…", "Dodaj…");
        A("Programs", "Programy");
        A("Always a game (one program per line)", "Zawsze gra (jeden program w wierszu)");
        A("Never a game (one program per line)", "Nigdy nie gra (jeden program w wierszu)");
        A("Games from Steam, Epic, GOG and others, and those Windows knows, are recognized without these lists.",
            "Gry ze Steama, Epica, GOG-a i innych oraz te, które zna Windows, są rozpoznawane bez tych list.");

        // ---- Side column
        A("At the side of the screen: performance graphs, below them a calendar and the events of the selected day from Google Calendar. Windows never cover it.",
            "Z boku ekranu: wykresy wydajności, pod nimi kalendarz i wydarzenia wybranego dnia z Kalendarza Google. Okna nigdy jej nie zasłaniają.");
        A("Show the side column", "Pokaż kolumnę boczną");
        A("The shortcut $mod+c shows and hides it at any time.", "Skrót $mod+c pokazuje ją i chowa w każdej chwili.");
        A("Side of the screen", "Strona ekranu");
        A("On the left", "Po lewej");
        A("On the right", "Po prawej");
        A("Width", "Szerokość");
        A("Calendar", "Kalendarz");
        A("Events of the selected day", "Wydarzenia wybranego dnia");
        A("Google Calendar", "Kalendarz Google");
        A("Add calendars", "Dodaj kalendarze");
        A("Everything you have in Google Calendar, by itself: your own calendars, those others share with you, the ones you subscribe to, holidays, birthdays and tasks. Calendars you add in Google later appear too.",
            "Wszystko, co masz w Kalendarzu Google, bez kopiowania adresów: kalendarze własne, udostępnione przez innych i subskrybowane, święta, urodziny i zadania. Kalendarze dodane w Google później też się pojawią.");
        A("Connect a Google account", "Połącz konto Google");
        A("Disconnect", "Odłącz");
        A("Try again", "Spróbuj ponownie");
        A("Sign in again", "Zaloguj się ponownie");
        A("Asking Google for the calendars…", "Pytam Google o kalendarze…");
        A("Connected. The side column shows the calendars that are ticked:", "Połączono. Kolumna boczna pokazuje zaznaczone kalendarze:");
        A("Disconnect the Google account from Mozaic? Nothing changes in Google Calendar. To connect it again you need the file from Google, or a new access.",
            "Odłączyć konto Google od Mozaica? W Kalendarzu Google nic się nie zmieni. Do ponownego połączenia będzie potrzebny plik pobrany z Google albo nowy dostęp.");
        A("Google only lets programs in that are registered with it. You do that once, for yourself: the access belongs to you and only works with your account. Use the same Google account in every step.",
            "Google wpuszcza tylko zarejestrowane programy. Robisz to raz, dla siebie: dostęp należy do Ciebie i działa tylko z Twoim kontem. W każdym kroku używaj tego samego konta Google.");
        A("1. Create the access", "1. Utwórz dostęp");
        A("As the application type choose “Desktop app”, accept the terms and click “Continue”. Then click “Download JSON”: this file is only offered once.",
            "Jako typ aplikacji (Application type) wybierz „Desktop app”, zaakceptuj warunki i kliknij „Continue”. Potem kliknij „Download JSON”: ten plik można pobrać tylko raz.");
        A("Open the Google page", "Otwórz stronę Google");
        A("2. Switch on the calendar and the tasks", "2. Włącz kalendarz i zadania");
        A("Select the project from step 1 (Google calls it “personal-mode-app” if you did not change the name) and confirm.",
            "Wybierz projekt z kroku 1 (Google nazywa go „personal-mode-app”, jeśli nie zmienisz nazwy) i potwierdź.");
        A("3. Choose the downloaded file and sign in", "3. Wskaż pobrany plik i zaloguj się");
        A("You sign in on Google’s own page in your browser. Mozaic can only read the calendars and tasks, and never sees your password.",
            "Logujesz się na stronie Google w swojej przeglądarce. Mozaic może tylko odczytywać kalendarze i zadania i nigdy nie widzi Twojego hasła.");
        A("Choose file…", "Wybierz plik…");
        A("Sign in with Google", "Zaloguj się w Google");
        A("The file from Google", "Plik pobrany z Google");
        A("File from Google", "Plik z Google");
        A("The access from last time is still here: just sign in. Only if that does not work, start with step 1.",
            "Dostęp z poprzedniego razu nadal tu jest: wystarczy się zalogować. Zacznij od kroku 1 tylko wtedy, gdy to nie zadziała.");
        A("This is not the file from step 1. Its name usually begins with client_secret.", "To nie jest plik z kroku 1. Jego nazwa zwykle zaczyna się od client_secret.");
        A("The file fits. Now sign in.", "Plik jest dobry. Teraz się zaloguj.");
        A("Waiting for you to sign in in the browser…", "Czekam, aż zalogujesz się w przeglądarce…");
        A("Google did not allow Mozaic to see the calendars. Sign in again and tick all the boxes on Google’s page.",
            "Google nie pozwolił Mozaicowi widzieć kalendarzy. Zaloguj się jeszcze raz i zaznacz wszystkie pola na stronie Google.");
        A("Google did not let Mozaic in. Use the account you created the access with, and allow both the calendars and the tasks.",
            "Google nie wpuścił Mozaica. Użyj konta, na którym powstał dostęp, i zezwól na kalendarze oraz zadania.");
        A("Google does not accept the sign-in any more. Sign in again.", "Google nie przyjmuje już tego logowania. Zaloguj się ponownie.");
        A("Google does not know the access from step 1 any more. Connect the account again.", "Google nie zna już dostępu z kroku 1. Połącz konto od nowa.");
        A("The calendar is not switched on in the Google project (step 2). After switching it on, it can take a few minutes.",
            "Kalendarz nie jest włączony w projekcie Google (krok 2). Po włączeniu może to potrwać kilka minut.");
        A("Google could not be reached. Is there an internet connection?", "Nie udało się połączyć z Google. Czy jest połączenie z internetem?");
        A("Google gave an answer Mozaic does not understand.", "Google odpowiedział w sposób, którego Mozaic nie rozumie.");
        A("Google Calendar was not connected. You can close this page.", "Kalendarz Google nie został połączony. Możesz zamknąć tę stronę.");
        A("Done. You can close this page and go back to Mozaic.", "Gotowe. Możesz zamknąć tę stronę i wrócić do Mozaica.");
        A("Calendars with an address", "Kalendarze z adresem");
        A("For calendars from other services, or Google Calendar without signing in: an address in the iCal format is enough. It is stored encrypted and never appears in the config file.",
            "Dla kalendarzy z innych usług albo dla Kalendarza Google bez logowania: wystarczy adres w formacie iCal. Mozaic zapisuje go zaszyfrowany, nigdy w pliku konfiguracji.");
        A("No calendar with an address.", "Brak kalendarzy z adresem.");
        A("Download the events every", "Pobieraj wydarzenia co");
        A("Google passes on changes at once with a connected account, but with a delay under an address.",
            "Z połączonego konta zmiany są widoczne od razu przy pobraniu, a pod adresem iCal Google pokazuje je z opóźnieniem.");
        A("First day of the week", "Pierwszy dzień tygodnia");
        A("As in Windows", "Jak w Windows");
        A("Monday", "Poniedziałek");
        A("Sunday", "Niedziela");
        A("Saturday", "Sobota");
        A("Week numbers", "Numery tygodni");
        A("Height of each graph", "Wysokość każdego wykresu");
        A("The bar and the dock can show the same graphs. You can switch them off there (pages Bar and Dock).",
            "Pasek i dock mogą pokazywać te same wykresy. Możesz je tam wyłączyć (strony Pasek i Dock).");
        A("Remove the calendar \"{0}\" from Mozaic? Nothing changes in Google Calendar.", "Usunąć kalendarz „{0}” z Mozaica? W Kalendarzu Google nic się nie zmieni.");
        A("How to get the address", "Skąd wziąć adres");
        A("1. Open the settings of Google Calendar and click a calendar on the left, under “Settings for my calendars”.",
            "1. Otwórz ustawienia Kalendarza Google i kliknij kalendarz po lewej, pod „Ustawienia moich kalendarzy”.");
        A("2. Click “Integrate calendar” and copy the “Secret address in iCal format”.",
            "2. Kliknij „Integrowanie kalendarza” i skopiuj „Tajny adres w formacie iCal”.");
        A("3. Paste it below.", "3. Wklej go poniżej.");
        A("Copy the addresses in Google Calendar", "Skopiuj adresy w Kalendarzu Google");
        A("2. Click “Integrate calendar” and copy the “Secret address in iCal format”. It appears below by itself.",
            "2. Kliknij „Integrowanie kalendarza” i skopiuj „Tajny adres w formacie iCal”. Kalendarz sam pojawi się poniżej.");
        A("3. Do the same with the next calendar. Come back here when you have all of them.",
            "3. Zrób to samo z następnym kalendarzem. Wróć tutaj, gdy będą już wszystkie.");
        A("Paste addresses", "Wklej adresy");
        A("Found calendars", "Znalezione kalendarze");
        A("Waiting for the first address…", "Czekam na pierwszy adres…");
        A("Remove", "Usuń");
        A("Add ({0})", "Dodaj ({0})");
        A("There is no address of a calendar in the clipboard.", "W schowku nie ma adresu kalendarza.");
        A("This calendar is already in Mozaic.", "Ten kalendarz jest już w Mozaicu.");
        A("Whoever knows these addresses can read the calendars, so they are not shown here and are stored encrypted. Other calendars in the iCal format and .ics files work too: copy the address and click “Paste addresses”.",
            "Kto zna te adresy, może czytać kalendarze, dlatego nie są tu pokazywane, a Mozaic zapisuje je zaszyfrowane. Inne kalendarze w formacie iCal i pliki .ics też działają: skopiuj adres i kliknij „Wklej adresy”.");
        A("This is the public address, but the calendar is not public. Copy the secret address instead.",
            "To jest adres publiczny, a ten kalendarz nie jest publiczny. Skopiuj zamiast niego tajny adres.");
        A("Open the settings of Google Calendar", "Otwórz ustawienia Kalendarza Google");
        A("Secret address", "Tajny adres");
        A("Check", "Sprawdź");
        A("Color", "Kolor");
        A("Whoever knows this address can read the calendar, so it is hidden here and stored encrypted. Other calendars in the iCal format work too.",
            "Kto zna ten adres, może czytać kalendarz, dlatego jest tu ukryty i zapisywany w postaci zaszyfrowanej. Inne kalendarze w formacie iCal też działają.");
        A("Downloading…", "Pobieranie…");
        A("It works. Events in the next 30 days: {0}", "Działa. Wydarzenia w ciągu najbliższych 30 dni: {0}");
        A("This is not an address of a calendar.", "To nie jest adres kalendarza.");
        A("The calendar could not be downloaded. Is there an internet connection?", "Nie udało się pobrać kalendarza. Czy jest połączenie z internetem?");
        A("There is no calendar at this address. Was it copied completely?", "Pod tym adresem nie ma kalendarza. Czy został skopiowany w całości?");
        A("This calendar is too large.", "Ten kalendarz jest za duży.");
        A("The address does not lead to a calendar. You need the secret address in iCal format (it ends with .ics).",
            "Adres nie prowadzi do kalendarza. Potrzebny jest tajny adres w formacie iCal (kończy się na .ics).");
        A("File {0}", "Plik {0}");
        A("Calendar from {0}", "Kalendarz z {0}");
    }
}
