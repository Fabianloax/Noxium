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

Deferred / not done in WebView2:
- Automatic idle-tab hibernation timer (manual hibernate only for now; no memory-pressure signal
  exposed cheaply by WebView2).
- Fluent overlay scrollbars on arbitrary web content (Chromium feature flag, unverified in
  WebView2; local pages already use slim custom scrollbars).
- Chromium-level 13,000-bang catalogue, extension compatibility, native uBlock component.
- Chrome Web Store extensions (Helium's proxy-download auto-install, §5.2) — WebView2 has no
  extension loader; see §5.3 for what is and is not possible.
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

### 5.3 What WebView2 cannot do (stated honestly)
Noxium runs on the Microsoft Edge WebView2 runtime, which exposes no Chrome extension API or
loader: there is no way to install CRX/webstore extensions such as FDM, cookies.txt or Proton
Pass into a WebView2 profile. Noxium therefore does **not** pretend to auto-install extensions.
The onboarding/import flow remains original and functional for what WebView2 can do (import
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
