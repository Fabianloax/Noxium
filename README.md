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

Noxium for Windows is Windows 10/11 x64 only. Your profile lives in `%LOCALAPPDATA%\Noxium` unless
you pass `--data <folder>`; nothing else on the machine is touched.

### First run

Noxium opens a Welcome tab where you can import bookmarks from Chromium-based browsers or Edge
(and close it if you'd rather start clean). DuckDuckGo is the default search engine, and the
clock-only New Tab is one click away.

## Android app (preview)

`android\` contains a native **Kotlin + Jetpack Compose** companion for Android 8.0+ that carries
Noxium's look, spaces and local-only data model to phones and tablets. It is a separate Gradle
project, versioned with the desktop app, and its APK ships under its own release tag
(`android-v0.2.0`).

1. Download **`Noxium-0.2.0-android.apk`** from the
   [Android v0.2.0 release](https://github.com/Fabianloax/Noxium/releases/tag/android-v0.2.0).
2. Open the file on the device and allow installs from the app you downloaded it with when
   Android asks (it is a direct APK, not a Play Store listing).
3. It installs as **Noxium** (`com.noxium.browser`).

What the preview includes:

- **Spaces and tabs** with the desktop interaction model: a top space chip, a Spaces sheet to
  add, rename, recolour or delete spaces, a bottom bar (Back, Forward, omnibox pill, tabs
  button), a tab overview with per-space chips, and an omnibox sheet with local-only
  suggestions (other open tabs, recent history, local `!bangs`, addresses, searches, matching
  tabs/history/bookmarks — no network request is made to build the list).
- **Clock-only New Tab**: Manrope / Space Grotesk typography, the greeting and date, a live
  clock with a day-progress bar, and a per-space grid of pins (tap to open, long-press to edit
  or remove, "+" to add).
- **Native Compose pages** for `noxium://history`, `bookmarks`, `downloads`, `extensions`,
  `settings` and `welcome`: history records only `http(s)` pages (a revisit within 45 s updates
  the existing row, capped at 4,000 entries), bookmarks, downloads, search engine choice
  (DuckDuckGo default), light / dark / system theme with the same accent palette as Windows,
  and "Reopen tabs on launch".
- **Real Android `WebView` tabs** kept in a per-activity pool, restored per space, with an
  error card and Try again / New tab actions; http/https links from other apps open in Noxium.
- **Downloads** through Android's `DownloadManager` into the app's external files folder, with
  open (via `FileProvider`) and remove from the Downloads page.
- **Local-only persistence** in the app's private storage (`state.json`, `history.json`,
  `bookmarks.json`, `downloads.json`) with atomic writes and quarantining of corrupt files — no
  account, no sync, no telemetry.

### Honest Android limits

- **No extensions.** On Windows, Noxium loads real Chrome extensions through WebView2. Android
  System WebView (the Chromium-based engine that ships with Android and updates through the
  Play Store) has **no browser-extension API**, so the Android app cannot install or run Chrome
  extensions; its Extensions page says so plainly. Use the Windows build when you need them.
- **Preview build, debug-signed.** The APK is signed with the standard Android debug key so it
  can be installed without a paid signing service or secrets. Expect "unknown developer"
  warnings, and switching to a differently signed build later needs an uninstall first.
- **Verification is build-level, not device-level.** The project was compiled, unit-tested and
  linted on the author's machine (JDK 17, Android SDK 35, build-tools 34.0.0, Gradle 8.10.2);
  32 JVM unit tests cover URL resolution, `!bangs`, suggestions and formatting. No
  emulator or physical device was available, so on-device behaviour — WebView rendering, soft
  keyboard/IME in the omnibox, `DownloadManager`, rotation and process death — is compiled and
  statically inspected but **has not been run on a device yet**. Treat it as a preview.
- No extension, profile-import, find-in-page, reading-mode or sync features on Android; the UI
  and strings live in the APK (English only for now).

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
IDs in the app, toggling, removing, and restarting with extensions still active. Dark Reader was
confirmed to actually restyle pages dark and to keep doing so after a restart. Unpacked folders,
signed `.crx` and `.zip` packages, duplicate rejection and per-space isolation were verified at
service level (the native file pickers themselves are not clicked by automated tests).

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

# run with an isolated profile (recommended for testing)
.\bin\Debug\net10.0-windows\Noxium.exe --data "$env:TEMP\noxium_verify"
```

Pushing a `v*` tag runs `.github/workflows/release.yml`, which publishes the portable zip on
GitHub Actions and attaches it to the release. You can also run the workflow manually from the
Actions tab to get a zip artifact.

### Build the Android app

Requirements: JDK 17 and an Android SDK with **platform 35** and **build-tools 34.0.0** (set
`ANDROID_HOME`, or write the SDK path to `android\local.properties` as
`sdk.dir=...`). No Android Studio is needed. From `android\`:

```powershell
# in android\
.\gradlew.bat :app:assembleRelease :app:testDebugUnitTest :app:lintRelease
# -> app\build\outputs\apk\release\app-release.apk
```

Add `--offline` if the Gradle cache is already populated (lint is the one task that needs its
own tooling artefact cached; without it, run at least once online). Pushing an `android-v*` tag runs
`.github/workflows/android.yml` (Linux runner, JDK 17, Android SDK 35), which builds the APK,
runs the unit tests and lint, uploads `Noxium-<version>-android.apk` as an artifact and attaches
it to the matching release. The desktop `v*` workflow is not triggered by `android-v*` tags.

The release build type is signed with the local debug keystore on purpose (no secrets, no paid
signing) and is not minified yet.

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
- `android\` — the Android companion as a standalone Gradle project (Kotlin 2.0.21, AGP 8.7.3,
  Jetpack Compose BOM 2024.12.01, Gradle 8.10.2): `app\src\main\java\com\noxium\browser\`
  (`MainActivity.kt`, `browser\BrowserState.kt` for tabs/spaces/WebView pool, `core\` for
  `!bangs`, URL resolution, suggestions and formatting, `data\` for Gson-backed local storage,
  `ui\` for the Compose screens, overlays and theme tokens), bundled fonts in
  `app\src\main\res\font\`, and JVM unit tests in `app\src\test\`.
- `docs\helium_reverse_engineering.md` — evidence log, measured geometry, token mapping, the
  deep dive on Helium's first-run intro + auto-installed extensions, the Noxium loading
  veil/favicon/setup-tab designs, the extension research/correction, the Android build notes
  and the verification log.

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
Space Grotesk (SIL Open Font License 1.1), the Microsoft.Web.WebView2 SDK (BSD-style license) and
the Android app's AndroidX / Compose, Kotlin, coroutines and Gson dependencies (Apache License
2.0) — are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
