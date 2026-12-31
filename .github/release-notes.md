## Download

**Mozaic-{{VERSION}}-win-x64.zip** — unpack it to a folder of your choice (for example `%LOCALAPPDATA%\Programs\Mozaic`), keeping the three programs together, and run `Mozaic.exe`. The dock takes the place of the Windows taskbar, with Mozaic's icon in its notification area, and the shortcut guide opens. To start Mozaic with Windows, use *Start with Windows* in the menu of that icon or on the *Startup* page of the settings.

**Updating**: exit Mozaic (`Alt+Shift+x`), replace the three programs and start `Mozaic.exe`. Your config stays.

| File | What it is |
|---|---|
| `Mozaic.exe` | The window manager. Native exe, no .NET runtime needed. |
| `MozaicSettings.exe` | Settings app and keyboard shortcut guide. Needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) — Windows offers to install it on first start if it is missing. |
| `mozaic-msg.exe` | Command-line control (the `i3-msg` equivalent). |
| `THIRD-PARTY-NOTICES.txt` | Licenses of i3, AvalonEdit and the .NET runtime, which Mozaic is partly based on or contains. |

Requirements: Windows 11, x64. No administrator rights needed.

**"Windows protected your PC"**: the exes are not code-signed, so SmartScreen may warn on first start. Click *More info* → *Run anyway*.

**First steps**: `$mod` is **Alt**. Hold ``Alt+` `` to see every shortcut on a keyboard (add Shift for the second layer). `Alt+Enter` opens a terminal, `Alt+d` the launcher, `Alt+F1` lists every shortcut, `Alt+h/j/k/l` moves focus (add Shift to move the window), `Alt+1…0` switches workspace, `Alt+u` takes back the last change of the layout. `Alt+Shift+x` exits Mozaic: every window returns to where it was, and the Windows taskbar comes back.

Everything else is in the [documentation](https://github.com/kszostek/mozaic#readme).
