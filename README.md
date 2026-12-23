<div align="center">

<img src="docs/images/banner.png" alt="Swivurl: every link, in the right browser" width="100%">

<br>

[![Latest release](https://img.shields.io/github/v/release/mircato/Swivurl?style=flat-square&color=00A6A6&label=release)](https://github.com/mircato/Swivurl/releases/latest)
[![CI](https://img.shields.io/github/actions/workflow/status/mircato/Swivurl/ci.yml?branch=main&style=flat-square&label=CI)](https://github.com/mircato/Swivurl/actions/workflows/ci.yml)
[![Downloads](https://img.shields.io/github/downloads/mircato/Swivurl/total?style=flat-square&color=1E1E1E)](https://github.com/mircato/Swivurl/releases)
![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-1E1E1E?style=flat-square)
![x64 and ARM64](https://img.shields.io/badge/arch-x64%20%7C%20ARM64-1E1E1E?style=flat-square)
[![MIT license](https://img.shields.io/github/license/mircato/Swivurl?style=flat-square&color=E8D9B5&labelColor=1E1E1E)](LICENSE)

**Work links in Edge, GitHub in Chrome, YouTube in a private Brave window, automatically.**<br>
Swivurl sits where your default browser was. Every link you click in any app comes to it first,
and it opens the link in the browser you chose for it: by rule, or with one key in a small picker.

<br>

<a href="https://github.com/mircato/Swivurl/releases/latest"><img src="https://img.shields.io/badge/Download_for_Windows-00A6A6?style=for-the-badge&logoColor=white" alt="Download for Windows" height="44"></a>

<sub>Free and open source · per-user install, no admin rights · x64 and ARM64</sub>

<br><br>

<img src="docs/images/loop.gif" alt="Links fall into Swivurl, and its arrow turns to send each one to Chrome, Edge or Brave" width="92%">

</div>

## How it works

<p align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/hero-dark.png">
  <img src="docs/images/hero-light.png" alt="Swivurl's rules page with the browser picker in front of it" width="92%">
</picture>
</p>

1. **Make Swivurl your default browser** (Windows asks you to confirm it once).
2. **Click a link anywhere**: Slack, Teams, Outlook, a PDF, the terminal.
3. **A rule matches?** The link opens straight in that rule's browser, without any window.
   **No rule?** The picker appears on the screen you are working on; press <kbd>1</kbd>–<kbd>9</kbd> to choose,
   hold <kbd>Shift</kbd> for a private window, or tick *Always open this site here* to make a rule on the spot.

A link is never lost: if anything goes wrong, it opens in your fallback browser.

## Features

<table>
<tr>
<td width="50%" valign="top">

### 🎯 Rules that read like sentences
<img src="docs/images/rules.gif" alt="A link from Slack is checked against two rules and opens in Edge; a GitHub link opens in Chrome" width="100%">

*github.com → Chrome. \*.atlassian.net from Slack or Teams, on workdays → Edge.*
Match by site (domain, wildcard or regular expression), **which app the link came from**,
weekdays or weekends, and time of day. Rules are checked top to bottom, and a built-in
**tester** shows which rule would win for any link.

</td>
<td width="50%" valign="top">

### 🧹 Cleaner links
<img src="docs/images/clean-links.gif" alt="The redirect and the tracking parameters are struck out of a long link, and the short real link is left" width="100%">

Removes tracking parameters (`utm_*`, `fbclid`, `gclid` and many more) before the browser
sees them, and **skips redirect links** from Google, Facebook, YouTube, LinkedIn, Reddit and more
(read from the link itself, no request). Inside Microsoft Safe Links your rules see the real site,
while the link still opens through the check. **Rewrite rules** turn one link into another (ready-made: Zoom and Teams meetings straight
into their desktop apps, `reddit.com` as `old.reddit.com`), and short links
(bit.ly, t.co…) can be expanded so rules match the real site.

</td>
</tr>
<tr>
<td colspan="2" valign="top">

### 📋 Copied a link? It is one click away
<img src="docs/images/copied.gif" alt="A link is copied in a chat, a small bar appears in the corner, and one click opens the link in Chrome" width="100%">

Copy a link in any app and a small bar appears in the corner of the screen, with the browser your rules would pick first.
It never takes the keyboard, and leaves by itself after a few seconds. Links copied inside a browser do not
bring it up unless you ask for that, and copies that password managers mark as private are ignored.

</td>
</tr>
<tr>
<td valign="top">

### ⚡ A picker you drive with the keyboard
Opens instantly on the screen you clicked on, lists your browsers **and their profiles**
(Chrome, Edge, Brave, Vivaldi, Firefox…), with <kbd>1</kbd>–<kbd>9</kbd>,
<kbd>Shift</kbd> for private and <kbd>Esc</kbd> to cancel. A line under the link says what Swivurl
changed in it. Copy the link without opening it.

</td>
<td valign="top">

### 🪶 Small, fast, private
Native AOT build: the part that handles each link starts in milliseconds, without loading any UI.
**No telemetry, no account.** Settings and history stay on your PC. The only network requests
are the daily update check and, if you turn it on, short-link expansion.

</td>
</tr>
<tr>
<td valign="top">

### 🕘 History you can undo
Closed a tab by mistake? The History page lists recent links, which browser opened them
and which rule decided, and reopens any of them in one click. Search it, or turn it off.

</td>
<td valign="top">

### 🔄 Updates in one click
Swivurl checks GitHub Releases once a day and tells you when a new version is out.
**Update now** downloads it, verifies its SHA-256 and installs it in a few seconds.
Nothing is installed without your click. The [changelog](CHANGELOG.md) says what each version brings.

</td>
</tr>
<tr>
<td valign="top">

### 🌍 Speaks nine languages
English, العربية, Deutsch, Español, Français, Português (Brasil), Русский, Türkçe and 简体中文.
It follows the Windows language, or the one you choose, in the setup and the messages too.
Arabic has a proper right-to-left layout.
Light and dark mode, with Mica or Acrylic backdrops.

</td>
<td valign="top">

### 📦 Moves with you
Export your browsers, rules and options to one file and import them on another PC.
Coming from BrowserPicker? Swivurl imports its settings.

</td>
</tr>
</table>

## Screenshots

<table>
<tr>
<td width="50%" align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/rules-dark.png">
  <img src="docs/images/rules-light.png" alt="Rules page">
</picture>
<br><b>Rules</b>, with the link tester
</td>
<td width="50%" align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/browsers-dark.png">
  <img src="docs/images/browsers-light.png" alt="Browsers page">
</picture>
<br><b>Browsers</b>: order, hide, add profiles
</td>
</tr>
<tr>
<td align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/links-dark.png">
  <img src="docs/images/links-light.png" alt="Link handling page">
</picture>
<br><b>Link handling</b>: tracking, rewrites, short links
</td>
<td align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/history-dark.png">
  <img src="docs/images/history-light.png" alt="History page">
</picture>
<br><b>History</b>: what opened where, and why
</td>
</tr>
<tr>
<td align="center">
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/picker-dark.png">
  <img src="docs/images/picker-light.png" alt="The picker" width="70%">
</picture>
<br><b>The picker</b>
</td>
<td align="center">
<img src="docs/images/picker-ar.png" alt="The picker in Arabic" width="70%">
<br><b>Arabic</b>, right to left
</td>
</tr>
</table>

## Install

1. Download **`SwivurlSetup-<version>-x64.exe`** (or `-arm64.exe` for Snapdragon PCs) from the
   [latest release](https://github.com/mircato/Swivurl/releases/latest).
2. Run it. It installs for your user only, into `%LOCALAPPDATA%\Programs\Swivurl`, with no admin prompt.
3. In Swivurl, click **Set as default browser** and pick Swivurl in the Windows page that opens.

> [!NOTE]
> The installer is not code-signed yet, so Windows SmartScreen may say *"Windows protected your PC"*.
> Click **More info → Run anyway**. Every release is built by
> [GitHub Actions](https://github.com/mircato/Swivurl/actions/workflows/release.yml) from this
> repository, and its SHA-256 is listed on the release page.

To uninstall, use *Settings → Apps → Installed apps → Swivurl*. Your settings are kept in case you come back.
`SwivurlSetup.exe --quiet` installs without any dialog, for scripts.

## FAQ

<details>
<summary><b>Do links still open if Swivurl is not running?</b></summary>
<br>
Yes. Windows starts the small launcher for every link. It applies your rules on its own and only
starts the picker when it needs to ask. With <i>Start with Windows</i> on, the picker is already waiting and appears instantly.
</details>

<details>
<summary><b>Which browsers does it find?</b></summary>
<br>
Every browser registered with Windows (Chrome, Edge, Firefox, Brave, Vivaldi, Opera, Opera GX, Arc,
their Beta/Dev/Nightly/ESR builds…), plus their profiles on request. You can add any program by hand, with
its own arguments and private-window switch.
</details>

<details>
<summary><b>How does it know which app a link came from?</b></summary>
<br>
It looks at the process that started the link (and past relays like Explorer), so a rule can say
<i>from Slack</i> or <i>from Outlook</i>. When you add a rule, apps that recently sent you links,
and apps that are open right now, are suggested.
</details>

<details>
<summary><b>Does it send my links anywhere?</b></summary>
<br>
No. Links are handled on your PC. The only requests Swivurl makes are the update check to
<code>api.github.com</code> (once a day, can be turned off in About) and, only if you turn it on,
a request to known URL shorteners to see where a short link leads.
</details>

<details>
<summary><b>Does it read what I copy?</b></summary>
<br>
Only to see whether it is a link. Text that is not exactly one web link is dropped at once, nothing you copy leaves your PC,
and copies that password managers mark as private are not read. Turn off <i>Offer to open copied links</i>
in Link handling and Swivurl does not look at the clipboard at all.
</details>

<details>
<summary><b>A translation in my language is wrong. What can I do?</b></summary>
<br>
The languages other than English and Arabic were translated with AI and have not been checked by native speakers yet.
<a href="https://github.com/mircato/Swivurl/issues">Open an issue</a> with the text and a better one, or edit
the file of your language in <a href="src/Swivurl.App/Languages">src/Swivurl.App/Languages</a>.
</details>

## Build from source

Requires Windows and the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/mircato/Swivurl
cd Swivurl
dotnet build
dotnet test --project tests/Swivurl.Core.Tests
./build/publish.ps1                                   # artifacts/SwivurlSetup-<version>-x64.exe
./build/publish.ps1 -Runtime win-arm64 -Version 2.1.0 # an ARM64 build with a given version
```

<details>
<summary><b>Project layout</b></summary>
<br>

| Project | What it is |
|---|---|
| `src/Swivurl.Core` | All logic, no UI: settings, rules, URL cleaner and rewriter, launching, browser detection, IPC, updates. |
| `src/Swivurl.Launcher` | `Swivurl.exe`, Native AOT. The executable Windows starts for each link. |
| `src/Swivurl.App` | WinUI 3 app (Native AOT): tray icon, picker window, settings window. |
| `src/Swivurl.Setup` | `SwivurlSetup.exe`, Native AOT: one-file per-user installer with the app embedded. |
| `tests/Swivurl.Core.Tests` | Unit tests plus end-to-end tests that run the real launcher. |
| `tests/TestBrowserStub` | Fake browser for the end-to-end tests; records the arguments it receives. |

```
link ─► Swivurl.exe (launcher)
          expand short link (opt-in) ► rewrite ► clean tracking ► file rules ► routing rules
          ├─ rule matched ──────────────► browser opens directly (no UI loaded)
          ├─ app running in tray ───────► named pipe ► picker
          ├─ app not running ───────────► start Swivurl.App.exe with the link
          └─ app missing / failed ──────► fallback browser (a link is never lost)
```

</details>

<details>
<summary><b>Where data lives</b></summary>
<br>

| What | Where |
|---|---|
| Settings | `%APPDATA%\Swivurl\settings.json` (atomic writes, schema-versioned) |
| History | `%LOCALAPPDATA%\Swivurl\history.jsonl` (append-only) |
| Logs | `%LOCALAPPDATA%\Swivurl\logs\swivurl.log` |

Set `SWIVURL_DATA_DIR` to redirect all of it; the tests and the setup's sandbox mode use this.

</details>

<details>
<summary><b>Development aids</b></summary>
<br>

- `SWIVURL_CAPTURE=C:\path\picker.png` makes the picker save a picture of itself;
  `SWIVURL_CAPTURE_SETTINGS=C:\folder` saves every settings page (`Swivurl.App.exe --settings`);
  `SWIVURL_CAPTURE_TOAST=C:\path\toast.png` saves the copied-link bar;
  `SWIVURL_CAPTURE_EXIT=1` quits afterwards. The pictures in this README are made this way
  from a sandbox with sample data, then framed by `build/readme_images.py`.
- `SWIVURL_UPDATE_FEED=http://127.0.0.1:8765/latest.json` points the update check at a local test feed.
- `Swivurl.exe --register` / `--unregister` adds or removes Swivurl in *Settings › Default apps*.

</details>

<details>
<summary><b>Releasing</b></summary>
<br>

Write what changed in [CHANGELOG.md](CHANGELOG.md), with the release date after the version: that section becomes
the text of the GitHub release. Bump `<Version>` in `Directory.Build.props` (and the version in the three
`*.manifest` files), commit, then push a tag such as `v2.1.0`. The [Release workflow](.github/workflows/release.yml) runs the tests and
builds `SwivurlSetup-<version>-x64.exe` and `-arm64.exe`, each on its own architecture, then
publishes them as a GitHub release. Installed copies offer the update within a day.
[CI](.github/workflows/ci.yml) builds and tests every push on x64 and ARM64.

</details>

## License

[MIT](LICENSE) © 2026 mircato
