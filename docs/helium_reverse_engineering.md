# Helium reverse engineering — evidence log (ground truth for Noxium's UI rebuild)

Date: 2026-12-21. Source install referenced during development: `%LOCALAPPDATA%\imput\Helium`
(read-only reference; its `User Data` profile was never modified). Runtime probes ran against a
throwaway profile in `%TEMP%\opencode\helium_probe`.

Helium is GPL-3.0. **Nothing from Helium's code, assets, logos or copy is copied into Noxium.**
Only facts, measurements and feature behaviour were studied; Noxium's implementation is original.

## 1. Runtime evidence (screenshots + pixel probes)

Screenshots (`%TEMP%\opencode\shots\`): `helium_blank.png`, `helium_ntp.png`, `helium_ntp2.png`,
plus zoom crops `helium_strip.png`, `helium_strip_left2x.png`, `helium_strip_right2x.png`,
`hel_right3x.png`, `hel_left3x.png`, `hel_frame4x.png`. Capture is 1920×1091 physical pixels on a
1920×1080 @ 150 % DPI display (physical = 1.5 × logical px).

Measured:

| Element | Physical px | Logical px | Colour |
|---|---|---|---|
| Window edge border (top) | 1 | ~1 | `#7A7A7A` (OS border) |
| Tab strip | ~52 | ~34 | `#FFFFFF` |
| Active tab fill | — | height 31, top inset ~4 | `#EDEDED`, rounded top corners |
| Toolbar | ~45 | ~30 | `#FFFFFF`, rounded-rounded omnibox pill |
| Omnibox pill | 40 high | ~27–28 | `#EDEDED`, full-round |
| Separator under toolbar | 1 | 1 | `#E9E9E9` |
| Page area | — | — | `#FFFFFF`, rounded top corners, hairline frame |
| Content width | x 10–1855 | ~1230 | 16:9 window |

- Omnibox focused: blue outline + blue caret, existing text selected (`about:blank` selected).
- Tab strip: active tab with `×` close, `+` new-tab button, window controls on the right are thin
  glyphs `− □ ×` (no accent fill on hover-close in the capture).
- Toolbar left: back, forward, reload. Right of pill: red shield (uBlock), extensions puzzle,
  profile avatar circle.
- New tab page: pure white, only an "Add shortcut" tile (blue `+` in a light `#EDEDED` rounded
  square) centred near the top.

## 2. Source facts (mirrors in `%TEMP%\opencode\helium_src\`)

### Theme / colour
- `helium_chrome_color_mixer.cc`
  - Light: frame/toolbar = `ui::kColorSysBase` (white); toolbar/content separator =
    `kColorSysSurfaceVariant`.
  - Location bar bg = `kColorSysOmniboxContainer` @ alpha `0xCC`; **active tab bg = location bar bg**;
    inactive tabs transparent; inactive hover = `0x45/0xFF` alpha of active tab bg; inactive tab fg =
    `kColorSysOnSurfaceSecondary`; new-tab button bg = toolbar.
  - Light NTP most-visited tile = `kColorSysOmniboxContainer`.
  - `kColorToolbarSeparatorDefault` = button icon colour over toolbar @ `0x3A`.
  - Dark NTP bg = `BlendForMinContrast(AlphaBlend(kColorSysBase, kColorToolbar, 0x55), …)`.
  - Tab outline transparent (except high-contrast).
- `helium_ui_color_mixer.cc`: `kColorBubbleBorder` = `kColorSysStateHoverOnSubtle` (dark) /
  `kColorSysSurfaceVariant` (light).
- `helium-color-scheme.patch` palette: primary10 `#001159`, 20 `#00218D`, 25 `#0029A8`,
  30 `#1235BA`, 40 `#3551D2`, 50 `#516BEC`, 60 `#7087FF`, 70 `#95A6FF`, 80 `#BAC3FF`,
  90 `#DEE1FF`, 95 `#F0EFFF`, 99 `#FEFBFF`.
- Default theme = grayscale (`UseDefaultTheme()`); palette selection only changes accent harmony.

### Layout (`layout-constants.patch`)
- Default layout Classic (0) of `{kClassic, kCompact, kVertical, kDynamic}`; vertical tabs
  expand-on-hover default false. Compact density.
- Tab strip height 34; tab height = location-bar height (28) + strip padding (3) = 31; strip padding 3.
- Location bar height 28 (spacious 32, touch 36); child corner radius 6; radius for the pill is
  rounded (full-round in the screenshot).
- Toolbar: button height 28, icon 16, button padding 3, divider 1px spacing 6, interior margin
  VH(3, 6); new-tab button leading margin 4; trailing icon size 18.

### Tabs (`tabs.patch`)
- Compact tab width 190 DIP (spacious 232, split 250); horizontal padding 2; shape horizontal
  inset 4; separator thickness 1 margin 5.

### Toolbar (`toolbar.patch`)
- Toolbar button corner radius `Emphasis::kHigh` (rounded square, not pill).
- Split-tabs button only visible when the tab is pinned.

### App menu (`app-menu-model.patch`, `app-menu-button.patch`)
- Removes Send-to-Self, promotions, Safety Hub, profile submenu, Passwords & Autofill submenu,
  Reading mode, vertical-tabs toggle, skills/extensions submenu (single "Extensions" item).
- Keeps: Recent tabs, Bookmarks, Tab groups, Extensions, Clear browsing data, Customize Chrome,
  Settings. Exit moved to Tools.
- Menu button: plain toolbar inkdrop, `ShouldPaintBorder()` true, no highlight colours.

### Find bar (`find-bar.patch`)
- Top-right of content area; base padding 4, horizontal gap 6, rounded corners, `STANDARD_SHADOW`
  elevation 4, bg `kColorFindBarBackground`; no find page-action chip.

### New tab page (`clean-new-tab-page.patch`, `always-use-better-ntp.patch`, `restyle-ntp-tiles.patch`)
- No OneGoogleBar / logo / compose / threads / Microsoft module.
- Shortcut tiles: radius 10, icon container 46 px radius 8, favicon 30 px, title without pill,
  action buttons 28 px margin 4.

### Defaults
- Search engine: DuckDuckGo (`regional_settings.json` ZZ list: duckduckgo, ecosia, bing,
  break_stuff_google, qwant, kagi, startpage, brave).
- Bangs: native TemplateURLs with keyword `!<bang>`, short name, URL template, favicon
  `<origin>/favicon.ico`, `bang_id` + `bang_category`; `TemplateURLBangManager`; 13,000+ local bangs.
- Memory Saver enabled by default (`kMemorySaverModeState = kEnabled`, medium aggressiveness) →
  inactive tabs get discarded.
- Fluent overlay scrollbars enabled by default on all desktop platforms.
- uBlock Origin installed as component (incognito enabled). Defaults patch is partial.
- User's own profile has 3 extensions: `ahmpjcflkgiildlgicmcieglgoilbfdp` v3.3.17 (name
  unresolved), `cclelndahbckbenkjhflpdbgdldlbecc` v0.7.2 "Get cookies.txt LOCALLY",
  `ghmbeldphafepmbegfdlkpabdhbakde` v1.46.0 "Proton Pass: Free Password Manager";
  `external_extensions.json = {}`.

