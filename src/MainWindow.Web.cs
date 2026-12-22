using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Noxium;

// WebView2 lifecycle, per-tab events, the native bridge and the local Noxium pages.
public partial class MainWindow
{
    const string LocalHost = "noxium.local";
    const string NewTabPhysical = "https://noxium.local/newtab.html";
    const string InternalPhysical = "https://noxium.local/internal.html";
    const string SetupPhysical = "https://noxium.local/setup.html";

    readonly HashSet<Tab> _findHooked = new();
    readonly Dictionary<string, string> _internalSection = new();
    readonly Dictionary<string, string> _pendingNav = new();
    readonly Dictionary<string, List<BookmarkSource>> _setupSources = new();
    readonly Dictionary<string, BookmarkSource> _setupFileSource = new();

    FaviconService _favicons = null!;
    ExtensionService _extensions = null!;
    readonly Dictionary<string, List<string>> _faviconLinks = new();
    readonly HashSet<string> _faviconWarmed = new(StringComparer.OrdinalIgnoreCase);
    readonly DispatcherTimer _iconPushTimer = new() { Interval = TimeSpan.FromMilliseconds(220) };

    // ───────────────────────────── environments ─────────────────────────────

    Task<CoreWebView2Environment> GetEnvAsync(string key)
    {
        if (_envTasks.TryGetValue(key, out var task)) return task;
        var folder = Path.Combine(_store.WebDataDir, key);
        Directory.CreateDirectory(folder);
        var opts = new CoreWebView2EnvironmentOptions
        {
            EnableTrackingPrevention = S.TrackingPrevention,
            AreBrowserExtensionsEnabled = true,
        };
        task = CoreWebView2Environment.CreateAsync(null, folder, opts);
        _envTasks[key] = task;
        return task;
    }

    static string PhysicalUrl(string logical)
    {
        if (string.IsNullOrEmpty(logical)) return NewTabPhysical;
        if (logical.StartsWith("noxium://", StringComparison.OrdinalIgnoreCase))
        {
            var sec = logical[9..].Trim('/').ToLowerInvariant();
            if (sec == "setup") return SetupPhysical;
            if (sec == "import") return SetupPhysical + "?mode=import";
            if (sec is not ("history" or "bookmarks" or "downloads" or "extensions")) sec = "history";
            return InternalPhysical + "#" + sec;
        }
        return logical;
    }

    static string LogicalFromPhysical(string? physical)
    {
        var url = physical ?? "";
        if (url.StartsWith(NewTabPhysical, StringComparison.OrdinalIgnoreCase)) return "";
        if (url.StartsWith(SetupPhysical, StringComparison.OrdinalIgnoreCase))
        {
            var q = url.IndexOf('?');
            var query = q >= 0 ? url[(q + 1)..] : "";
            return query.Contains("mode=import", StringComparison.OrdinalIgnoreCase) ? "noxium://import" : "noxium://setup";
        }
        if (url.StartsWith(InternalPhysical, StringComparison.OrdinalIgnoreCase))
        {
            var i = url.IndexOf('#');
            var sec = i >= 0 ? url[(i + 1)..].Trim('/').ToLowerInvariant() : "history";
            if (sec is not ("history" or "bookmarks" or "downloads" or "extensions")) sec = "history";
            return "noxium://" + sec;
        }
        return url;
    }

    static string SectionFromLogical(string logical)
    {
        if (!logical.StartsWith("noxium://", StringComparison.OrdinalIgnoreCase)) return "history";
        var sec = logical[9..].Trim('/').ToLowerInvariant();
        return sec is "bookmarks" or "downloads" or "extensions" or "setup" or "import" ? sec : "history";
    }

    static bool IsLocalPhysical(string? url) =>
        url != null && url.StartsWith("https://" + LocalHost + "/", StringComparison.OrdinalIgnoreCase);

