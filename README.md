# Swivurl

Opens every link in the right browser. Windows sends links to Swivurl; rules pick the browser,
or a picker asks you.

## Layout

| Project | What it is |
|---|---|
| `src/Swivurl.Core` | All logic, no UI: settings, rules, URL cleaner/rewriter, launching, browser detection, IPC. |
| `src/Swivurl.Launcher` | `Swivurl.exe`, Native AOT. The executable Windows starts for each link. |
| `src/Swivurl.App` | WinUI 3 app (Native AOT): tray icon, picker window; settings come in phase 3. Ships as `Swivurl.App.exe`. |
| `tests/Swivurl.Core.Tests` | Unit tests plus end-to-end tests that run the real launcher. |
| `tests/TestBrowserStub` | Fake browser for the end-to-end tests; records the arguments it receives. |

## How a link flows

```
link ─► Swivurl.exe (launcher)
          rewrite ► clean tracking ► file rules ► routing rules
          ├─ rule matched ──────────────► browser opens directly (no UI loaded)
          ├─ app running in tray ───────► named pipe ► picker
          ├─ app not running ───────────► start Swivurl.App.exe with the link
          └─ app missing / failed ──────► fallback browser (a link is never lost)
```

## Data

| What | Where |
|---|---|
| Settings | `%APPDATA%\Swivurl\settings.json` (atomic writes, schema-versioned) |
| History | `%LOCALAPPDATA%\Swivurl\history.jsonl` (append-only) |
| Logs | `%LOCALAPPDATA%\Swivurl\logs\swivurl.log` |

Set `SWIVURL_DATA_DIR` to redirect all of it (tests use this).

## Build and test

Requires the .NET 11 SDK.

```powershell
dotnet build
dotnet test --project tests/Swivurl.Core.Tests
./build/publish.ps1        # Swivurl.exe + Swivurl.App.exe in artifacts/dist
```

Development aid: `SWIVURL_CAPTURE=C:\path\picker.png` makes the picker save a picture of itself
(`SWIVURL_CAPTURE_EXIT=1` quits afterwards), so UI changes can be checked from a script.

`Swivurl.exe --register` adds Swivurl to Settings › Default apps (current user only);
`--unregister` removes it.