## 3. Noxium token mapping (derived, original implementation)

Light (default):
- window / chrome `#FFFFFF`; surface-1 (active tab, omnibox, hover tiles) `#EDEDED`;
  hover `#F3F4F6` (`#EDEDED` @ ~45 % on white); separator `#E9E9E9`; border-strong `#DADCE0`.
- text `#1F1F1F`; muted `#5F6368`; faint `#80868B`.
- accent `#3551D2`; accent hover `#516BEC`; accent-soft `#DEE1FF`; accent-text `#FFFFFF`.
- danger `#D93025`; good `#188038`.

Dark (restrained neutral):
- chrome `#202124`; surface `#292A2D`; surface-2 `#35363A`; hover `#2E2F33`;
  border `#3C4043`; text `#E8EAED`; muted `#9AA0A6`; faint `#80868B`.
- accent `#7087FF`; hover `#95A6FF`; accent-soft `#2C3563`; accent-text `#0B1020`.
- danger `#F28B82`; good `#81C995`.

Geometry as built (logical px, matches the measured Helium strip at 150 % DPI):
- tab strip 34 high, top tabs 190×29, radius 9, gap 2, active fill `#EDEDED`, titles 13 Medium;
  `+` (28×28) sits immediately right of the last tab; window buttons 46×34 neutral.
- toolbar row 38 high with 28×28 ghost buttons; omnibox pill 28 high radius 14 in `#EDEDED`,
  2 px focus ring in the accent colour with white fill; hairline `#E9E9E9` under the toolbar.
- New Tab tab icon is the blue Noxium brandmark, not a letter tile.
- On launch focus goes to the page, so a fresh New Tab shows the resting grey pill with
  “Search DuckDuckGo or type a URL” instead of a blue ring.

## 4. Behaviour parity — built vs deferred (WebView2-feasible subset)

Built and compiling in Noxium:
- DuckDuckGo default search; light grayscale default theme with cobalt accent; system UI font on
  chrome and local pages; light-first local pages (NTP clock only, history/bookmarks/downloads).
- Native local `!bangs` (`src\Bangs.cs`, 22 triggers: `!g !ddg !b !brave !sp !e !yt !w !gh !so
  !mdn !npm !nuget !pypi !imdb !a !r !maps !img !tr !wa !arch`). Resolved in `ResolveInput`
  (Enter navigates straight to the site search / home URL) and offered as `BANG` suggestion rows
  with a `!trigger` hint. Offline, no remote lookup or tracking.
- Local-only omnibox suggestions (Helium's patch only removes pedals; Noxium stays local by design).
- Minimal app menu: New tab · History · Bookmarks · Downloads · Tools ▸ (Reading mode, Split view,
  Notes, Find in page, Zoom in/out/Actual size, Print…, New space…, Command palette) · Clear
  browsing data… · Settings · About Noxium.
- Ad/tracker blocking (existing blocklist) + per-site shield pause.
- Hibernate tab (tab context menu on a background tab): disposes its WebView2 and keeps the tab
  row/title/URL; activating it reloads through `EnsureLoadedAsync`. Restore-session and lazy
  restore (background tabs stay asleep) already existed; close-on-exit cleanup option exists.
- Slim quiet scrollbars on local pages, compact top-right find bar, zoom badge.
- First-run setup as a full tab (`noxium://setup`, `noxium://import`) rendered by the local
  `setup.html` page instead of a smaller separate window (2026-12-22, see §6.3).
- Real per-site favicons across tabs, pins, bookmarks bar and library pages; letter tiles only
  when a host truly has no icon (2026-12-22, see §6.2).
- Original loading veil on top-level web navigations: orb mark, indeterminate 128×2 bar and the
  destination hostname; light/dark, CSP-safe, never flashes on fast pages (§6.1).
- Browser-extension library in version 0.2.0: install from a Chrome Web Store link/ID, an
  unpacked folder or a `.zip`/`.crx` package; per-space profiles; enable/disable, options/popup
  as tabs, remove, restart persistence (§8, which also corrects §5.3).

Deferred / not done in WebView2:
- Automatic idle-tab hibernation timer (manual hibernate only for now; no memory-pressure signal
  exposed cheaply by WebView2).
- Fluent overlay scrollbars on arbitrary web content (Chromium feature flag, unverified in
  WebView2; local pages already use slim custom scrollbars).
- Chromium-level 13,000-bang catalogue, native uBlock component, Chrome Web Store browsing UI,
  extension toolbar popups/side panels, extension auto-updates (§8.2 lists the platform limits).
- Helium's consent-gated proxy auto-install on first run (Noxium never installs extensions on its
  own; every install is an explicit user action).
- Page area rounded top corners + hairline frame (left flat white; low visual payoff, skipped).

---

## 5. Deep dive #2 (2026-12-22) — Helium's first-run "loading screen" and auto-installed extensions

