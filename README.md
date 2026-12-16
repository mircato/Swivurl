# Swivurl

Opens every link in the right browser. Windows sends links to Swivurl; rules pick the browser,
or a picker asks you.

## Layout

| Project | What it is |
|---|---|
| `src/Swivurl.Core` | All logic, no UI: settings, rules, URL cleaner/rewriter, launching, browser detection, IPC. |
| `src/Swivurl.Launcher` | `Swivurl.exe`, Native AOT. The executable Windows starts for each link. |
| `src/Swivurl.App` | WinUI 3 app (Native AOT): tray icon, picker window, settings window. Ships as `Swivurl.App.exe`. |
| `src/Swivurl.Setup` | `SwivurlSetup.exe`, Native AOT: one-file per-user installer with the published app embedded. |
| `tests/Swivurl.Core.Tests` | Unit tests plus end-to-end tests that run the real launcher. |
| `tests/TestBrowserStub` | Fake browser for the end-to-end tests; records the arguments it receives. |

## How a link flows

```
link ─► Swivurl.exe (launcher)
          expand short link (opt-in) ► rewrite ► clean tracking ► file rules ► routing rules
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
./build/publish.ps1        # artifacts/dist + artifacts/SwivurlSetup-<version>-x64.exe
./build/publish.ps1 -Runtime win-arm64 -Version 2.1.0
```

## Install

`SwivurlSetup.exe` installs for the current user only, no administrator rights:
files in `%LOCALAPPDATA%\Programs\Swivurl`, a Start menu shortcut, an entry in Settings › Apps,
and Swivurl added to the list of browsers (Windows still asks the user to make it the default).
Running a newer setup updates in place. `--quiet` installs without dialogs.
Uninstalling (from Settings › Apps, or `Swivurl.exe --uninstall [--quiet]`) keeps settings and history.

## Updates and releases

Swivurl checks the latest [GitHub release](https://github.com/mircato/Swivurl/releases) shortly after
it starts and once a day (Settings › About can turn this off). A newer version is offered on the
About page, in the tray menu and as a notification; nothing is installed until the user clicks
**Update now**, which downloads the setup, checks its size and SHA-256 and runs it with `--update`.
`SWIVURL_UPDATE_FEED` points the check at another feed (a local test server).

To release: push a tag such as `v2.1.0`. The Release workflow tests and builds
`SwivurlSetup-<version>-x64.exe` and `-arm64.exe` (each on its own architecture) and publishes them.
CI builds and tests every push on x64 and ARM64.

Development aids: `SWIVURL_CAPTURE=C:\path\picker.png` makes the picker save a picture of itself,
`SWIVURL_CAPTURE_SETTINGS=C:\folder` saves every settings page (`Swivurl.App.exe --settings`);
`SWIVURL_CAPTURE_EXIT=1` quits afterwards. UI changes can be checked from a script this way.

`Swivurl.exe --register` adds Swivurl to Settings › Default apps (current user only);
`--unregister` removes it.

## License

MIT, see [LICENSE](LICENSE).