    static bool IsSetupPageSource(string? source)
    {
        if (string.IsNullOrEmpty(source)) return false;
        return Uri.TryCreate(source, UriKind.Absolute, out var u)
            && string.Equals(u.Host, LocalHost, StringComparison.OrdinalIgnoreCase)
            && string.Equals(u.AbsolutePath, "/setup.html", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsSetupLogical(string? logical)
    {
        if (string.IsNullOrEmpty(logical) || !logical.StartsWith("noxium://", StringComparison.OrdinalIgnoreCase)) return false;
        var sec = logical[9..].Trim('/').ToLowerInvariant();
        return sec is "setup" or "import";
    }

    void MarkSetupComplete()
    {
        if (_store.State.SetupComplete) return;
        _store.State.SetupComplete = true;
        _store.SaveState();
    }

    // ───────────────────────────── loading ─────────────────────────────

    async Task EnsureLoadedAsync(Tab tab)
    {
        if (tab.IsDisposed) return;
        if (tab.LoadTask != null) { await tab.LoadTask; return; }
        tab.LoadTask = LoadTabAsync(tab);
        try
        {
            await tab.LoadTask;
        }
        catch
        {
            tab.LoadTask = null;
            throw;
        }
    }

    async Task LoadTabAsync(Tab tab)
    {
        if (tab.Core != null) return;

        var env = await GetEnvAsync(tab.SpaceId);
        if (tab.IsDisposed) return;

        var view = new WebView2
        {
            DefaultBackgroundColor = ToDrawing(ThemeManager.BgColor),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        var host = new Border
        {
            Child = view,
            Background = ThemeManager.Get("Bg"),
            Visibility = Visibility.Collapsed,
        };
        Grid.SetColumn(host, 0);
        Panel.SetZIndex(host, 10);
        WebArea.Children.Add(host);

        tab.View = view;
        tab.Host = host;
        view.ZoomFactorChanged += (_, _) => OnZoomFactorChanged(tab);

        try
        {
            await view.EnsureCoreWebView2Async(env);
        }
        catch
        {
            try { WebArea.Children.Remove(host); } catch { }
            try { view.Dispose(); } catch { }
            tab.View = null;
            tab.Host = null;
            throw;
        }

        if (tab.IsDisposed)
        {
            try { WebArea.Children.Remove(host); } catch { }
            try { view.Dispose(); } catch { }
            tab.View = null;
            tab.Host = null;
            return;
        }

        var core = view.CoreWebView2;
        tab.AttachCore(core);
        tab.IsAsleep = false;
        ConfigureCore(tab, env);

        // Make the space's profile match the installed extension list before the first navigation,
        // so content scripts are active from the very first page load.
        try { await _extensions.SyncProfileAsync(tab.SpaceId, core.Profile); } catch { }
        if (tab.IsDisposed) return;

        var target = PhysicalUrl(tab.Url);
        try { core.Navigate(target); } catch { }
    }

    static System.Drawing.Color ToDrawing(Color c) => System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);

    static string HexOf(Brush b) => b is SolidColorBrush s ? $"#{s.Color.R:X2}{s.Color.G:X2}{s.Color.B:X2}" : "#3551D2";

    void ConfigureCore(Tab tab, CoreWebView2Environment env)
    {
        var core = tab.Core!;
        try
        {
            var st = core.Settings;
            st.AreBrowserAcceleratorKeysEnabled = false;   // shortcuts are handled by Noxium
            st.IsStatusBarEnabled = false;
            st.IsZoomControlEnabled = false;
            st.AreDefaultContextMenusEnabled = true;       // keep the page context menu (copy, save image, inspect)
            st.IsBuiltInErrorPageEnabled = true;
            st.IsPinchZoomEnabled = false;
            st.IsSwipeNavigationEnabled = false;
        }
        catch { }

        try { core.SetVirtualHostNameToFolderMapping(LocalHost, _store.AssetsWebDir, CoreWebView2HostResourceAccessKind.Allow); } catch { }

        try
        {
            core.Profile.PreferredTrackingPreventionLevel = S.TrackingPrevention
                ? CoreWebView2TrackingPreventionLevel.Balanced
                : CoreWebView2TrackingPreventionLevel.None;
        }
        catch { }
        try { core.Profile.PreferredColorScheme = ThemeManager.IsDark ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light; } catch { }

        if (core.Source == null || core.Source == "about:blank") { /* first navigation comes after ConfigureCore */ }

        // bridge script for every document, top frame
        try { _ = core.AddScriptToExecuteOnDocumentCreatedAsync(Bridge.Js); } catch { }
        // loading veil for web documents (second document-created script, isolated from the bridge)
        try { _ = core.AddScriptToExecuteOnDocumentCreatedAsync(PageLoader.Js); } catch { }

        // network layer: ad/tracker blocking + privacy headers
        try
        {
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) => OnWebResourceRequested(tab, e);
        }
        catch { }

        core.NavigationStarting += (_, e) => OnNavStarting(tab, e);
        core.NavigationCompleted += (_, e) => OnNavCompleted(tab, e);
        core.DocumentTitleChanged += (_, _) => OnTitleChanged(tab);
        core.FaviconChanged += (_, _) => _ = LoadFaviconAsync(tab);
        core.IsDocumentPlayingAudioChanged += (_, _) => OnAudioChanged(tab);
        core.IsMutedChanged += (_, _) => OnMutedChanged(tab);
        core.PermissionRequested += (_, e) => OnPermissionRequested(tab, e);
        core.NewWindowRequested += (_, e) => OnNewWindowRequested(tab, e);
        core.DownloadStarting += (_, e) => OnDownloadStarting(tab, e);
        core.WebMessageReceived += (_, e) => OnWebMessage(tab, e);
        core.ProcessFailed += (_, e) => OnProcessFailed(tab, e);
        core.ContainsFullScreenElementChanged += (_, _) => OnFullScreenChanged(tab);

        try
        {
            core.Find.MatchCountChanged += (_, _) => OnFindUpdated(tab);
            core.Find.ActiveMatchIndexChanged += (_, _) => OnFindUpdated(tab);
        }
        catch { }
    }

    // ───────────────────────────── network layer ─────────────────────────────

    void OnWebResourceRequested(Tab tab, CoreWebView2WebResourceRequestedEventArgs e)
    {
        try
        {
            var req = e.Request;
            var uri = req.Uri ?? "";

            if (S.SendGpc)
            {
                try { req.Headers.SetHeader("Sec-GPC", "1"); } catch { }
                try { req.Headers.SetHeader("DNT", "1"); } catch { }
            }

            if (!S.BlockAds) return;
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) return;
            if (u.Scheme != "http" && u.Scheme != "https") return;
            if (u.Host.EndsWith(LocalHost, StringComparison.OrdinalIgnoreCase)) return;

            // A page may add itself to the allow rule via localStorage? Keep it simple:
            // block sub-resources only (documents always load so the user can see where they went).
            if (e.ResourceContext == CoreWebView2WebResourceContext.Document) return;
            if (!Blocklist.IsBlocked(u.Host)) return;

            var core = tab.Core;
            if (core == null) return;
            e.Response = core.Environment.CreateWebResourceResponse(
                new MemoryStream(Array.Empty<byte>(), writable: false),
                403, "Blocked",
                "Content-Type: text/plain\r\nAccess-Control-Allow-Origin: *\r\nCache-Control: no-store");

            tab.Blocked++;
            S.BlockedTotal++;
            if (tab == Active) RefreshShieldBadge();
        }
        catch { /* never let the blocker break navigation */ }
    }

    // ───────────────────────────── navigation events ─────────────────────────────