Trigger: the user noticed that Helium "auto-downloaded my extensions" and that "the loading
screen is better than ours". Sources: the installed Helium 0.23.4.1 (`Application\0.23.4.1`),
its read-only `User Data\Default` profile, and the public source mirrors fetched to
`%TEMP%\opencode\helium_research\` (`helium-onboarding-main`, `helium-prism-main`,
`patches__helium__core__onboarding-page.patch`, `patches__brave__custom-importer.patch`,
`patches__helium__core__proxy-extension-downloads.patch`,
`chromium__chrome__browser__importer__extensions_import_helpers.cc`,
`chromium__chrome__browser__ui__webui__onboarding__onboarding_handler.cc`,
`chromium__components__extstore_fixups__*`).

### 5.1 The "loading screen" is actually the first-run Welcome intro
It is not a page-loading animation: it is Helium's onboarding page (`Welcome.svelte` in
`helium-onboarding-main`) played once on first run.
- Gated by `hasSeenIntro` / `kHeliumDidOnboarding`; the real profile's `Preferences` contains
  `helium.completed_onboarding = true`.
- Intro state (`#welcome-logo-intro`): a centred 84 px Helium logo, absolutely positioned at
  50 % top, `intro-logo-center` **1.7 s `cubic-bezier(0.16, 1, 0.3, 1)`**, delay
  `ONBOARDING_INTRO_DELAY_MS (800 ms) + 850 ms`, from `opacity 0; translateY(360px)` to
  `opacity 1; none`. An OGL `GradientShimmer` sits behind the logo in `helium-prism-main`.
- After `LOGO_TRANSITION_DELAY_MS = 800 + 1600 = 2400 ms`, `document.startViewTransition`
  swaps the intro logo for the 48 px inline logo: group animation **0.72 s
  `cubic-bezier(0.32, 1, 0.4, 1)`**, image-pair `intro-logo-arc` 0.72 s (20 % `translateY(-40px)`),
  and the page copy (38 px `h1`, 21 px `p`, max-width 548 px, left-aligned) fades in at
  `800 + 1800 ms`. The page is `inert` while the intro animates. Reduced-motion falls back to a
  short fade (logo 0.5 s at +0.2 s, state fade 0.5 s at +1.6 s) with no ViewTransition.
- After the intro, the 7-page flow is Welcome → Helium Services → Search engine → Data import →
  Password manager → Default browser → Finish. Welcome offers "Use defaults" (accept schema,
  `services.user_consented`, `completed_onboarding`, open a new tab) or "Configure".

### 5.2 Where the extensions came from
`User Data\Default\Extensions` (read-only check) holds exactly three unpacked webstore items:
`ahmpjcflkgiildlgicmcieglgoilbfdp` 3.3.17 **Free Download Manager** (its `_locales\en`
`appName`), `cclelndahbckbenkjhflpdbgdldlbecc` 0.7.2 **Get cookies.txt LOCALLY**, and
`ghmbeldphafepmbegfdlkpapadhbakde` 1.46.0 **Proton Pass: Free Password Manager**.
- They arrive through Chromium's profile-import extension installer
  (`WebstoreInstallerForImporting` in `extensions_import_helpers.cc`), used by Helium's patched
  importer (`custom-importer.patch`), and are downloaded through Helium's extension proxy
  (`proxy-extension-downloads.patch`: `services.ext_proxy` / "Helium Services" consent toggle).
- `PasswordManager.svelte` lists Proton Pass, Bitwarden, 1Password, KeePassXC, Dashlane and
  iCloud Passwords with their webstore IDs; password-manager onboarding is skipped when
  `services.ext_proxy` or `services.enabled` is off (`onboarding-flow.ts`). Extension IDs are
  also pinned in `extstore-fixups` and `components\helium_services\extension_ids.h`.
- So Helium can offer one-click install because it is a Chromium fork with a webstore proxy.

### 5.3 What WebView2 cannot do — corrected 2026-12-22
The original text here said WebView2 "exposes no Chrome extension API or loader". That was
**wrong** and is superseded by §8. WebView2 does load extensions: the environment option
`CoreWebView2EnvironmentOptions.AreBrowserExtensionsEnabled = true` plus
`CoreWebView2Profile.AddBrowserExtensionAsync(folder)` (SDK 1.0.3719.77, runtime
159.0.4402.72). Noxium 0.2.0 uses that API and ships an extension library (§8).

What remains true is narrower. WebView2 has no host UI for extension toolbar popups or side
panels, no built-in store browsing, and no extension auto-update; Helium's one-click first-run
proxy auto-install (a Chromium fork privilege) is still not replicated, and Noxium does not
auto-install anything. The onboarding/import flow remains original and functional (import
bookmarks/reading list, pick a search engine, choose a password-manager companion site, finish).

---

## 6. Noxium's original answers (2026-12-22) — built, not copied

All three are original Noxium design using only the facts above (timing/layout lessons and
WebView2 platform behaviour). No Helium code, logo, shimmer shader, copy or assets are used.

### 6.1 Loading veil — `src\PageLoader.cs`
The user meant "the loading screen" = the first-run Welcome moment. Noxium already has an
original full-tab setup page (§6.3); the missing piece was what a **web page** shows while it
loads. Noxium now injects a calm veil at document start on top-level http/https navigations:
- A second document-created script registered right after `Bridge.Js` in `ConfigureCore`
  (`MainWindow.Web.cs`); `window.top === window` + protocol + `noxium.local` + `.pdf` checks mean
  iframes, local pages, Glance webviews and PDFs never receive it.
- Open shadow root + constructable `adoptedStyleSheets` (with `<style>` fallback), no inline
  `innerHTML`: immune to page CSS and strict CSP (`/slow?csp=1` verified).
- 46 px original Noxium orb mark (breathing 2.8 s), a 128×2 indeterminate bar (`nv-slide`
  1.15 s, accent `#3551D2` / dark `#7087FF`), and the destination hostname (leading `www.`
  stripped). Surface `#FFFFFF`, dark `#202124` via `prefers-color-scheme`. `role="progressbar"`,
  `aria-label="Loading <host>"`; reduced-motion shows a static bar; print hidden.
