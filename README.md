# Noxium

A quiet, light-first browser for Windows built on .NET 10 (WPF) and the Microsoft Edge WebView2
runtime. The interface keeps a restrained, professional look (white chrome, `#EDEDED` fills,
hairline `#E9E9E9` borders, one cobalt accent `#3551D2`) with Noxium's own identity and features.

Current version: **0.2.0** — adds a browser-extension library, per-space profiles and
one-download portable builds.

## Install (no build tools needed)

1. Download **`Noxium-0.2.0-win-x64.zip`** from
   [Releases](https://github.com/Fabianloax/Noxium/releases).
2. Extract the zip anywhere (for example `C:\Users\<you>\Noxium\`). Keep `Assets\` next to
   `Noxium.exe`.
3. Run `Noxium.exe`.

That's it. The download is self-contained: no .NET SDK, no compiler, no Node.js. It needs the
**Microsoft Edge WebView2 Runtime**, which is already installed on Windows 11 and up-to-date
Windows 10. If it is ever missing, install the free Evergreen Runtime from
<https://developer.microsoft.com/microsoft-edge/webview2/>.

> The executable is not code-signed (code signing costs money), so Windows SmartScreen may show
> "Windows protected your PC" on first run. Choose **More info → Run anyway**, or build from source
> below.

Noxium is Windows 10/11 x64 only. Your profile lives in `%LOCALAPPDATA%\Noxium` unless you pass
`--data <folder>`; nothing else on the machine is touched.

### First run

Noxium opens a Welcome tab where you can import bookmarks from Chromium-based browsers or Edge
(and close it if you'd rather start clean). DuckDuckGo is the default search engine, and the
clock-only New Tab is one click away.

## Extensions

Noxium can install and run Chromium/Chrome Web Store extensions through WebView2's extension
support. Because WebView2 is not full Chrome, think of this as a well-behaved subset: background
logic, content scripts, theming and local pages work, while a few Chrome-only surfaces don't.

Open **Extensions** from the menu, the command palette (`Ctrl+K` → "extensions"), or
`noxium://extensions`. There are three ways to install an extension:

| Option | What it does |
| --- | --- |
| **Chrome Web Store link or 32-character ID** | Paste something like `https://chromewebstore.google.com/detail/ublock-origin-lite/ddkjiahejlhfcafbddmgiahcphecmpfh` or just the ID, then press **Install**. Noxium downloads the official CRX package from Google's store update service and keeps the extension's real store ID. |
| **Load folder…** | Load an unpacked extension (a folder with `manifest.json` at its top level) — the same format Chrome's "Load unpacked" uses. |
| **Load .zip / .crx…** | Load a local `.zip` or CRX2/CRX3 package. If the CRX is signed, its ID is preserved. |

Each installed extension has an enable/disable switch, an **Options** button and a **Popup**
button when its manifest declares those pages, and a remove button. Options and popup pages open
as ordinary tabs (see limits below). Extensions are **per space**: each space has its own profile
and its own extension list, so work and personal spaces stay separate. Installed extensions are
stored under `<data dir>\extensions\` and listed in `<data dir>\extensions.json`.

Verified in the 0.2.0 test run: installing Dark Reader and uBlock Origin Lite from their store
IDs, loading unpacked folders and CRX/ZIP packages, toggling, removing, and restarting with
extensions still active. Dark Reader was confirmed to actually restyle pages dark and to keep
doing so after a restart.

### Honest extension limits (WebView2)

These come from Microsoft's WebView2 platform, not from Noxium:

- **No toolbar popup or side panel host.** WebView2 has no API for the host app to open an
  extension's action popup (the little panel that drops from the toolbar icon) or side panel. So
  extensions that depend on their popup for daily use can feel awkward: Noxium gives you
  **Options** / **Popup** buttons that open those pages as tabs instead.
- **No built-in Chrome Web Store browsing.** You paste a store link/ID, or load a folder/package
  you already have. There is no in-app store search, ratings or updates yet (remove + reinstall to
  update).
- **Extension behavior varies.** MV2/MV3 content scripts, theming, declarative rules and options
  pages generally work; native messaging, Chrome-only APIs, toolbar badges/actions, and
  permission prompts that expect Chrome's UI may not. Filtering/blocking extensions that rely on
  per-site permission toggles are best-effort — uBlock Origin Lite installs and persists, but its
  filtering was not verified working from Noxium's tab-hosted popup.
- **Each space needs its own install.** Extensions do not automatically carry over to other
  spaces; add them per space if you want them there.

## Build from source

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download) (Windows Desktop workload) and
the WebView2 Runtime.

```powershell
# quick debug build
dotnet build .\Noxium.csproj -v q -nologo
.\bin\Debug\net10.0-windows\Noxium.exe --data "$env:TEMP\noxium_verify"

# portable single-file release (what the Releases page ships)
dotnet publish .\Noxium.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o publish
```

Pushing a `v*` tag runs `.github/workflows/release.yml`, which publishes the portable zip on
GitHub Actions and attaches it to the release. You can also run the workflow manually from the
Actions tab to get a zip artifact.

Run with an isolated profile (recommended for testing):

```powershell
.\bin\Debug\net10.0-windows\Noxium.exe --data "$env:TEMP\noxium_verify"
```

## Layout

- `src\` — WPF chrome (`MainWindow.xaml` + partials for Chrome, Web, Panels, Keys, NotesGlance,
  Dialogs, Extensions), `ThemeManager.cs` (light/dark tokens), `Bangs.cs` (local `!bangs`),
  `ExtensionService.cs` (store/folder/package installs, CRX parsing, key injection, per-space
  sync), dialogs (`SettingsWindow`, `CommandPalette`, `ClearDataWindow`, `SpaceEditWindow`,
  `ConfirmWindow`), `Bridge.cs` (page↔host script), `PageLoader.cs` (loading veil injected at
  document start), `FaviconService.cs` (per-host real icons: declared links → root/direct → icon
  service, disk cache in `<data>\favicons\`), `Motion.cs` (quiet motion, honours Reduce Motion).
- `Assets\Web\` — local pages: `newtab.html` (clock-only new tab), `internal.html` (history,
  bookmarks, downloads, extensions), `setup.html` (first-run welcome / import tab), shared
  light-first CSS/JS.
- `Assets\` — app icon set generated by `tools\make_icon.py`.
- `docs\helium_reverse_engineering.md` — evidence log, measured geometry, token mapping, the
  deep dive on Helium's first-run intro + auto-installed extensions, the Noxium loading
  veil/favicon/setup-tab designs, the extension research/correction and the verification log.

## Features (short)

- Tabs in top-strip or left-rail layout, spaces, split view, pins, session restore with lazy
  restore; background tabs can be hibernated from the tab context menu.
- Omnibox with local-only suggestions, DuckDuckGo default search, and offline `!bangs`
  (`!g cats`, `!w quantum`, `!yt lofi`, … — `src\Bangs.cs` for the full trigger list).
- Clock-only New Tab, History / Bookmarks / Downloads / Extensions internal pages, notes panel,
  glance panel, reading mode, find in page, zoom, command palette, ad/tracker blocklist with
  per-site shield.
- Extension library: install from a Chrome Web Store link/ID, an unpacked folder, or a `.zip` /
  `.crx` package; enable/disable, open options/popup as tabs, remove; per space.
- Real per-site favicons in tabs, pins, the bookmarks bar and library pages — declared link
  icons first, then `/favicon.ico` / apple-touch-icon, then the DuckDuckGo icon service; an
  icon-less host gets its letter tile, never another site's icon or Chromium's placeholder glyph.
  `ShowFavicons=false` in settings turns icons off.
- Calm loading veil on top-level web navigations: original orb mark, thin indeterminate accent
  bar and the destination hostname; light/dark aware, CSP-safe, skipped on fast pages, iframes,
  PDFs and all local pages.
- First run opens as a normal tab ("Welcome" → `setup.html`, with `?mode=import` for
  "Import bookmarks") instead of a separate smaller window.
- Light and dark themes (light default), cobalt accent by default, Reduce Motion support.

## Other known limits

- Windows 10/11 x64 only (no ARM64 build yet).
- WebView2 cannot fake a full Chromium browser: no Chrome Web Store browsing UI, no extension
  toolbar popups/side panels, and no extension auto-updates — see the extension limits above.
- Automatic idle-tab hibernation timer is manual only; Fluent overlay scrollbars on web content
  are not enabled.
- The evidence log in `docs\` mentions development-only probe scripts and temp folders on the
  author's machine; the browser itself has no dependency on them.

## Testing notes

- Never touch real browser profiles; use `--data <temp dir>` and delete the folder afterwards.
- Avoid global `SendKeys` while other apps are in use — drive the app with UI Automation or CDP
  on the WebView2 (`--remote-debugging-port=9222`) instead, and verify the foreground window
  before any input.
- `docs\helium_reverse_engineering.md` records the Helium facts this UI is derived from; Helium is
  GPL-3.0, so no Helium code, assets, logos or copy are used — only measurements and behaviour
  parity. Browser extensions installed for testing are third-party packages fetched by the user's
  own copy; none are bundled with Noxium.

## License

Noxium is released under the [MIT License](LICENSE). Copyright (c) 2026 FabianLoax.

Third-party components bundled with or referenced by the project — JetBrains Mono, Manrope and
Space Grotesk (SIL Open Font License 1.1) and the Microsoft.Web.WebView2 SDK (BSD-style license) —
are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