    void OnNavStarting(Tab tab, CoreWebView2NavigationStartingEventArgs e)
    {
        var core = tab.Core;
        if (core == null) return;
        var url = e.Uri ?? "";

        // strip click-tracking parameters before the request leaves the browser
        if (S.StripTrackingParams && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) && !IsLocalPhysical(url))
        {
            var clean = Blocklist.CleanUrl(url);
            if (!string.Equals(clean, url, StringComparison.Ordinal))
            {
                e.Cancel = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                {
                    if (tab.IsDisposed || tab.Core != core) return;
                    try { core.Navigate(clean); } catch { }
                }));
                return;
            }
        }

        if (!IsLocalPhysical(url))
        {
            if (tab.Blocked != 0) tab.Blocked = 0;
        }

        var logical = LogicalFromPhysical(url);
        bool wasSetupTab = _internalSection.TryGetValue(tab.Id, out var prevSec) && prevSec == "setup";
        tab.Url = logical;
        tab.IsReader = false;
        tab.ReaderActive = false;
        tab.IsLoading = true;
        tab.Progress = 0.03;
        tab.RefreshLocalized();

        // A new document invalidates anything the previous page or navigation claimed about its icon.
        tab.LoadGen++;
        tab.LoadFailed = false;
        _faviconLinks.Remove(tab.Id);
        ApplyHostForNavigation(tab, IsLocalPhysical(url) ? FaviconService.GuestHost : FaviconService.HostKey(url));

        if (logical.StartsWith("noxium://", StringComparison.OrdinalIgnoreCase))
            _internalSection[tab.Id] = SectionFromLogical(logical);
        else
            _internalSection.Remove(tab.Id);

        if (IsSetupLogical(logical))
        {
            _setupSources.Remove(tab.Id);
            _setupFileSource.Remove(tab.Id);
        }
        else if (wasSetupTab)
        {
            // Leaving the first-run welcome page counts as finishing setup, same as skipping it.
            MarkSetupComplete();
        }

        if (tab == Active)
        {
            if (FindBar.Visibility == Visibility.Visible) CloseFind(silent: true);
            RefreshChrome();
        }
        _pendingNav[tab.Id] = url;
    }

    void OnNavCompleted(Tab tab, CoreWebView2NavigationCompletedEventArgs e)
    {
        var core = tab.Core;
        if (core == null) return;

        tab.IsLoading = false;
        try
        {
            tab.CanGoBack = core.CanGoBack;
            tab.CanGoForward = core.CanGoForward;
        }
        catch { }

        var src = core.Source;
        var logical = LogicalFromPhysical(src);
        if (!string.IsNullOrEmpty(logical) || tab.IsNewTab)
            tab.Url = logical;
        tab.RefreshLocalized();
        tab.IsReader = false;
        tab.ReaderActive = false;
        tab.Progress = 0;

        bool failed = !e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled;
        tab.LoadFailed = failed && !tab.IsLocalPage;

        if (tab.IsLocalPage)
        {
            tab.Title = TitleFor(tab, null);
        }
        else
        {
            string? dt = null;
            try { dt = core.DocumentTitle; } catch { }
            tab.Title = TitleFor(tab, dt);
            if (tab.IsWeb) _store.AddHistory(tab.Url, tab.Title, tab.SpaceId);
            _ = LoadFaviconAsync(tab);
            _faviconLinks.TryGetValue(tab.Id, out var links);
            _ = ResolveTabFaviconAsync(tab, links);
        }

        if (failed)
        {
            // Built-in Edge error page is shown; keep the tab title as the host name.
            if (tab.IsNewTab) tab.Title = "New Tab";
        }

        if (tab == Active)
        {
            RefreshChrome();
        }

        if (tab.IsLocalPage) PushLocal(tab);

        if (tab == Active && FindBar.Visibility == Visibility.Visible && !string.IsNullOrEmpty(FindBox.Text))
            _ = StartFindAsync(FindBox.Text, keepSelection: false);
    }

    void OnTitleChanged(Tab tab)
    {
        var core = tab.Core;
        if (core == null) return;
        string? dt = null;
        try { dt = core.DocumentTitle; } catch { }
        var title = TitleFor(tab, dt);
        if (title == tab.Title) return;
        tab.Title = title;
        if (tab.IsWeb) _store.UpdateLatestTitle(tab.Url, title);
        if (tab == Active) RefreshChrome();
        if (Split == tab) UpdatePaneHeaders();
    }

    static string TitleFor(Tab t, string? docTitle)
    {
        if (t.IsNewTab) return "New Tab";
        if (t.IsInternal) return InternalTitle(t.Url);
        var d = (docTitle ?? "").Trim();
        if (string.IsNullOrWhiteSpace(d)) return Tab.PrettyHost(t.Url);
        return d.Length > 180 ? d[..180] : d;
    }

    void OnAudioChanged(Tab tab)
    {
        var core = tab.Core;
        if (core == null) return;
        try
        {
            tab.IsAudible = core.IsDocumentPlayingAudio;
            tab.IsMuted = core.IsMuted;
        }
        catch { }
        RefreshNowPlaying();
    }

    void OnMutedChanged(Tab tab)
    {
        var core = tab.Core;
        if (core == null) return;
        try { tab.IsMuted = core.IsMuted; } catch { }
        RefreshNowPlaying();
        if (tab == Active) RefreshChrome();
    }

    void OnZoomFactorChanged(Tab tab)
    {
        try { if (tab.View != null) tab.Zoom = tab.View.ZoomFactor; } catch { }
        if (tab == Active) RefreshChrome();
    }

    void OnFullScreenChanged(Tab tab)
    {
        // The WebView2 fills the content area; a page's fullscreen element lives inside it.
        // We keep the window chrome so the user is never trapped.
    }

    void OnProcessFailed(Tab tab, CoreWebView2ProcessFailedEventArgs e)
    {
        switch (e.ProcessFailedKind)
        {
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
            case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
            case CoreWebView2ProcessFailedKind.FrameRenderProcessExited:
                try { tab.Core?.Reload(); } catch { }
                ShowToast("A page stopped responding and was reloaded");
                break;
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                ShowToast("The page engine stopped. Close and reopen this tab.", 5000);
                break;
        }
    }

    void OnPermissionRequested(Tab tab, CoreWebView2PermissionRequestedEventArgs e)
    {
        // v0.1 never grants device or notification permissions. Nothing is silently allowed.
        try
        {
            e.State = CoreWebView2PermissionState.Deny;
            e.Handled = true;
            if (e.PermissionKind == CoreWebView2PermissionKind.Notifications && !S.BlockNotifications)
            {
                // Still denied: Noxium has no notification surface yet.
            }
        }
        catch { }
    }

    void OnNewWindowRequested(Tab tab, CoreWebView2NewWindowRequestedEventArgs e)
    {
        try
        {
            var uri = e.Uri ?? "";
            e.Handled = true;
            if (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                _ = CreateNewTabAsync(uri);
            }
        }
        catch { }
    }

    // ───────────────────────────── favicons ─────────────────────────────

    /// <summary>Called at navigation start: make the tab's icon belong to the host it is navigating to,
    /// never the previous site. A cached icon is applied instantly; otherwise the slot is cleared.</summary>
    void ApplyHostForNavigation(Tab tab, string? host)
    {
        if (host == null)
        {
            tab.FaviconHost = null;
            tab.FaviconGen++;
            if (tab.Favicon != null) tab.SetFavicon(null);
            return;
        }
        bool hostChanged = !string.Equals(tab.FaviconHost, host, StringComparison.OrdinalIgnoreCase);
        if (hostChanged)
        {
            tab.FaviconHost = host;
            tab.FaviconGen++;
            _favicons.TryGetHost(host, out var cached, out _);
            tab.SetFavicon(cached);
        }
        else if (tab.Favicon == null && _favicons.TryGetHost(host, out var cached2, out _))
        {
            tab.SetFavicon(cached2);
        }
    }

    /// <summary>Reads the engine's live favicon for the current document, ingests it (highest priority)
    /// and applies it when it still belongs to the tab's current host.</summary>
    async Task LoadFaviconAsync(Tab tab)
    {
        var core = tab.Core;
        if (core == null) return;
        if (!tab.IsWeb) return;
        var host = tab.FaviconHost;
        if (host == null) return;
        var gen = tab.FaviconGen;
        try
        {
            using var stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            if (stream == null) return;
            if (tab.IsDisposed || tab.Core != core || tab.LoadFailed) return;
            string? srcHost = null;
            try { srcHost = FaviconService.HostKey(core.Source); } catch { }
            if (srcHost != null && !string.Equals(srcHost, host, StringComparison.OrdinalIgnoreCase)) return;
            byte[] bytes;
            using (var ms = new MemoryStream()) { await stream.CopyToAsync(ms); bytes = ms.ToArray(); }
            if (bytes.Length == 0) return;
            var img = _favicons.IngestHost(host, bytes);
            if (img == null) return;
            ApplyResolvedFavicon(tab, host, img, gen);
        }
        catch { }
    }

    /// <summary>Asks the favicon service for a host icon (page-declared links → direct → icon service).</summary>
    async Task ResolveTabFaviconAsync(Tab tab, IReadOnlyList<string>? links)
    {
        if (tab.IsDisposed || !tab.IsWeb) return;
        var host = tab.FaviconHost ?? FaviconService.HostKey(tab.Url);
        if (host == null) return;
        var gen = tab.FaviconGen;
        ImageSource? img;
        try { img = await _favicons.GetAsync(tab.Url, links); }
        catch { return; }
        if (img == null) return;
        ApplyResolvedFavicon(tab, host, img, gen);
    }

    void ApplyResolvedFavicon(Tab tab, string host, ImageSource img, int gen)
    {
        if (tab.IsDisposed) return;
        if (!string.Equals(tab.FaviconHost, host, StringComparison.OrdinalIgnoreCase)) return;
        if (tab.FaviconGen != gen) return;
        bool changed = !ReferenceEquals(tab.Favicon, img);
        if (changed) tab.SetFavicon(img);
        UpdatePinIcon(tab);
        ApplyHostIconToUi(host, img);
        if (tab == Active) RefreshChrome();
        if (Split == tab) UpdatePaneHeaders();
    }

    /// <summary>Applies a freshly resolved host icon to everything that shows site icons: open tabs on
    /// that host, pins, bookmarks bar, split headers and the local library/new-tab pages.</summary>
    void ApplyHostIconToUi(string host, ImageSource img)
    {
        if (!S.ShowFavicons) return;
        bool bookmarksChanged = false, pinsChanged = false, activeChanged = false;
        foreach (var b in _store.Bookmarks)
        {
            if (!string.Equals(FaviconService.HostKey(b.Url), host, StringComparison.OrdinalIgnoreCase)) continue;
            var want = S.ShowFavicons ? img : null;
            if (!ReferenceEquals(b.Icon, want)) { b.Icon = want; bookmarksChanged = true; }
        }
        foreach (var sp in _store.Spaces)
        {
            foreach (var p in sp.Pins)
            {
                if (!string.Equals(FaviconService.HostKey(p.Url), host, StringComparison.OrdinalIgnoreCase)) continue;
                if (!ReferenceEquals(p.Icon, img)) { p.Icon = img; pinsChanged = true; }
            }
            foreach (var t in sp.Tabs)
            {
                if (t.IsDisposed) continue;
                if (!string.Equals(t.FaviconHost, host, StringComparison.OrdinalIgnoreCase)) continue;
                if (!ReferenceEquals(t.Favicon, img))
                {
                    t.SetFavicon(img);
                    if (t == Active) activeChanged = true;
                }
            }
        }
        if (bookmarksChanged) RefreshBookmarksBar();
        if (pinsChanged)
        {
            PinList.Items.Refresh();
            SaveStateSoon();
        }
        if (activeChanged) RefreshChrome();
        if (Split != null) UpdatePaneHeaders();
        if (bookmarksChanged || pinsChanged || activeChanged || AnyLocalPageOpen())
        {
            _iconPushTimer.Stop();
            _iconPushTimer.Start();
        }
    }

    bool AnyLocalPageOpen()
    {
        foreach (var sp in _store.Spaces)
            foreach (var t in sp.Tabs)
                if (!t.IsDisposed && t.IsLocalPage && t.Core != null && !IsSetupLogical(t.Url)) return true;
        return false;
    }

    void UpdatePinIcon(Tab tab)
    {
        if (tab.IsDisposed) return;
        var host = tab.FaviconHost ?? FaviconService.HostKey(tab.Url);
        if (host == null) return;
        ImageSource? icon = null;
        if (S.ShowFavicons) _favicons.TryGetHost(host, out icon, out _);
        var pins = _space?.Pins;
        if (pins == null) return;
        bool changed = false, pinsChanged = false;
        foreach (var pin in pins)
        {
            if (icon != null && string.Equals(FaviconService.HostKey(pin.Url), host, StringComparison.OrdinalIgnoreCase)
                && !ReferenceEquals(pin.Icon, icon))
            {
                pin.Icon = icon;
                pinsChanged = true;
            }
            if (string.Equals(pin.Url, tab.Url, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(tab.Title) && tab.Title != "New Tab" && pin.Title != tab.Title)
            {
                pin.Title = tab.Title;
                changed = true;
            }
        }
        if (changed || pinsChanged)
        {
            if (pinsChanged) PinList.Items.Refresh();
            SaveStateSoon();
            _iconPushTimer.Stop();
            _iconPushTimer.Start();
        }
    }

    /// <summary>Re-applies everything icon-related after bulk changes (import, startup, toggle).</summary>
    void SyncCachedIcons()
    {
        foreach (var sp in _store.Spaces)
        {
            foreach (var t in sp.Tabs)
            {
                if (t.IsDisposed) continue;
                t.ShowFavicon = S.ShowFavicons;
                if (!S.ShowFavicons) continue;
                var host = FaviconService.HostKey(t.Url);
                if (host == null) continue;
                if (t.Favicon == null && _favicons.TryGetHost(host, out var img, out _))
                {
                    t.FaviconHost ??= host;
                    t.SetFavicon(img);
                }
            }
            foreach (var p in sp.Pins)
            {
                if (!S.ShowFavicons) { if (p.Icon != null) p.Icon = null; continue; }
                var host = FaviconService.HostKey(p.Url);
                if (host != null && _favicons.TryGetHost(host, out var img, out _) && !ReferenceEquals(p.Icon, img))
                    p.Icon = img;
            }
        }
        foreach (var b in _store.Bookmarks)
        {
            if (!S.ShowFavicons) { b.Icon = null; continue; }
            var host = FaviconService.HostKey(b.Url);
            if (host != null && _favicons.TryGetHost(host, out var img, out _)) b.Icon = img;
        }
    }

    /// <summary>Background warm-up: resolves real icons for saved/restored/visited hosts so pins, the
    /// bookmarks bar, tabs and library pages fill in without opening each site first.</summary>
    async Task WarmIconsAsync()
    {
        var hosts = new List<string>();
        void Want(string? url)
        {
            var h = FaviconService.HostKey(url);
            // Local/IP hosts are resolved from the live page (engine + declared links), never guessed over https.
            if (h != null && FaviconService.IsPublicHost(h) && !hosts.Contains(h, StringComparer.OrdinalIgnoreCase)) hosts.Add(h);
        }
        foreach (var b in _store.Bookmarks) Want(b.Url);
        foreach (var sp in _store.Spaces)
        {
            foreach (var p in sp.Pins) Want(p.Url);
            foreach (var t in sp.Tabs) if (!t.IsDisposed) Want(t.Url);
        }
        for (int i = 0; i < _store.History.Count && hosts.Count < 64; i++) Want(_store.History[i].Url);

        var batch = new List<Task>();
        foreach (var host in hosts)
        {
            if (host == FaviconService.GuestHost) continue;
            if (_favicons.TryGetHost(host, out _, out _) || _favicons.IsRecentMiss(host)) continue;
            if (!_faviconWarmed.Add(host)) continue;
            batch.Add(WarmOneAsync(host));
            if (batch.Count >= 6)
            {
                try { await Task.WhenAll(batch); } catch { }
                batch.Clear();
            }
        }
        if (batch.Count > 0) { try { await Task.WhenAll(batch); } catch { } }
    }

    async Task WarmOneAsync(string host)
    {
        try
        {
            var img = await _favicons.GetForHostAsync(host, "https://" + host);
            if (img != null) ApplyHostIconToUi(host, img);
        }
        catch { }
    }

    // ───────────────────────────── downloads ─────────────────────────────

    void OnDownloadStarting(Tab tab, CoreWebView2DownloadStartingEventArgs e)
    {
        CoreWebView2DownloadOperation op = e.DownloadOperation;
        string suggested = "download";
        try
        {
            var n = Path.GetFileName(op.ResultFilePath);
            if (!string.IsNullOrWhiteSpace(n)) suggested = n;
        }
        catch { }

        string dir = EffectiveDownloadDir();
        try { Directory.CreateDirectory(dir); } catch { }

        string target = UniquePath(Path.Combine(dir, suggested));

        if (S.AskWhereToSave)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save file",
                FileName = suggested,
                InitialDirectory = Directory.Exists(dir) ? dir : null,
                OverwritePrompt = true,
            };
            if (dlg.ShowDialog(this) != true)
            {
                e.Cancel = true;
                return;
            }
            target = dlg.FileName;
        }

        e.Handled = true;
        e.ResultFilePath = target;

        var item = new DownloadItem
        {
            FileName = Path.GetFileName(target),
            FilePath = target,
            Url = op.Uri ?? "",
            TotalBytes = (long)(op.TotalBytesToReceive ?? 0),
            ReceivedBytes = 0,
            State = "inprogress",
            Operation = op,
        };
        _store.Downloads.Insert(0, item);
        _store.SaveDownloads();

        op.BytesReceivedChanged += (_, _) =>
        {
            try
            {
                item.ReceivedBytes = op.BytesReceived;
                if (op.TotalBytesToReceive > 0) item.TotalBytes = (long)(op.TotalBytesToReceive ?? 0);
                item.Bump(nameof(DownloadItem.Fraction));
                item.Bump(nameof(DownloadItem.StatusText));
                item.Bump(nameof(DownloadItem.SizeText));
                PushInternalPages();
            }
            catch { }
        };
        op.StateChanged += (_, _) =>
        {
            try
            {
                switch (op.State)
                {
                    case CoreWebView2DownloadState.Completed:
                        item.State = "completed";
                        item.ReceivedBytes = (long)(op.TotalBytesToReceive ?? 0) > 0 ? (long)(op.TotalBytesToReceive ?? 0) : item.ReceivedBytes;
                        if (!string.IsNullOrWhiteSpace(op.ResultFilePath)) item.FilePath = op.ResultFilePath;
                        item.FileName = Path.GetFileName(item.FilePath);
                        ShowToast($"Downloaded {item.FileName}");
                        break;
                    case CoreWebView2DownloadState.Interrupted:
                        item.State = "interrupted";
                        ShowToast($"Download interrupted: {item.FileName}", 3600);
                        break;
                    default:
                        item.State = "inprogress";
                        break;
                }
                item.Operation = null;
                _store.SaveDownloads();
                item.Bump(string.Empty);
                PushInternalPages();
            }
            catch { }
        };

        ShowToast($"Downloading {item.FileName}…", 1800);
        PushInternalPages();
    }

    string EffectiveDownloadDir()
    {
        if (!string.IsNullOrWhiteSpace(S.DownloadDir)) return S.DownloadDir;
        var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return d;
    }

    static string UniquePath(string path)
    {
        try
        {
            if (!File.Exists(path)) return path;
            var dir = Path.GetDirectoryName(path) ?? "";
            var name = Path.GetFileNameWithoutExtension(path);
            var ext = Path.GetExtension(path);
            for (int i = 1; i < 1000; i++)
            {
                var p = Path.Combine(dir, $"{name} ({i}){ext}");
                if (!File.Exists(p)) return p;
            }
            return Path.Combine(dir, $"{name} ({DateTime.Now:HHmmss}){ext}");
        }
        catch { return path; }
    }

    // ───────────────────────────── native bridge ─────────────────────────────

    static string? JStr(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static bool JBool(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    static double JNum(JsonElement el, string name, double fallback = 0) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : fallback;

    void OnWebMessage(Tab tab, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string json;
        try { json = e.WebMessageAsJson; } catch { return; }
        if (string.IsNullOrEmpty(json)) return;
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(json);
            root = doc.RootElement.Clone();
        }
        catch { return; }
        if (root.ValueKind != JsonValueKind.Object) return;

        var type = JStr(root, "type") ?? "";
        try
        {
            switch (type)
            {
                case "ready":
                    {
                        var page = JStr(root, "page") ?? "";
                        if (page == "newtab") { PushNewTab(tab); }
                        else if (page == "setup") { PushSetup(tab); }
                        else if (page == "internal")
                        {
                            var sec = JStr(root, "section") ?? "history";
                            if (sec is not ("history" or "bookmarks" or "downloads" or "extensions")) sec = "history";
                            _internalSection[tab.Id] = sec;
                            PushInternal(tab, sec);
                        }
                        break;
                    }
                case "setup":
                    if (IsSetupPageSource(e.Source)) HandleSetupMessage(tab, root);
                    break;
                case "section":
                    {
                        var sec = JStr(root, "section") ?? "history";
                        if (sec is not ("history" or "bookmarks" or "downloads" or "extensions")) sec = "history";
                        _internalSection[tab.Id] = sec;
                        PushInternal(tab, sec);
                        break;
                    }
                case "newtab":
                    HandleNewTabMessage(tab, root);
                    break;
                case "internal":
                    if (IsLocalPhysical(e.Source)) HandleInternalMessage(tab, root);
                    break;
                case "glance":
                    {
                        var url = JStr(root, "url");
                        if (!string.IsNullOrWhiteSpace(url)) _ = OpenGlanceAsync(url);
                        break;
                    }
                case "openTab":
                    {
                        var url = JStr(root, "url");
                        if (!string.IsNullOrWhiteSpace(url)) _ = CreateNewTabAsync(url, background: JBool(root, "background"));
                        break;
                    }
                case "key":
                    HandleShortcut(JStr(root, "code") ?? "", JBool(root, "ctrl"), JBool(root, "shift"), JBool(root, "alt"));
                    break;
                case "progress":
                    tab.Progress = Math.Clamp(JNum(root, "v"), 0, 1);
                    break;
                case "faviconLinks":
                    {
                        if (tab.IsDisposed || !tab.IsWeb) break;
                        var hrefs = new List<string>();
                        if (root.TryGetProperty("hrefs", out var arr) && arr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var item in arr.EnumerateArray())
                            {
                                if (hrefs.Count >= 6) break;
                                if (item.ValueKind != JsonValueKind.String) continue;
                                var h = item.GetString() ?? "";
                                if (h.Length == 0 || h.Length > 200_000) continue;
                                if (h.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (h[..Math.Min(60, h.Length)].Contains("svg", StringComparison.OrdinalIgnoreCase)) continue;
                                }
                                else if (!h.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !h.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) continue;
                                if (!hrefs.Contains(h)) hrefs.Add(h);
                            }
                        }
                        if (hrefs.Count > 0)
                        {
                            _faviconLinks[tab.Id] = hrefs;
                            _ = ResolveTabFaviconAsync(tab, hrefs);
                        }
                        break;
                    }
                case "readerExited":
                    tab.IsReader = false;
                    tab.ReaderActive = false;
                    if (tab == Active) RefreshChrome();
                    break;
                case "readerPref":
                    {
                        var step = (int)Math.Clamp(JNum(root, "step"), -4, 8);
                        S.ReaderFontStep = step;
                        S.LastReaderFont = JBool(root, "serif") ? "serif" : "sans";
                        SaveStateSoon();
                        break;
                    }
                case "toast":
                    {
                        var text = JStr(root, "text");
                        if (!string.IsNullOrWhiteSpace(text)) ShowToast(text);
                        break;
                    }
                case "focusAddress":
                    FocusAddress();
                    break;
                case "newTab":
                    _ = CreateNewTabAsync("", focusAddress: true);
                    break;
                case "openInternal":
                    {
                        var sec = JStr(root, "section") ?? "history";
                        _ = NavigateTabAsync(tab, "noxium://" + (sec is "bookmarks" or "downloads" or "extensions" ? sec : "history"));
                        break;
                    }
                case "settings":
                    OpenSettings(JStr(root, "tab") ?? "general");
                    break;
            }
        }
        catch { }
    }

    // ───────────────────────────── local page data ─────────────────────────────

    static string JsonOf(object o) => JsonSerializer.Serialize(o);

    static string FirstLetter(string? title, string? seed)
    {
        var t = (title ?? "").Trim();
        if (t.Length > 0) return t[..1].ToUpperInvariant();
        var h = Tab.PrettyHost(seed ?? "");
        return string.IsNullOrEmpty(h) ? "?" : h[..1].ToUpperInvariant();
    }

    void SendTheme(CoreWebView2 core)
    {
        try
        {
            var tj = ThemeManager.ThemeJson(S);
            var extra = $",\"reduceMotion\":{(S.ReduceMotion ? "true" : "false")},\"showFavicons\":{(S.ShowFavicons ? "true" : "false")}";
            core.PostWebMessageAsJson("{\"type\":\"theme\"," + tj[1..^1] + extra + "}");
        }
        catch { }
    }

    void PushLocal(Tab tab)
    {
        if (tab.Core == null || tab.IsDisposed) return;
        if (tab.IsNewTab) PushNewTab(tab);
        else if (tab.IsInternal)
        {
            var sec = _internalSection.TryGetValue(tab.Id, out var s) ? s : SectionFromLogical(tab.Url);
            if (sec is "setup" or "import") PushSetup(tab);
            else PushInternal(tab, sec);
        }
    }

    // ───────────────────────────── setup / import tab ─────────────────────────────

    void SendSetupJson(Tab tab, object payload)
    {
        try { tab.Core?.PostWebMessageAsJson(JsonOf(payload)); } catch { }
    }

    void PushSetup(Tab tab)
    {
        var core = tab.Core;
        if (core == null || tab.IsDisposed) return;
        SendTheme(core);
        var sec = _internalSection.TryGetValue(tab.Id, out var s) ? s : SectionFromLogical(tab.Url);
        var mode = sec == "import" || string.Equals(tab.Url, "noxium://import", StringComparison.OrdinalIgnoreCase) ? "import" : "setup";
        if (!_setupSources.TryGetValue(tab.Id, out var sources))
        {
            sources = BookmarksImporter.Discover();
            _setupSources[tab.Id] = sources;
        }
        var payload = JsonOf(new
        {
            type = "setup",
            mode,
            sources = sources.Select(x => new { id = x.Id, label = x.Label, count = x.Count }).ToArray(),
        });
        try { core.PostWebMessageAsJson(payload); } catch { }
    }

    void HandleSetupMessage(Tab tab, JsonElement root)
    {
        var action = JStr(root, "action") ?? "";
        switch (action)
        {
            case "pickFile":
                PickSetupFile(tab);
                break;
            case "import":
                _ = ImportSetupAsync(tab, JStr(root, "sourceId") ?? "");
                break;
            case "finish":
                FinishSetup(tab);
                break;
        }
    }

    void PickSetupFile(Tab tab)
    {
        if (tab.IsDisposed) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose a bookmarks file",
            Filter = "Bookmark files (*.html, *.htm, *.json, Bookmarks)|*.html;*.htm;*.json;Bookmarks|HTML bookmarks (*.html, *.htm)|*.html;*.htm|Chromium bookmarks (Bookmarks JSON)|*.json;Bookmarks|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };
        bool? ok;
        try { ok = dlg.ShowDialog(this); } catch { ok = false; }
        if (tab.IsDisposed || tab.Core == null) return;
        if (ok != true)
        {
            SendSetupJson(tab, new { type = "setupFile", ok = false, canceled = true });
            return;
        }
        var path = dlg.FileName;
        try
        {
            var entries = BookmarksImporter.ReadWithKind(path, out var kind);
            if (entries.Count == 0)
            {
                SendSetupJson(tab, new { type = "setupFile", ok = false, error = "No bookmarks Noxium can import were found in that file." });
                return;
            }
            var src = new BookmarkSource
            {
                Id = "file:" + path.ToLowerInvariant(),
                Label = Path.GetFileName(path),
                Path = path,
                Kind = kind,
                Count = entries.Count,
            };
            _setupFileSource[tab.Id] = src;
            SendSetupJson(tab, new { type = "setupFile", ok = true, source = new { id = "file", label = src.Label, count = src.Count } });
        }
        catch (Exception ex)
        {
            SendSetupJson(tab, new { type = "setupFile", ok = false, error = ex.Message });
        }
    }

    static string ImportSummary(int added, int skipped, string from)
    {
        if (added > 0)
            return $"Imported {added:N0} bookmark{(added == 1 ? "" : "s")} from {from}"
                + (skipped > 0 ? $" · {skipped:N0} already saved" : "");
        return $"All {skipped:N0} bookmark{(skipped == 1 ? "" : "s")} from {from} {(skipped == 1 ? "was" : "were")} already saved";
    }

    async Task ImportSetupAsync(Tab tab, string sourceId)
    {
        if (tab.IsDisposed) return;
        BookmarkSource? src = null;
        if (sourceId == "file") _setupFileSource.TryGetValue(tab.Id, out src);
        else if (_setupSources.TryGetValue(tab.Id, out var list)) src = list.FirstOrDefault(s => s.Id == sourceId);
        if (src == null)
        {
            SendSetupJson(tab, new { type = "setupDone", ok = false, message = "That bookmark source is no longer available. Choose it again." });
            return;
        }
        try
        {
            var entries = await Task.Run(() => BookmarksImporter.Read(src.Path, src.Kind));
            if (tab.IsDisposed) return;
            if (entries.Count == 0)
            {
                SendSetupJson(tab, new { type = "setupDone", ok = false, message = "No bookmarks Noxium can import were found in that source." });
                return;
            }
            var (added, skipped) = BookmarksImporter.Import(_store, entries);
            var message = ImportSummary(added, skipped, src.Label);
            MarkSetupComplete();
            RefreshBookmarksBar();
            RefreshIconDependents();
            PushInternalPages();
            RefreshNewTabPages();
            _settingsWindow?.RefreshFromSettings();
            SendSetupJson(tab, new { type = "setupDone", ok = true, added, skipped, message });
        }
        catch (Exception ex)
        {
            if (tab.IsDisposed) return;
            SendSetupJson(tab, new { type = "setupDone", ok = false, message = ex.Message });
        }
    }

    void FinishSetup(Tab tab)
    {
        if (tab.IsDisposed) return;
        MarkSetupComplete();
        if (string.Equals(tab.Url, "noxium://import", StringComparison.OrdinalIgnoreCase))
        {
            _ = CloseTabAsync(tab);
        }
        else
        {
            _ = NavigateTabAsync(tab, "");
            FocusActiveWeb();
        }
    }

    void RefreshIconDependents()
    {
        SyncCachedIcons();
        RefreshBookmarksBar();
        PinList.Items.Refresh();
        UpdatePaneHeaders();
        RefreshLocalPages();
        _ = WarmIconsAsync();
    }

    void PushNewTab(Tab tab)
    {
        var core = tab.Core;
        if (core == null) return;
        SendTheme(core);
        var eng = SearchEngines.Get(S.SearchEngine);
        var pins = _space.Pins.Select(p => new
        {
            id = p.Id,
            title = p.Title,
            url = p.Url,
            domain = p.Domain,
            letter = p.Letter,
            color = HexOf(p.LetterBrush),
            hasIcon = p.Icon != null,
            icon = S.ShowFavicons ? _favicons.TryGetDataUriHost(FaviconService.HostKey(p.Url)) : null,
        }).ToArray();
        var recent = _store.History.Take(6).Select(h => new
        {
            id = h.Id,
            title = string.IsNullOrWhiteSpace(h.Title) ? Tab.PrettyHost(h.Url) : h.Title,
            url = h.Url,
            domain = Tab.PrettyHost(h.Url),
            letter = FirstLetter(h.Title, h.Url),
            color = HexOf(Palette.TileBrush(Tab.PrettyHost(h.Url))),
            when = RelativeTime(h.VisitedAt),
            icon = S.ShowFavicons ? _favicons.TryGetDataUriHost(FaviconService.HostKey(h.Url)) : null,
        }).ToArray();
        var payload = JsonOf(new
        {
            type = "newtab",
            space = _space.Name,
            pins,
            recent,
            engine = new { id = eng.Id, name = eng.Name },
            stats = new { blocked = S.BlockedTotal, bookmarks = _store.Bookmarks.Count, history = _store.History.Count },
            shortcut = "Ctrl+K",
        });
        try { core.PostWebMessageAsJson(payload); } catch { }
    }

    void PushInternal(Tab tab, string section)
    {
        var core = tab.Core;
        if (core == null) return;
        SendTheme(core);
        var payload = BuildInternalJson(section, tab.SpaceId);
        try { core.PostWebMessageAsJson(payload); } catch { }
    }

    string BuildInternalJson(string section, string? spaceId = null)
    {
        if (section == "extensions")
        {
            var sid = spaceId ?? _space.Id;
            var items = _extensions.ListForSpace(sid).Select(e => new
            {
                id = e.Key,
                key = e.Key,
                extId = e.ExtensionId,
                name = e.Name,
                version = e.Version,
                description = e.Description,
                icon = e.Icon,
                enabled = e.Spaces.TryGetValue(sid, out var on) && on,
                optionsUrl = e.OptionsUrl,
                popupUrl = e.PopupUrl,
                source = e.Source,
                storeId = e.StoreId,
                installedAt = e.InstalledAt.ToString("o"),
            }).ToArray();
            return JsonOf(new { type = "internal", section, items, total = items.Length });
        }
        if (section == "bookmarks")
        {
            var items = _store.Bookmarks.OrderByDescending(b => b.AddedAt).Select(b =>
            {
                var host = Tab.PrettyHost(b.Url);
                return new
                {
                    id = b.Id,
                    title = string.IsNullOrWhiteSpace(b.Title) ? host : b.Title,
                    url = b.Url,
                    domain = host,
                    letter = FirstLetter(b.Title, b.Url),
                    color = HexOf(Palette.TileBrush(host)),
                    icon = S.ShowFavicons ? _favicons.TryGetDataUriHost(FaviconService.HostKey(b.Url)) : null,
                    ts = b.AddedAt.ToString("o"),
                };
            }).ToArray();
            return JsonOf(new { type = "internal", section, items, total = items.Length });
        }
        if (section == "downloads")
        {
            var items = _store.Downloads.Select(d => new
            {
                id = d.Id,
                fileName = d.FileName,
                filePath = d.FilePath,
                url = d.Url,
                domain = Tab.PrettyHost(d.Url),
                state = d.State,
                status = d.StatusText,
                size = d.SizeText,
                fraction = d.Fraction,
                isActive = d.IsActive,
                canOpen = d.State == "completed" && !string.IsNullOrWhiteSpace(d.FilePath) && File.Exists(d.FilePath),
                ts = d.StartedAt.ToString("o"),
            }).ToArray();
            return JsonOf(new { type = "internal", section, items, total = items.Length, folder = EffectiveDownloadDir() });
        }
        // history
        var hist = _store.History.Take(600).Select(h =>
        {
            var host = Tab.PrettyHost(h.Url);
            return new
            {
                id = h.Id,
                title = string.IsNullOrWhiteSpace(h.Title) ? host : h.Title,
                url = h.Url,
                domain = host,
                letter = FirstLetter(h.Title, h.Url),
                color = HexOf(Palette.TileBrush(host)),
                icon = S.ShowFavicons ? _favicons.TryGetDataUriHost(FaviconService.HostKey(h.Url)) : null,
                ts = h.VisitedAt.ToString("o"),
            };
        }).ToArray();
        return JsonOf(new { type = "internal", section, items = hist, total = _store.History.Count });
    }

    void RefreshLocalPages()
    {
        foreach (var sp in _store.Spaces)
            foreach (var t in sp.Tabs)
                if (!t.IsDisposed && t.IsLocalPage && t.Core != null && !IsSetupLogical(t.Url)) PushLocal(t);
    }

    void PushInternalPages()
    {
        foreach (var sp in _store.Spaces)
            foreach (var t in sp.Tabs)
                if (!t.IsDisposed && t.IsInternal && t.Core != null && !IsSetupLogical(t.Url))
                {
                    var sec = _internalSection.TryGetValue(t.Id, out var s) ? s : SectionFromLogical(t.Url);
                    PushInternal(t, sec);
                }
    }

    void RefreshNewTabPages()
    {
        foreach (var sp in _store.Spaces)
            foreach (var t in sp.Tabs)
                if (!t.IsDisposed && t.IsNewTab && t.Core != null) PushNewTab(t);
    }

    static string RelativeTime(DateTimeOffset when)
    {
        var now = DateTimeOffset.Now;
        var span = now - when;
        if (span.TotalSeconds < 60) return "just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} min ago";
        if (when.LocalDateTime.Date == now.LocalDateTime.Date) return when.LocalDateTime.ToString("HH:mm");
        if (when.LocalDateTime.Date == now.LocalDateTime.Date.AddDays(-1)) return "yesterday";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays} days ago";
        return when.LocalDateTime.ToString("MMM d");
    }

    // ───────────────────────────── local page actions ─────────────────────────────

    void HandleNewTabMessage(Tab tab, JsonElement root)
    {
        var action = JStr(root, "action") ?? "";
        switch (action)
        {
            case "open":
                {
                    var url = JStr(root, "url");
                    if (!string.IsNullOrWhiteSpace(url)) _ = NavigateTabAsync(tab, ResolveInput(url));
                    break;
                }
            case "search":
                {
                    var q = JStr(root, "q") ?? "";
                    q = q.Trim();
                    if (q.Length == 0) break;
                    _ = NavigateTabAsync(tab, ResolveInput(q));
                    break;
                }
            case "unpin":
                {
                    var id = JStr(root, "id");
                    var pin = _space.Pins.FirstOrDefault(p => p.Id == id);
                    if (pin != null) RemovePin(pin);
                    break;
                }
            case "navigate":
                {
                    var sec = JStr(root, "section") ?? "history";
                    _ = NavigateTabAsync(tab, "noxium://" + (sec is "bookmarks" or "downloads" or "extensions" ? sec : "history"));
                    break;
                }
            case "settings":
                OpenSettings(JStr(root, "tab") ?? "general");
                break;
            case "glance":
                {
                    var url = JStr(root, "url");
                    if (!string.IsNullOrWhiteSpace(url)) _ = OpenGlanceAsync(url);
                    else _ = OpenGlanceAsync("https://noxium.local/internal.html#history");
                    break;
                }
        }
    }

    void HandleInternalMessage(Tab tab, JsonElement root)
    {
        var action = JStr(root, "action") ?? "";
        switch (action)
        {
            case "open":
                {
                    var url = JStr(root, "url") ?? "";
                    if (url.Length == 0) break;
                    if (JBool(root, "newTab")) _ = CreateNewTabAsync(url);
                    else _ = NavigateTabAsync(tab, url);
                    break;
                }
            case "navigate":
                {
                    var sec = JStr(root, "section") ?? "history";
                    _ = NavigateTabAsync(tab, "noxium://" + (sec is "bookmarks" or "downloads" or "extensions" ? sec : "history"));
                    break;
                }
            case "installStore":
                _ = InstallExtensionFromStoreAsync(tab, JStr(root, "input") ?? "");
                break;
            case "installFolder":
                PickExtensionFolder(tab);
                break;
            case "installArchive":
                PickExtensionArchive(tab);
                break;
            case "toggleExtension":
                _ = ToggleExtensionAsync(tab, JStr(root, "id") ?? "", JBool(root, "enabled"));
                break;
            case "removeExtension":
                _ = RemoveExtensionAsync(tab, JStr(root, "id") ?? "");
                break;
            case "openExtensionPage":
                OpenExtensionPage(tab, JStr(root, "url") ?? "");
                break;
            case "deleteHistory":
                {
                    var id = JStr(root, "id");
                    int n = _store.History.RemoveAll(h => h.Id == id);
                    if (n > 0) { _store.SaveHistory(); PushInternalPages(); }
                    break;
                }
            case "clearHistory":
                {
                    _store.History.Clear();
                    _store.SaveHistory();
                    PushInternalPages();
                    RefreshNewTabPages();
                    ShowToast("Browsing history cleared");
                    break;
                }
            case "removeBookmark":
                {
                    var id = JStr(root, "id");
                    int n = _store.Bookmarks.RemoveAll(b => b.Id == id);
                    if (n > 0)
                    {
                        _store.SaveBookmarks();
                        RefreshBookmarksBar();
                        RefreshStarIcon();
                        PushInternalPages();
                        RefreshNewTabPages();
                        ShowToast("Bookmark removed");
                    }
                    break;
                }
            case "removeDownload":
                {
                    var id = JStr(root, "id");
                    var d = _store.Downloads.FirstOrDefault(x => x.Id == id);
                    if (d != null)
                    {
                        if (d.IsActive) { try { d.Operation?.Cancel(); } catch { } }
                        _store.Downloads.Remove(d);
                        _store.SaveDownloads();
                        PushInternalPages();
                    }
                    break;
                }
            case "cancelDownload":
                {
                    var id = JStr(root, "id");
                    var d = _store.Downloads.FirstOrDefault(x => x.Id == id);
                    if (d?.Operation != null) { try { d.Operation.Cancel(); } catch { } }
                    break;
                }
            case "openDownload":
                {
                    var id = JStr(root, "id");
                    var d = _store.Downloads.FirstOrDefault(x => x.Id == id);
                    OpenDownloadFile(d);
                    break;
                }
            case "showDownload":
                {
                    var id = JStr(root, "id");
                    var d = _store.Downloads.FirstOrDefault(x => x.Id == id);
                    if (d != null) RevealInExplorer(d.FilePath);
                    break;
                }
            case "openDownloadsFolder":
                {
                    var dir = EffectiveDownloadDir();
                    try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true }); }
                    catch { ShowToast("Could not open the downloads folder"); }
                    break;
                }
            case "openSettings":
                OpenSettings(JStr(root, "tab") ?? "general");
                break;
        }
    }

    void OpenDownloadFile(DownloadItem? d)
    {
        if (d == null) return;
        if (d.State != "completed") { ShowToast("This download hasn't finished"); return; }
        try
        {
            if (!File.Exists(d.FilePath)) { ShowToast("The file was moved or deleted"); return; }
            Process.Start(new ProcessStartInfo(d.FilePath) { UseShellExecute = true });
        }
        catch { ShowToast("No app is associated with this file type"); }
    }

    void RevealInExplorer(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else
            {
                var dir = Path.GetDirectoryName(path) ?? "";
                if (Directory.Exists(dir)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            }
        }
        catch { }
    }
}