- No flash on fast pages: the reveal waits 120 ms and is abandoned if `DOMContentLoaded` was
  already seen; fades out 240 ms (`cubic-bezier(.22,1,.36,1)`) then removes its host; `load` /
  `pageshow` finish immediately; 8 s hard fallback.
- WPF airspace prevents a XAML overlay above WebView2, hence the injected page veil plus the
  tab-row progress hairline (opacity 0.26).
- Hard-won: `document.documentElement` is `null` at document-created time. The script waits for
  the root with a `MutationObserver` + 2 ms fallback poll, then mounts; `window.__noxVeil`
  reports `{on:true|false}` for tests.

### 6.2 Favicon pipeline — `src\FaviconService.cs` + `src\Bridge.cs` + `MainWindow.Web.cs`
Goal: an icon must belong to the site it labels; never a generic/previous site's icon.
- `FaviconService`: memory + disk cache `DataDir\favicons\<sha1(host)>.png`; every candidate is
  decoded and validated as a real image (≤512 KB, ≤128 px, normalised PNG, data-URI cap); misses
  are cached for 30 min on public hosts. Ranked: Disk → Links → Direct → Live → Service.
- Resolution chain: page-declared `<link rel="icon|apple-touch-icon">` (discovered by the
  injected `Bridge.cs` page script → `faviconLinks` message → host) → `origin/favicon.ico` →
  `origin/apple-touch-icon.png` (public hosts) → DuckDuckGo icon service
  `https://icons.duckduckgo.com/ip3/<host>.ico`. Public warming via `WarmIconsAsync` resolves
  bookmarks/pins/history icons before first visit.
- Live engine icon: `CoreWebView2.FaviconChanged` → `GetFaviconAsync(Png)` → ingest only if the
  source host still matches the tab; the icon is rejected if it is Chromium's placeholder
  "blank document" glyph (16×16, pure dark monochrome on ~36 % transparency) — that was the
  "generic icon on a site with no icon" bug; such hosts now keep their letter tile.
- Host-keyed UI: switching host at navigation start clears the tab icon to the new host's cached
  icon or letter tile, then resolves; `ApplyHostIconToUi` updates bookmarks/pins/tabs for that
  host and pushes fresh data URIs to local pages (220 ms debounced); `RefreshBookmarksBar()`
  re-renders `ItemsControl` rows (`Bookmark` has no INPC); pins update through `Pin.Icon`.
- Local pages: `window.NX.tile(item, size)` in `common.js` renders `<img class="tile-img">` for
  `data:image/(png|jpeg|gif|webp|bmp|x-icon)` icons and falls back to the letter tile on image
  error. `ShowFavicons=false` → letter tiles everywhere.
- Verified case study: `127.0.0.1:8791/sitea/` declares an ORANGE link icon while the root
  `/favicon.ico` is GREEN; the cached PNG and tab/bookmark icon are orange. `127.0.0.2` (no icon
  anywhere) stays a letter tile with no cache entry. `localhost` (no declared link, root
  `/favicon.ico` green) shows the green root icon. GitHub gets its real icon from the service
  before first visit.

### 6.3 Setup as a tab — `Assets\Web\setup.html` + `MainWindow` routes
`SetupWindow.xaml/.cs` was deleted. `ShouldShowFirstRun` is true only for a truly fresh profile;
the app opens a tab titled "Welcome" at logical `noxium://setup` (physical
`https://noxium.local/setup.html`; `noxium://import` → `?mode=import`, title "Import bookmarks").
The page is an original Noxium "first light" composition: orb mark, glass card, bookmark-source
rows, file picker, and a finish step; it talks to the host through the protocol
`ready / setup / setupFile / setupDone` and actions `pickFile / import / finish`. Leaving or
closing the setup tab marks setup complete. Settings → "Import bookmarks…" reopens the same tab.

---

## 7. Verification (2026-12-22, focus-free harness)

- `%TEMP%\opencode\t40_favicons.py`: **24/24 checks pass** across three fresh temp profiles.
  - P1 light: fast page has no veil residue (`{h:false,on:false}`); link icon cached orange;
    library Site A row shows the orange PNG as a `data:image/png` tile; `127.0.0.2` no cache /
    letter tile; `localhost` green root icon in cache + library; slow page veil mid-load
    (host, `.veil.in`, bg `rgb(255,255,255)`, label `127.0.0.1`, `role=progressbar`, adopted sheet,
    mark) then clears to the page's `h1`; strict-CSP slow page veil works and clears; fast page
    after veil clean; iframe has no veil in frame; Noxium new tab has `typeof window.__noxVeil ===
    "undefined"` and no veil host.
  - P2 dark: veil surface `rgb(32,33,36)` and clears.
  - P3 `ShowFavicons=false`: library `.tile.has-img img` count 0 with 4+ rows; letter tiles.
- `t41_probe.py` first proved the shadow-DOM veil geometry `[0,0,1280,592]` and the orange link
  icon cache; `t42_ntp_probe.py` confirmed the clock-only New Tab renders after the first paint
  (`TUESDAY, DECEMBER 22 · Good night · 01:44 AM`).
- Screenshots: `%TEMP%\opencode\shots\t40_*.png`, `t42_ntp_cdp.png` (tab favicons in chrome,
  bookmarks bar icons, library tiles, light/dark veil, favicons-off chrome).
- Foreground was never changed (`fg_info()[0] == fg0` in every phase); only temp `--data`
  profiles were used; the user's real Helium profile was only read.

---

## 8. Browser extensions on WebView2 — research, correction and implementation (2026-12-22)

Trigger: the user asked why the README said extensions can't load, whether the stack should
change (e.g. to Rust), and whether Noxium could support extensions and be simpler to install.
This section is the correction, the primary-source research, the probes, the implementation and
the verification.

### 8.1 Why the earlier claim was wrong, and why Rust would not help

- The earlier "WebView2 cannot load extensions" statement (README, §5.3, lesson L-0104) was
  written from the stale Learn feature-differences table and never checked against the SDK.
