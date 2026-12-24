# Changelog

What changed in each version of Swivurl. The newest is on top; the text of a version is also what its
[release page](https://github.com/mircato/Swivurl/releases) shows.

## 2.1.1 (2026-12-24)

### Fixed

- Swivurl's notifications carry its name and its current logo at the top. Windows wrote "Swivurl.App" there and kept
  the logo from the first notification it had ever shown.

## 2.1.0 (2026-12-22)

### New

- **Copied links**: copy a link in any app and a small bar in the corner of the screen opens it in the browser
  you click. It never takes the keyboard and leaves by itself after a few seconds. Links copied inside a browser
  do not bring it up unless you turn that on, and copies that password managers mark as private are ignored.
  *Link handling → Offer to open copied links* turns it off.
- **Redirect links are skipped**: Google, Facebook, Instagram, YouTube, LinkedIn, Slack, Steam, Reddit and VK
  redirects open the real site directly. The address is read from the link itself, without any request.
- **Microsoft Safe Links**: your rules see the real site inside, while the link still opens through Microsoft's check.
- **The picker says what changed** in a link: short link expanded, redirect skipped, tracking removed or rewritten.
  Point at the line to see the link as it arrived.
- **Seven more languages**: Deutsch, Español, Français, Português (Brasil), Русский, Türkçe and 简体中文, next to
  English and العربية. They were translated with AI and no native speaker has checked them yet;
  [corrections are welcome](https://github.com/mircato/Swivurl/issues).
- **New logo**, with no background, so it stays clear on light and dark taskbars.

### Improved

- Uninstalling and a failed update show their messages in a window that looks like the rest of Swivurl, in its
  language and theme. The remaining error messages use the modern Windows dialog.
- Error details are written in words instead of internal names.
- Browser icons appear at once in the first picker after Windows starts.
- The daily update check downloads nothing when there is no news.

### Fixed

- Arabic message boxes were laid out left to right, and file types, arguments and wildcards were scrambled inside
  Arabic text.
- The minimize and close buttons could not be seen with a light Swivurl on a dark Windows.
- The browser editor showed an empty profile when that profile is not on this PC.
- The last update check on the About page shows its time correctly.

## 2.0.3 (2026-12-17)

### Safer

- Pages on a network share (`\\server`, `file://server`) are no longer opened, because that can leak your Windows
  password hash. More dangerous link types are blocked.
- Importing a file that is not Swivurl settings is refused instead of wiping your rules.
- A setting Swivurl does not know no longer makes the whole settings file look damaged.
- The history is no longer emptied when its file cannot be read.

### Improved

- Opera GX and Firefox ESR are told apart from Opera and Firefox.
- *Always open* keeps your narrower rules for the same site working.
- *Open again* in the history hands Zoom and Teams links back to their apps.
- The setup window and the tray menu follow the theme chosen in Swivurl.
- A failed update check is tried again after an hour.

### Fixed

- Rewrite rules that change the inside of a link work, such as `localhost:3000` to `localhost:8080`.
- `www.com` no longer matches every .com site, and `example.com?tab=*` matches the query.
- Arabic site patterns with a wildcard match links written in `xn--` form.
- Arabic numbers use the right word forms.
- A long site name in the picker is shortened instead of pushing the badges out.
- Settings changed just before closing are no longer lost when the file is busy.

## 2.0.2 (2026-12-17)

### Links are never lost

- Links clicked back to back all arrive, and wait their turn in the picker with a "2 more links waiting" badge.
- If a browser fails to start, the others are tried. A Zoom or Teams link opens on the web when the app is not installed.
- A damaged settings file is set aside instead of being overwritten, and a failed update puts the previous version back.
- The log no longer contains links or meeting passwords.

### Rules match what they say

- `example.com/work` no longer matches `/workshop`, and `*.example.com/*` no longer matches other sites that mention it.
- Night hours such as 22:00–06:00 count for the day they started.
- The app a link came from is found for apps running as administrator, Store apps and Windows Terminal.
- Beta, Dev, Canary and Nightly browsers are separate entries. Guest and deleted profiles are left out.
- The editor warns when a rule would catch every link.

### Improved

- Updates are installed only when their SHA-256 and size match what GitHub published.
- The installer is smaller: 34.5 MB instead of 38.9 MB.
- The history search covers every kept link, and long histories open faster.
- Settings are saved in the background and retried while another program blocks the file.
- The link tester, import results and error messages are in Arabic too, and icon buttons have names for screen readers.

## 2.0.1 (2026-12-16)

- The setup has its own window, in English or Arabic, light or dark, with options for the desktop shortcut and
  starting with Windows.
- Installing over a copy that cannot be closed changes nothing, instead of leaving a broken one.
- In Arabic, the minimize, maximize and close buttons are on the left.
- The weekend days no longer run off their card in a narrow window.

## 2.0.0 (2026-12-16)

The first release of Swivurl.

- Rules by site, by the app a link came from, by weekday or weekend and by time of day, with a tester.
- A picker driven by the keyboard, with browser profiles and private windows.
- Tracking parameters removed, links rewritten, short links expanded if you turn it on.
- Files such as PDFs opened in the app you choose.
- A history of recent links, and settings you can export and import, also from BrowserPicker.
- English and Arabic, right to left. Installs for your user only, without admin rights.