- The SDK assembly (Microsoft.Web.WebView2 1.0.3719.77) and Learn API reference document
  `CoreWebView2EnvironmentOptions.AreBrowserExtensionsEnabled` and
  `CoreWebView2Profile.AddBrowserExtensionAsync(folder)`, plus
  `GetBrowserExtensionsAsync`, `CoreWebView2BrowserExtension.EnableAsync(bool)`, `.RemoveAsync()`,
  `.Id`, `.Name`, `.IsEnabled`. Learn API pages checked 2026-12-22 (page timestamp 2026-12-14):
  - https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2profile.addbrowserextensionasync
  - https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2environmentoptions.arebrowserextensionsenabled
  - https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/browser-features (table is
    stale: it lists extensions as unavailable; API reference + runtime behaviour win)
- Runtime probe `ExtProbe.exe` (off-screen WPF, temp profile) confirmed extensions load and run
  with runtime 159.0.4402.72.
- **Stack question:** a Rust rewrite (wry/tauri or similar) still wraps the system WebView2 on
  Windows, so it would inherit exactly the same extension API and limits — a lot of work for zero
  new capability. Only embedding a full Chromium engine (CEF, Electron) changes the picture; that
  adds 150–250 MB+ installs, higher RAM use, and a second browser engine for Noxium to ship and
  patch, and Electron still supports only a subset of Chrome extensions. Staying on
  C# WPF + WebView2 and building the extension library on the real API was the right trade.
  Installation was made simple instead by shipping a self-contained portable zip (README).

### 8.2 API facts and platform limits (primary sources)

- `AreBrowserExtensionsEnabled` defaults to `false`; it must be set to `true` consistently for
  every environment opened on the same profile folder, otherwise environment creation fails with
  `HRESULT_FROM_WIN32(ERROR_INVALID_STATE)`.
- `AddBrowserExtensionAsync(folder)` takes a folder containing `manifest.json` at its top level.
  Extension metadata is limited to `Id`, `Name`, `IsEnabled`, `EnableAsync`, `RemoveAsync`.
  There is **no** API for action popups, side panels, toolbar buttons, extension settings pages
  or a store installer.
- Changing files inside an installed extension folder makes WebView2 drop the extension from the
  profile, so Noxium always loads from its own stable copy, never from the user's folder.
  Installs persist inside the WebView2 profile; calling `AddBrowserExtensionAsync` again on the
  same folder reinstalls it.
- Two extensions are present in a fresh profile by default and are never listed or touched:
  `dgiklkfkllikcanfonkcabmbdfmgleag` (Microsoft Clipboard Extension) and
  `mhjfbmdgcfjbbpaeojofohoefgiehjai` (Microsoft Edge PDF Viewer).
- **Store identity:** a Chrome Web Store CRX3 header carries proofs; proof[1] contains the
  294-byte DER SPKI public key, and field 10000 carries the 16-byte crx_id. Injecting the public
  key into the unpacked copy's `manifest.json` as `"key": base64(SPKI)` makes WebView2 derive the
  real store ID (`sha256(key)`, first 16 bytes, hex nibbles mapped 0–15 → a–p). Verified:
  `ddkjiahejlhfcafbddmgiahcphecmpfh` = uBlock Origin Lite, `eimadpbcbfnmbkopoojfekhnkhdbieeh` =
  Dark Reader.
- CRX download endpoint (Chrome UA):
  `https://clients2.google.com/service/update2/crx?response=redirect&prodversion=<ver>&acceptformat=crx2,crx3&x=<urlencoded "id=<ext_id>&uc">`
  returns HTTP 200 CRX3. Zip offset is `12 + uint32LE(data[8:12])` for CRX3 and
  `16 + keyLen + sigLen` for CRX2.
- Known platform limits (GitHub `MicrosoftEdge/WebView2Feedback`):
  - #5805 (open, 2026-11-11): host app cannot show extension side panel (`chrome.sidePanel`) or
    the action popup; extension pages can only be hosted as regular tabs
    (`chrome-extension://<id>/…`).
  - #4627 (closed, 2024-06-14): no API to manage extension settings.
  - #3694: no direct Chrome Web Store install flow; Edge Add-ons refuses non-Edge browsers.
  - #5113: newly added extensions staying disabled — fixed in runtime ≥ 135.0.3163.0.
  - #3728: extension pages are navigable; extension DevTools panels are missing.

### 8.3 Empirical probes (2026-12-22, `%TEMP%\opencode\nox_ext_probe\ExtProbe.exe`, throwaway profiles)

- Tiny local extension `ext_simple` loaded; localized name (`__MSG_extName__`) resolved; its
  content script injected a marker element (`simple-ok`).
- `chrome-extension://<id>/options.html` and `/popup.html` opened and rendered as normal tabs.
- Store CRXs extracted and loaded with real names: uBlock Origin Lite 2026.1218.1630 (popup
  `popup.html`, options `dashboard.html`), Dark Reader 4.9.135 (popup `ui/popup/index.html`,
  options_ui), Bitwarden 2026.11.2 (popup `popup/index.html`). With the key-injection step,
  WebView2 reported the genuine store IDs for uBO Lite and Dark Reader.
- `EnableAsync(false/true)` worked and persisted across environment restarts.
- Dark Reader effect confirmed on `https://example.com/` after a restart: no manual hook, the
  extension restyled the page (`data-darkreader-scheme="dark"`, body background
  `rgb(24, 26, 27)`, text `rgb(232, 230, 227)`). `localhost` was not darkened because Dark
  Reader excludes it by default.
- uBlock Origin Lite loaded and persisted, but in-page filtering was not demonstrated in the
  probe (it gates filtering per site through its popup/permissions); the docs say so instead of
  overclaiming.

### 8.4 Noxium implementation (v0.2.0)

- `src\ExtensionService.cs` — index `<data>\extensions.json`; managed copies
  `<data>\extensions\<key>\` (`key` = real extension ID or `loc-<12hex>`); `.stage-*` work dirs
  cleaned at startup; per-extension `Spaces` map (`spaceId → enabled`); CRX2/CRX3 header parser,
  key injection, CRX/ZIP extraction with zip-slip rejection and 220 MB / 12,000-entry caps;
  `_locales/__MSG_*__` name/description resolution; options/popup/icon extraction (icon inlined
  as data URL ≤ 160 KB); per-space sync semaphore; `SyncProfileAsync` never throws; add/enable/
  remove roll back the index on failure; atomic index writes; built-in runtime extensions never
  listed or removed; `ParseStoreId` accepts any store URL text or bare 32-char ID.
- `src\MainWindow.Extensions.cs` — store/folder/package installs scoped to the tab's space,
  toggle, remove, open extension page as a new tab (`chrome-extension://` URLs only and only for
  an extension installed in that space), `extResult` messages, toasts; one operation at a time
  per space; native `OpenFolderDialog` / `OpenFileDialog` pickers.
- `Assets\Web\internal.html` + `js\internal.js` + `css\internal.css` — Extensions tab (fourth
  tab in the library, Ctrl+1–4): install panel (input + Install + Load folder… + Load .zip /
  .crx…), honest note about WebView2's tab-hosted popup/options; rows with icon/letter tile,
  name, version chip, Off chip, description, source, extension ID, enable switch, Options/Popup
  links, remove; filter across name/description/version/ID; empty vs no-match states.
- Navigation/plumbing: `AreBrowserExtensionsEnabled = true` in `GetEnvAsync`; per-tab
  `SyncProfileAsync` before navigate; `noxium://extensions` routed in Chrome/Panels/Dialogs/
  CommandPalette; `BuildInternalJson("extensions", spaceId)`; internal messages accepted only
  from local Noxium pages (`IsLocalPhysical`), so web and extension pages cannot drive installs.
- Version 0.2.0; self-contained single-file win-x64 portable publish; release workflow
  `.github/workflows/release.yml` (tag `v*` builds the zip on GitHub Actions and attaches it to
  the GitHub Release).

### 8.5 Verification (2026-12-22)

**1. UI end-to-end — `Temp\opencode\t41_extensions.py`** (throwaway profile, focus-free over CDP;
the foreground window was asserted unchanged at every phase and never moved):

- First run: 42 PASS / 7 FAIL. Triage found three real bugs (fixed) and four wrong test assumptions:
  - fixed: the `Off` chip did not appear on a host-confirmed disable (`internal.js` read a stale field);
  - fixed: Escape in the filter box left the query/status behind — now clears the input and hides an
    idle status;
  - fixed: the host error path did not refresh internal pages (`PushInternalPages()` before
    `SendExtResult`);
  - test-side: extension options/popup pages are small SPA shells that fill in after `load` (assert
    document ready + shell, not link count); the toggle check needed to poll `extensions.json` for the
    host-confirmed `Spaces` value; the filter footer reads `1 item` / `2 items`; after a restart only
    the restored active tab has a CDP target (lazy session restore), so the test selects the
    Extensions tab first.
- Second run after the fixes: **52 PASS / 0 FAIL** (`t41_results.log`), covering:
  - P1 fresh launch → `setup.html`; `openInternal(extensions)` → `internal.html#extensions` with the
    4 library tabs, empty state copy and all install controls enabled.
  - P2 install Dark Reader from its bare store ID: busy state, row (name, version chip v4.9.135,
    description, "Chrome Web Store", ID, data-URL icon loaded, switch on), Options/Popup buttons,
    status "Installed Dark Reader", footer "1 item", `extensions.json` record, managed copy at
    `<data>\extensions\eimadpbcbfnmbkopoojfekhnkhdbieeh\`, injected `"key"` in the copied manifest;
    Options and Popup open as regular tabs and render the Dark Reader "settings" SPA shell.
  - P3 install uBlock Origin Lite from a full `chromewebstore.google.com` URL (v2026.1218.1630);
    both persisted; footer "2 items".
  - P4 real effect: example.com under Dark Reader ON has `data-darkreader-scheme=dark`, body
    `rgb(24, 26, 27)`; switch OFF → row switch off + `Off` chip + `extensions.json` `Spaces=false`
    + example.com loads unstyled; ON again → dark again.
  - P5 remove uBlock via the trash button: row gone, status "Removed uBlock Origin Lite", managed
    folder deleted, index holds only Dark Reader.
  - P6 validation & chrome: invalid input keeps the text and shows an error; empty input is rejected
    without a busy state; Escape clears the status; switching to Downloads hides the install panel and
    switching back restores it; the filter keeps matching rows (`1 item`), shows "No matches — 0 of 1
    shown" otherwise, and clearing restores the row.
  - P7 restart with the same profile: example.com is darkened again with no reinstall; `state.json`
    restores the tabs (incl. `noxium://extensions` and the Dark Reader popup/help tabs); the Extensions
    library renders the persisted Dark Reader row (on, icon loaded) from `extensions.json`.
  - Screenshots: `shots\t41_ext_empty.png`, `t41_ext_darkreader.png`, `t41_ext_final.png`.
- Re-run after the local-key fix in §8.5.2 (debug build): same 52 checks (see `t41_run3_stdout.log`).

**2. Service-level harness — `Temp\opencode\nox_svc_probe`** (off-screen WPF window, two throwaway
profiles mirroring two spaces, links `src\ExtensionService.cs` directly): **23 PASS / 0 FAIL**, covering
the local install paths behind the native pickers, which the CDP test cannot drive focus-free:

- unpacked folder install (`Source = "Unpacked folder"`, `__MSG_*__` name resolved, version,
  options/popup pages, stable `loc-…` key, stored copy + `extensions.json`, WebView2-assigned ID);
- signed CRX install from disk keeps the real store ID (`eimadpbcbfnmbkopoojfekhnkhdbieeh`) and
  `Source = "CRX package"`; ZIP install (`Source = "ZIP package"`); a folder without `manifest.json`,
  non-package files and missing files are rejected with their messages;
- the first version of the harness caught a real bug: installing the *same* keyless folder/ZIP twice
  created a second `loc-…` copy and a second live extension. Fixed by deriving the local key
  deterministically (SHA-256 of the normalized folder path / package bytes) and matching existing
  records by key too. Re-run: re-installing the same folder/ZIP in the same space is rejected as
  "already installed in this space"; in another space it attaches the existing record;
- space isolation with two profiles: Dark Reader toggled off/on in space A only; removing the ZIP or
  the shared folder from space B leaves space A's live profile and files untouched; `SyncProfileAsync`
  on an empty space is a no-op that leaves the two WebView2 built-in extensions alone; a fresh
  `ExtensionService` on the same data dir reloads 3 records for space A / 0 for space B, and syncing
  keeps all three enabled in the live profile without duplicates.

**3. Portable release artifact** (`publish\` → `dist\Noxium-0.2.0-win-x64.zip`, 57,387,645 bytes,
SHA-256 `B9AC22E2C85D7A8D47827069E5A23521F31F2139E926D8FADD9F64D5D2B7D4DC`; `Noxium.exe` 62,575,352
bytes, SHA-256 `06C6FBF61D256C0B8084F16D3EE563A21E51D968BA4D4A1F45B8D89FF3C14E99`):

- the zip contains only `Noxium.exe` + `Assets\` (22 files); the extracted `Noxium.exe` hash matches
  the published one;
- `Temp\opencode\t_portable.py`: extracted to a fresh folder, launched with a throwaway `--data`
  (focus-free; foreground restored to the user's app after launch and asserted unchanged after the
  CDP checks), the first-run `setup.html` renders from the extracted `Assets\` (2 stylesheets, fonts
  loaded, SVG orb), `openInternal(extensions)` opens `internal.html#extensions` and the Extensions
  library renders its empty state; `state.json` + `WebView2\` are written under `--data`; the exe
  carries version 0.2.0. Result: 15 PASS / 0 FAIL.
- Both test scripts launch throwaway profiles only; no real browser profile is read or written.

**Known verification gaps:**
- The native "Load folder…" / "Load .zip / .crx…" file pickers in the WPF UI are not clicked by an
  automated test (native dialogs need the real foreground); the service methods behind them are the
  ones exercised by the harness above, and the picker callbacks only pass the chosen path through.
- uBlock Origin Lite installs, persists and toggles, but in-page filtering was not verified (it asks
  for site permissions through its popup).
- The GitHub Actions release workflow is exercised by the `v0.2.0` tag run, not locally.

## 9. Android companion (2026-12-22 → 2026-12-28)

Goal: a native Android replica of Noxium's quiet light-first look and local-only model, built from
scratch in `android\` (separate Gradle project, package `com.noxium.browser`, versionName 0.2.0).
Original code only — no Helium code, assets, copy or images are involved.

### 9.1 Toolchain (all free)

| Piece | Version / choice |
| --- | --- |
| Language / UI | Kotlin 2.0.21 + Jetpack Compose (BOM 2024.12.01, Material3, `material-icons-extended` 1.7.6) |
| Build | Gradle 8.10.2 wrapper, Android Gradle Plugin 8.7.3, JDK 17 (Eclipse Temurin) |
| SDK | `compileSdk`/`targetSdk` 35, `minSdk` 26 (Android 8.0+), `buildToolsVersion` 34.0.0 |
| Libraries | `activity-compose` 1.9.3, `core-ktx` 1.15.0, `lifecycle-runtime-ktx` 2.8.7, `kotlinx-coroutines-android` 1.9.0, Gson 2.10.1 |
| Engine | Android System WebView (`android.webkit.WebView`) supplied by the device — no Play Services, no GMS, no paid SDK |
| Tests | JUnit 4.13.2 JVM unit tests (no Robolectric / instrumented device tests) |

The release build type is signed with the standard local debug keystore (no secrets, no paid
signing) and is not minified. Dependencies were resolved once and all later builds ran
`--offline`. No emulator or physical device was available on the development machine (the SDK
install has `platforms;android-35`, `build-tools;34.0.0` and `platform-tools` only).

### 9.2 What was built

- **One `ComponentActivity`** (`MainActivity.kt`) with `enableEdgeToEdge()` (light status/nav bar
  icons follow the in-app theme — per
  <https://developer.android.com/develop/ui/layout/edge-to-edge>), `configChanges` for
  orientation/screen size/uiMode so rotation does not recreate the WebView pool,
  `singleTask` + `VIEW` intent filter for `http`/`https` links, and `onBackInvokedCallback`.
- **`browser\BrowserState.kt`** — the single state holder: persisted model + WebView pool +
  Compose-observable state. Each tab gets a `WebView` lazily when first shown (restored background
  tabs stay light until selected); one `FrameLayout` host is attached/detached from an
  `AndroidView`. WebView policy: JavaScript and DOM storage on (cookies persist across restarts),
  file/content access off, `setSupportMultipleWindows(false)`, permission requests denied by
  default, safe browsing on, mixed content never allowed, no algorithmic darkening
  (`setAlgorithmicDarkeningAllowed(false)` on API 33+, `setForceDark(FORCE_DARK_OFF)` on 29–32 —
  web pages keep their own colours), a desktop user-agent toggle per tab, `WebChromeClient` for
  progress/title/favicon, `WebViewClient` for main-frame error cards (subresource errors ignored),
  external `Intent`s for non-`http(s)` schemes, and `RenderProcessGone` recovery.
- **`core\`** — pure-Kotlin ports of the desktop logic, unit-tested on the JVM: `Bangs.kt`
  (offline `!bangs`), `SearchEngines.kt`, `UrlResolver.kt` (input → New Tab / `noxium://` /
  address / search; `LooksLikeUrl` rules), `Suggestions.kt` (local-only suggestion list),
  `Format.kt` (byte sizes, clock/day percentage, greeting, date, relative badges, download
  status, file-name sanitisation).
- **`data\`** — Gson-backed `Store` in `filesDir`: `state.json` (settings, spaces, tabs, pins,
  active ids), `history.json` (http/s only, 45 s revisit collapse, cap 4,000), `bookmarks.json`,
  `downloads.json`. Writes go through a temp file + rename; corrupt JSON is copied to
  `*.corrupt-<ticks>` and replaced. Every loaded string/list is null-sanitised because Gson can
  bypass Kotlin's non-null constructors via `Unsafe`. Downloads marked `inprogress` become
  `interrupted` on load.
- **`ui\`** — Compose screens using Noxium's token set (`Theme.kt`: light/dark palettes, seven
  accents, 12-colour tile palette, light/dark status-bar icons), bundled Manrope / Space Grotesk
  / JetBrains Mono, and the original `NoxOrb` brand mark: `WelcomeScreen`, `BrowserChrome` with
  `TopBar` / `BottomBar`, clock-only `NewTabScreen` with pin grid, internal screens (History,
  Bookmarks, Downloads, Extensions, Settings, Welcome), overlays (`OmniboxOverlay` with
  `imePadding`, `TabsOverlay`, `SpacesOverlay`, `MenuOverlay`), and `SpaceEditorDialog` /
  `PinEditorDialog` (bare section names are normalised to `noxium://…`).
- **Downloads** go through Android's `DownloadManager` into the app's external files directory and
  are opened with a `FileProvider` (`${applicationId}.files`) or removed from the Downloads page.

### 9.3 Platform honesty — extensions on Android

Android System WebView — the Chromium-based engine that ships with Android and updates through
the Play Store — exposes **no browser-extension API**; there is no Android equivalent of
WebView2's `AreBrowserExtensionsEnabled` / `AddBrowserExtensionAsync`. The Android app therefore
cannot install or run Chrome extensions, and its Extensions page says so explicitly ("Extensions
live on the desktop") rather than faking a library. Desktop Noxium keeps its WebView2 extension
support (§8).

### 9.4 Verification

- **JVM unit tests:** `:app:testDebugUnitTest` → 32 tests, 0 failures, 0 errors:
  `BangsTest` 6, `UrlResolverTest` 9, `FormatTest` 7, `SuggestionsTest` 10.
- **Release build:** `:app:assembleRelease` succeeded (`app-release.apk`, 11,354,063 bytes).
  Local Gradle builds on this machine were unusually slow (the full build took 48 minutes;
  Kotlin compilation fell back to running without the Kotlin daemon after a timeout) but exited 0.
- **Lint:** `:app:lintRelease` → BUILD SUCCESSFUL, **0 errors, 9 warnings** (all informational:
  `FORCE_DARK_OFF` is an inlined API 29 constant used only behind a `Build.VERSION.SDK_INT`
  check; `enableOnBackInvokedCallback` applies to API 33+ while minSdk is 26; newer
  dependency versions exist; `allowBackup` is deprecated on Android 12+ without
  `dataExtractionRules`; `mipmap-anydpi-v26` is redundant at minSdk 26; one unused colour
  `window_bg_dark`). Lint was the one task that needed a download even though everything else
  built `--offline`: `com.android.tools.lint:lint-gradle:31.7.3` was not in the Gradle cache, so
  the first `--offline` lint run failed fast and the online re-run took 8m 12s.
- **Static APK checks** (`build-tools\34.0.0`):
  - `aapt2 dump badging`: package `com.noxium.browser`, versionCode 1, versionName 0.2.0,
    minSdk 26, targetSdk 35, label `Noxium`, launchable activity
    `com.noxium.browser.MainActivity`, native code for arm64-v8a / armeabi-v7a / x86 / x86_64.
  - `apksigner verify --print-certs`: verifies; signer `CN=Android Debug` (cert SHA-256
    `7319113fbe26c156db389f2483795e66092d5fd8d9d36ed58738711171448aa2` — a local debug key, not
    a release/Play key).
  - `zipalign -c -p 4`: passes. Zip: 120 entries, two dex files (`classes.dex` 30.9 MiB,
    `classes2.dex` 8.0 MiB), 10 bundled `.ttf` fonts, 4 ABIs of `libandroidx.graphics.path.so`.
  - SHA-256 of the local APK: `E8FF6E966E065C2C5CE7102B4F78CD0398CEABA8152632CC7D50DB456FDFDDC3`
    (`dist\Noxium-0.2.0-android.apk`).
- **CI:** `main` and tag `android-v0.2.0` pushed at commit `9227d0f`; GitHub Actions run
  [52339073592](https://github.com/Fabianloax/Noxium/actions/runs/52339073592)
  (`.github/workflows/android.yml`, `ubuntu-latest`, JDK 17 Temurin, Android SDK
  `platforms;android-35` + `build-tools;34.0.0`, `./gradlew --no-daemon :app:assembleRelease
  :app:testDebugUnitTest :app:lintRelease`) → **success** in 4m 33s (Gradle BUILD SUCCESSFUL in
  4m 3s, 77 tasks; lint report written). The workflow created the public release
  [Noxium 0.2.0 (Android)](https://github.com/Fabianloax/Noxium/releases/tag/android-v0.2.0)
  (release id 501168892) with `Noxium-0.2.0-android.apk`: **11,354,063 bytes**, SHA-256
  `6BE5F5BE32F38CD17FEE29DEA4770C2DDC39BC3022FDBFA4EE529011D5EE49A2` (GitHub asset digest), and
  uploaded the Actions artifact `Noxium-android` (10,894,175 bytes).
- **First CI attempt failed** (run 52338740251, commit `a8a1c85`): `android-actions/setup-android@v3`
  runs `sdkmanager tools`, and the legacy `tools` package no longer exists on current runners
  (`Warning: Failed to find package 'tools'`). Commit `9227d0f` dropped that action and calls the
  runner's preinstalled `sdkmanager` directly; the `android-v0.2.0` tag was moved to `9227d0f`.

**Known verification gaps (Android):**
- No emulator, AVD or physical device existed on the development machine, so the app was never
  launched at runtime: WebView rendering, Compose layout on real screen sizes, the soft
  keyboard in the omnibox, `DownloadManager`/`FileProvider`, rotation, back-gesture handling,
  process death and `VIEW` intent delivery are compiled and statically inspected only. Treat
  the APK as a preview until it has been run on a device.
- A debug keystore is generated per machine: the APK built by this local run and the one built
  by GitHub Actions are signed with different debug keys, so one cannot be installed as an
  update over the other (uninstall first). APK SHA-256 therefore differs per build.
- The Android lint/unit-test tasks were the only quality gates available; there are no Compose UI
  tests or instrumented tests in `android\app\src\androidTest`.
