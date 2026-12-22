using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Noxium;

public partial class MainWindow : Window
{
    readonly Store _store;
    readonly bool _demo;
    readonly string? _startupUrl;
    Settings S => _store.Settings;

    Space _space = null!;
    Tab? Active => _space?.ActiveTab;
    Tab? Split => _space?.SplitTab;

    readonly Dictionary<string, CoreWebView2Environment> _envs = new();
    readonly Dictionary<string, Task<CoreWebView2Environment>> _envTasks = new();
    readonly List<ClosedTab> _closed = new();

    bool _loaded;
    bool _closing;

    // right dock
    bool _notesOpen;
    bool _glanceOpen;
    WebView2? _glanceView;
    CoreWebView2? _glanceCore;

    // tab drag
    Point _dragStart;
    Tab? _dragTab;
    bool _dragging;

    // debounced saves
    readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };

    public MainWindow(Store store, bool demo, string? startupUrl)
    {
        _store = store;
        _demo = demo;
        _startupUrl = startupUrl;
        InitializeComponent();

        _favicons = new FaviconService(_store.DataDir);
        _extensions = new ExtensionService(_store.DataDir);
        _iconPushTimer.Tick += (_, _) =>
        {
            _iconPushTimer.Stop();
            PushInternalPages();
            RefreshNewTabPages();
            UpdatePaneHeaders();
        };

        // Fit to the available work area (values are in device-independent pixels) so the window
        // never opens larger than the display — important on small or high-DPI screens.
        var wa = SystemParameters.WorkArea;
        if (wa.Width > 200 && wa.Height > 200)
        {
            MinWidth = Math.Min(MinWidth, Math.Max(480, wa.Width - 16));
            MinHeight = Math.Min(MinHeight, Math.Max(380, wa.Height - 16));
            Width = Math.Min(Width, wa.Width);
            Height = Math.Min(Height, wa.Height);
            if (_store.State.WindowWidth >= MinWidth && _store.State.WindowWidth <= wa.Width) Width = _store.State.WindowWidth;
            if (_store.State.WindowHeight >= MinHeight && _store.State.WindowHeight <= wa.Height) Height = _store.State.WindowHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = wa.Left + Math.Max(0, (wa.Width - Width) / 2);
            Top = wa.Top + Math.Max(0, (wa.Height - Height) / 2);
        }

        Splitter.DragCompleted += Splitter_DragCompleted;
        Panel.SetZIndex(Splitter, 20);
        // Keep the + button next to the visible tab strip while tabs overflow: the tab scroller grows
        // with its tabs up to the space left by the + button, then scrolls horizontally.
        TopTabsHost.SizeChanged += (_, _) => TopTabsScroll.MaxWidth = Math.Max(120, TopTabsHost.ActualWidth - 46);
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); _store.SaveState(); };

        SetupMenusTimersAndOverlays();

        Loaded += MainWindow_Loaded;
    }

    // ───────────────────────────── startup ─────────────────────────────

    async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_loaded) return;
        _loaded = true;

        if (_store.Spaces.Count == 0) _store.EnsureDefaultSpace();
        _space = _store.Spaces.FirstOrDefault(s => s.Id == _store.State.ActiveSpaceId) ?? _store.Spaces[0];
        _store.State.ActiveSpaceId = _space.Id;

        foreach (var sp in _store.Spaces)
        {
            sp.Tabs ??= new List<Tab>();
            sp.Pins ??= new List<Pin>();
            foreach (var t in sp.Tabs) { t.SpaceId = sp.Id; t.IsAsleep = true; t.IsActive = false; t.IsSplit = false; }
            if (!S.RestoreSession)
            {
                foreach (var old in sp.Tabs) old.IsDisposed = true;
                sp.Tabs.Clear();
                var nt = MakeTab(sp, "");
                sp.Tabs.Add(nt);
                sp.ActiveTab = nt;
                nt.IsActive = true;
                sp.SplitTab = null;
                continue;
            }
            sp.ActiveTab = sp.Tabs.FirstOrDefault(t => t.Id == sp.ActiveTabId) ?? sp.Tabs.FirstOrDefault();
            sp.SplitTab = sp.Tabs.FirstOrDefault(t => t.Id == sp.SplitTabId && t != sp.ActiveTab);
            if (sp.ActiveTab == null)
            {
                sp.ActiveTab = MakeTab(sp, "");
                sp.Tabs.Add(sp.ActiveTab);
                sp.SplitTab = null;
            }
            if (sp.SplitTab != null && sp.Tabs.Count < 2) sp.SplitTab = null;
            sp.ActiveTab.IsActive = true;
            if (sp.SplitTab != null) sp.SplitTab.IsSplit = true;
        }

        // Reset split on the startup space if the partner is missing.
        if (_space.SplitTab != null && _space.SplitTab == _space.ActiveTab) _space.SplitTab = null;

        // Brand-new profile: open the welcome/import page as the first tab (in-tab, never a modal).
        var showWelcome = _store.ShouldShowFirstRun && !_demo && string.IsNullOrWhiteSpace(_startupUrl);
        if (showWelcome)
        {
            foreach (var old in _space.Tabs) old.IsDisposed = true;
            _space.Tabs.Clear();
            _space.SplitTab = null;
            var welcome = MakeTab(_space, "noxium://setup");
            welcome.Title = InternalTitle(welcome.Url);
            _space.Tabs.Add(welcome);
            _space.ActiveTab = welcome;
            welcome.IsActive = true;
            _internalSection[welcome.Id] = "setup";
        }

        if (!string.IsNullOrWhiteSpace(_startupUrl) && Active != null)
        {
            var url = ResolveInput(_startupUrl);
            var t = Active;
            t.Url = url;
            t.Title = t.IsNewTab ? "New Tab" : (t.IsInternal ? InternalTitle(url) : Tab.PrettyHost(url));
            t.RefreshLocalized();
        }

        ResetSpaceRail();
        ApplyChromeLayout();
        ResetTabLists();
        SyncCachedIcons();
        RefreshBookmarksBar();
        RefreshChrome();

        StartBackgroundTimers();

        try
        {
            if (Active != null) await EnsureLoadedAsync(Active);
            if (Split != null) await EnsureLoadedAsync(Split);
        }
        catch (Exception ex)
        {
            ShowFatalWebViewError(ex);
        }

        SyncWebLayout();
        RefreshChrome();
        ResetTabLists();
        SaveStateSoon();

        // Start with focus on the page, not the omnibox: a fresh New Tab shows the quiet grey search pill
        // with its placeholder, the way Helium's resting chrome looks.
        FocusActiveWeb();
        RefreshChrome();

        if (!S.LazyRestore && S.RestoreSession) _ = PreloadRestoredTabsAsync();
        _ = WarmIconsAsync();
    }

    void ShowFatalWebViewError(Exception ex)
    {
        ShowToast("Could not start the page engine. Microsoft Edge WebView2 Runtime is required. " + ex.Message, 6000);
    }

    Tab MakeTab(Space sp, string url)
    {
        var t = new Tab { SpaceId = sp.Id, Url = url ?? "", ShowFavicon = S.ShowFavicons };
        if (!string.IsNullOrEmpty(t.Url))
        {
            t.Title = t.IsInternal ? InternalTitle(t.Url) : (t.IsNewTab ? "New Tab" : Tab.PrettyHost(t.Url));
        }
        return t;
    }

    void TopTabsScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (TopTabsScroll.ScrollableWidth <= 0) return;
        TopTabsScroll.ScrollToHorizontalOffset(Math.Clamp(TopTabsScroll.HorizontalOffset - e.Delta, 0, TopTabsScroll.ScrollableWidth));
        e.Handled = true;
    }

    static string InternalTitle(string logical) => logical.ToLowerInvariant() switch
    {
        "noxium://history" => "History",
        "noxium://bookmarks" => "Bookmarks",
        "noxium://downloads" => "Downloads",
        "noxium://extensions" => "Extensions",
        "noxium://setup" => "Welcome",
        "noxium://import" => "Import bookmarks",
        _ => "Noxium"
    };

    // ───────────────────────────── window chrome ─────────────────────────────

    void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (e.ClickCount == 2) { ToggleMaximize(); return; }
        if (WindowState == WindowState.Maximized) return;
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { /* ignore drag interruptions */ }
        }
    }

    void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void BtnMax_Click(object sender, RoutedEventArgs e) => ToggleMaximize();
    void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    void Window_StateChanged(object? sender, EventArgs e)
    {
        if (MaxIcon == null) return;
        bool max = WindowState == WindowState.Maximized;
        MaxIcon.Glyph = max ? "Copy" : "Square";
        BtnMax.ToolTip = max ? "Restore" : "Maximize";
        if (MaxIconTop != null)
        {
            MaxIconTop.Glyph = max ? "Copy" : "Square";
            BtnMaxTop.ToolTip = max ? "Restore" : "Maximize";
        }
    }

    // ───────────────────────────── space rail ─────────────────────────────

    void ResetSpaceRail()
    {
        foreach (var sp in _store.Spaces) sp.IsActive = sp == _space;
        SpaceList.ItemsSource = null;
        SpaceList.ItemsSource = _store.Spaces;
    }

    void SpaceBtn_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (sender is FrameworkElement fe && fe.DataContext is Space sp)
        {
            _ = SwitchSpaceAsync(sp);
            e.Handled = true;
        }
    }

    void SpaceBtn_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not Space sp) return;
        var cm = new ContextMenu { PlacementTarget = fe, Placement = PlacementMode.MousePoint };
        cm.Items.Add(MakeMenuItem("Open space", null, (_, _) => _ = SwitchSpaceAsync(sp)));
        cm.Items.Add(MakeMenuItem("Edit space…", "SquarePen", (_, _) => EditSpace(sp)));
        cm.Items.Add(new Separator());
        cm.Items.Add(MakeMenuItem("New space…", "Plus", (_, _) => CreateSpaceDialog()));
        var del = MakeMenuItem("Delete space", "Trash2", (_, _) => _ = DeleteSpaceAsync(sp));
        del.IsEnabled = _store.Spaces.Count > 1;
        cm.Items.Add(del);
        cm.IsOpen = true;
        e.Handled = true;
    }

    void BtnAddSpace_Click(object sender, RoutedEventArgs e) => CreateSpaceDialog();

    async Task SwitchSpaceAsync(Space sp)
    {
        if (sp == _space) { FocusActiveWeb(); return; }
        CloseRightPanel();
        if (Active != null) Active.IsActive = false;
        if (Split != null) { Split.IsSplit = false; sp.SplitTab = null; }
        _space = sp;
        _store.State.ActiveSpaceId = sp.Id;

        if (sp.ActiveTab == null)
        {
            sp.ActiveTab = sp.Tabs.FirstOrDefault() ?? MakeTab(sp, "");
            if (!sp.Tabs.Contains(sp.ActiveTab)) sp.Tabs.Add(sp.ActiveTab);
        }
        if (sp.SplitTab == sp.ActiveTab) sp.SplitTab = null;
        sp.ActiveTab.IsActive = true;
        if (sp.SplitTab != null) sp.SplitTab.IsSplit = true;

        ResetSpaceRail();
        ApplyChromeLayout();
        ResetTabLists();
        RefreshChrome();

        try
        {
            await EnsureLoadedAsync(sp.ActiveTab);
            if (sp.SplitTab != null) await EnsureLoadedAsync(sp.SplitTab);
        }
        catch (Exception ex) { ShowFatalWebViewError(ex); }

        SyncWebLayout();
        RefreshChrome();
        ResetTabLists();
        UpdateNotesForActive(true);
        FocusActiveWeb();
        SaveStateSoon();
    }

    // ───────────────────────────── layout ─────────────────────────────

    void ApplyChromeLayout()
    {
        bool top = S.TabsPosition == "top";
        bool compact = !top && S.SidebarCompact;

        // Top mode: one clean strip carries the logo, tabs and window buttons; no rail, no sidebar, no title row.
        TopTabsBar.Visibility = top ? Visibility.Visible : Visibility.Collapsed;
        TitleBar.Visibility = top ? Visibility.Collapsed : Visibility.Visible;
        TitleRowDef.Height = top ? new GridLength(0) : new GridLength(34);
        RailBorder.Visibility = top ? Visibility.Collapsed : Visibility.Visible;
        SidebarBorder.Visibility = top ? Visibility.Collapsed : Visibility.Visible;
        SidebarCol.Width = top ? new GridLength(0) : new GridLength(compact ? 60 : 248);
        RailCol.Width = top ? new GridLength(0) : new GridLength(54);

        bool canCompact = !top;
        BtnFold.IsEnabled = canCompact;

        // sidebar header
        HeaderTitlePanel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        HeaderGrid.Margin = compact ? new Thickness(4, 4, 4, 4) : new Thickness(12, 6, 8, 4);
        HeaderButtons.HorizontalAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        FoldIcon.Glyph = compact ? "PanelLeftOpen" : "PanelLeftClose";
        BtnFold.ToolTip = compact ? "Expand sidebar  (Ctrl+Shift+S)" : "Fold sidebar  (Ctrl+Shift+S)";

        // pins
        PinsSection.Margin = compact ? new Thickness(4, 0, 4, 4) : new Thickness(12, 0, 8, 4);
        PinList.HorizontalAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        PinList.ItemTemplate = (DataTemplate)FindResource(compact ? "PinTemplateCompact" : "PinTemplate");

        // tabs
        TabList.HorizontalAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        TabList.ItemTemplate = (DataTemplate)FindResource(compact ? "TabTemplateCompact" : "TabTemplate");
        TopTabList.ItemTemplate = (DataTemplate)FindResource("TabTemplateTop");
        TabsScroll.Padding = compact ? new Thickness(0, 2, 0, 8) : new Thickness(0, 2, 0, 8);

        // now playing
        NowPlayingText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        NowPlaying.Margin = compact ? new Thickness(9, 0, 9, 6) : new Thickness(10, 0, 10, 6);
        NowPlaying.Padding = compact ? new Thickness(5, 5, 5, 5) : new Thickness(9, 6, 6, 6);

        // footer
        FooterLeft.Orientation = compact ? Orientation.Vertical : Orientation.Horizontal;
        if (compact)
        {
            Grid.SetRow(BtnSettings, 1);
            Grid.SetColumn(BtnSettings, 0);
            BtnSettings.HorizontalAlignment = HorizontalAlignment.Left;
            FooterGrid.Margin = new Thickness(14, 2, 5, 10);
        }
        else
        {
            Grid.SetRow(BtnSettings, 0);
            Grid.SetColumn(BtnSettings, 1);
            BtnSettings.HorizontalAlignment = HorizontalAlignment.Right;
            FooterGrid.Margin = new Thickness(10, 2, 12, 10);
        }

        // bookmarks bar
        BookmarksBar.Visibility = S.ShowBookmarksBar ? Visibility.Visible : Visibility.Collapsed;
    }

    void ResetTabLists()
    {
        if (_space == null) return;
        TabList.ItemsSource = null;
        TopTabList.ItemsSource = null;
        PinList.ItemsSource = null;

        TabList.ItemsSource = _space.Tabs;
        TopTabList.ItemsSource = _space.Tabs;
        PinList.ItemsSource = _space.Pins;

        SpaceNameText.Text = _space.Name;
        TabCountText.Text = _space.Tabs.Count.ToString();
    }

    void SyncWebLayout()
    {
        var act = Active;
        if (act == null) return;
        var spl = Split;
        if (spl == act) spl = null;
        bool hasSplit = spl != null;

        foreach (var sp in _store.Spaces)
        {
            foreach (var t in sp.Tabs)
            {
                if (t.Host == null) continue;
                bool isA = sp == _space && t == act;
                bool isS = sp == _space && hasSplit && t == spl;
                t.Host.Visibility = (isA || isS) ? Visibility.Visible : Visibility.Collapsed;
                Grid.SetColumn(t.Host, isA ? 0 : 2);
            }
        }

        if (!hasSplit)
        {
            WebCol0.Width = new GridLength(1, GridUnitType.Star);
            SplitCol.Width = new GridLength(0);
            WebCol1.Width = new GridLength(0);
            Splitter.Visibility = Visibility.Collapsed;
            PaneHeaders.Visibility = Visibility.Collapsed;
            PaneHeaderRow.Height = new GridLength(0);
            BtnSplit.Background = Brushes.Transparent;
            BtnSplit.ClearValue(ForegroundProperty);
            BtnSplit.ToolTip = "Split view  (Alt+Shift+N)";
            BtnSplit.Visibility = Visibility.Collapsed;
        }
        else
        {
            BtnSplit.Visibility = Visibility.Visible;
            double r = Math.Clamp(_store.State.SplitRatio, 0.22, 0.78);
            _store.State.SplitRatio = r;
            WebCol0.Width = new GridLength(r, GridUnitType.Star);
            SplitCol.Width = new GridLength(7);
            WebCol1.Width = new GridLength(1 - r, GridUnitType.Star);
            Splitter.Visibility = Visibility.Visible;
            PaneHeaders.Visibility = Visibility.Visible;
            PaneHeaderRow.Height = GridLength.Auto;
            BtnSplit.Background = ThemeManager.Get("AccentSoft");
            BtnSplit.Foreground = ThemeManager.Get("Accent");
            BtnSplit.ToolTip = "Close split view  (Alt+Shift+N)";
            UpdatePaneHeaders();
        }
    }

    void UpdatePaneHeaders()
    {
        var a = Active;
        var s = Split;
        if (a == null || s == null) return;
        SetPaneIcon(Pane0Letter, Pane0Fav, a);
        Pane0Title.Text = a.Title;
        SetPaneIcon(Pane1Letter, Pane1Fav, s);
        Pane1Title.Text = s.Title;

        double r = Math.Clamp(_store.State.SplitRatio, 0.22, 0.78);
        HdrCol0.Width = new GridLength(r, GridUnitType.Star);
        HdrCol1.Width = new GridLength(1 - r, GridUnitType.Star);
        PaneHeader0.Background = ThemeManager.Get("Panel");
        PaneHeader0.CornerRadius = new CornerRadius(0, 0, 8, 0);
        PaneHeader1.Background = ThemeManager.Get("Bg");
        PaneHeader1.CornerRadius = new CornerRadius(0, 0, 0, 8);
    }

    void SetPaneIcon(TextBlock letterTb, Image fav, Tab t)
    {
        letterTb.Text = t.Letter;
        if (letterTb.Parent is Border fallback)
        {
            fallback.Background = t.LetterBrush;
            bool show = t.HasFavicon;
            fallback.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            fav.Source = show ? t.Favicon : null;
            fav.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    void Splitter_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        double w0 = WebCol0.ActualWidth, w1 = WebCol1.ActualWidth;
        if (w0 + w1 > 120)
            _store.State.SplitRatio = Math.Clamp(w0 / (w0 + w1), 0.22, 0.78);
        SyncWebLayout();
        SaveStateSoon();
    }

    // ───────────────────────────── chrome refresh ─────────────────────────────

    void RefreshChrome()
    {
        var a = Active;
        if (a == null) return;

        TitleSub.Text = a.IsNewTab ? "" : a.Title;
        Title = (a.IsNewTab || string.IsNullOrWhiteSpace(a.Title)) ? "Noxium" : a.Title + " — Noxium";

        bool focused = AddressBox.IsKeyboardFocusWithin;
        if (!focused)
        {
            AddressBox.Text = a.IsNewTab ? "" : a.Url;
        }
        AddressPlaceholder.Text = "Search " + SearchEngines.Get(S.SearchEngine).Name + " or type a URL";
        AddressPlaceholder.Visibility = (string.IsNullOrEmpty(AddressBox.Text) && !focused) ? Visibility.Visible : Visibility.Collapsed;

        bool web = a.IsWeb;
        bool https = a.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        bool showFav = web && a.HasFavicon && !focused;
        SiteFavicon.Source = showFav ? a.Favicon : null;
        SiteFavicon.Visibility = showFav ? Visibility.Visible : Visibility.Collapsed;
        SiteLockIcon.Visibility = showFav ? Visibility.Collapsed : Visibility.Visible;
        SiteLockIcon.Glyph = https ? "Lock" : (web ? "Globe" : (a.IsNewTab ? "Search" : "Sparkles"));
        SiteLockIcon.Stroke = ThemeManager.Get("Muted");

        BtnBack.IsEnabled = a.CanGoBack;
        BtnForward.IsEnabled = a.CanGoForward;
        ReloadIcon.Glyph = a.IsLoading ? "X" : "RotateCw";
        BtnReload.ToolTip = a.IsLoading ? "Stop loading  (Esc)" : "Reload  (Ctrl+R / F5)";

        BtnReader.Visibility = (a.CanRead || a.IsReader) ? Visibility.Visible : Visibility.Collapsed;
        if (a.IsReader)
        {
            BtnReader.Background = ThemeManager.Get("AccentSoft");
            BtnReader.Foreground = ThemeManager.Get("Accent");
            BtnReader.ToolTip = "Exit reading mode  (Ctrl+Shift+R)";
        }
        else
        {
            BtnReader.Background = Brushes.Transparent;
            BtnReader.ClearValue(ForegroundProperty);
            BtnReader.ToolTip = "Reading mode  (Ctrl+Shift+R)";
        }

        BtnStar.IsEnabled = web;
        BtnStar.Visibility = a.IsWeb ? Visibility.Visible : Visibility.Collapsed;
        RefreshStarIcon();

        bool blocked = a.HasBlocked;
        ShieldBadge.Visibility = blocked ? Visibility.Visible : Visibility.Collapsed;
        ShieldCount.Text = blocked ? a.Blocked.ToString() : "0";
        ShieldIcon.Stroke = blocked ? ThemeManager.Get("Accent") : ThemeManager.Get("Muted");

        bool zoomed = Math.Abs(a.Zoom - 1) > 0.001;
        ZoomBadge.Visibility = zoomed ? Visibility.Visible : Visibility.Collapsed;
        ZoomText.Text = a.ZoomLabel;

        TabCountText.Text = _space.Tabs.Count.ToString();
        SpaceNameText.Text = _space.Name;

        NotesSiteText.Text = NotesKeyFor(a);

        if (Split != null) UpdatePaneHeaders();

        // keep the palette hints in sync
        TopTabList.Items.Refresh();
        TabList.Items.Refresh();
    }

    void RefreshStarIcon()
    {
        var a = Active;
        bool on = a != null && a.IsWeb && _store.IsBookmarked(a.Url);
        if (on)
        {
            StarIcon.Fill = ThemeManager.Get("Accent");
            StarIcon.Stroke = null;
        }
        else
        {
            StarIcon.Fill = null;
            StarIcon.Stroke = null;
        }
        BtnStar.ToolTip = on ? "Remove bookmark  (Ctrl+D)" : "Bookmark this page  (Ctrl+D)";
    }

    void RefreshBookmarksBar()
    {
        BookmarksBarList.ItemsSource = null;
        BookmarksBarList.ItemsSource = _store.Bookmarks;
    }

    void BookmarkBarBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Bookmark b)
            _ = NavigateActiveInputAsync(b.Url);
    }

    // ───────────────────────────── tab lifecycle ─────────────────────────────

    async Task<Tab> CreateNewTabAsync(string url = "", bool background = false, bool activate = true, bool focusAddress = false)
    {
        var t = MakeTab(_space, url);
        int idx = Active != null ? _space.Tabs.IndexOf(Active) : -1;
        if (idx >= 0) _space.Tabs.Insert(idx + 1, t); else _space.Tabs.Add(t);

        if (background || !activate)
        {
            ResetTabLists();
            RefreshChrome();
            SaveStateSoon();
            return t;
        }

        // A new foreground tab exits split view so the new tab gets the full pane.
        if (Split != null) { Split.IsSplit = false; _space.SplitTab = null; }
        if (Active != null) Active.IsActive = false;
        _space.ActiveTab = t;
        t.IsActive = true;

        try { await EnsureLoadedAsync(t); } catch (Exception ex) { ShowFatalWebViewError(ex); }
        SyncWebLayout();
        ResetTabLists();
        RefreshChrome();
        UpdateNotesForActive(true);
        SaveStateSoon();

        if (focusAddress && t.IsNewTab) { AddressBox.Focus(); AddressBox.SelectAll(); }
        else FocusActiveWeb();
        return t;
    }

    async Task ActivateTabAsync(Tab tab, bool exitSplit = true, bool focusWeb = true)
    {
        if (tab.IsDisposed) return;

        if (exitSplit && Split != null)
        {
            if (Split != tab) Split.IsSplit = false;
            _space.SplitTab = null;
        }
        if (Active != tab)
        {
            if (Active != null) Active.IsActive = false;
            _space.ActiveTab = tab;
            tab.IsActive = true;
        }

        try { await EnsureLoadedAsync(tab); } catch (Exception ex) { ShowFatalWebViewError(ex); }

        if (FindBar.Visibility == Visibility.Visible) CloseFind();
        SyncWebLayout();
        ResetTabLists();
        RefreshChrome();
        UpdateNotesForActive();
        if (focusWeb) FocusActiveWeb();
        SaveStateSoon();
    }

    async Task SwapPanesAsync()
    {
        var a = Active; var s = Split;
        if (a == null || s == null) return;
        CloseFind();
        a.IsActive = false; s.IsSplit = false;
        _space.ActiveTab = s; s.IsActive = true;
        _space.SplitTab = a; a.IsSplit = true;
        try { await EnsureLoadedAsync(s); } catch (Exception ex) { ShowFatalWebViewError(ex); }
        SyncWebLayout();
        ResetTabLists();
        RefreshChrome();
        UpdateNotesForActive();
        SaveStateSoon();
    }

    async Task CloseTabAsync(Tab tab)
    {
        if (tab.IsDisposed) return;
        var tabs = _space.Tabs;
        int idx = tabs.IndexOf(tab);
        if (idx < 0) return;

        if (IsSetupLogical(tab.Url)) MarkSetupComplete();

        if (tabs.Count == 1)
        {
            // Never leave the window empty: replace the last tab with a fresh New Tab.
            _closed.Add(new ClosedTab { SpaceId = _space.Id, Url = tab.Url, Title = tab.Title, Index = 0 });
            if (_closed.Count > 30) _closed.RemoveAt(0);
            DisposeTab(tab);
            tabs.Clear();
            var nt = MakeTab(_space, "");
            tabs.Add(nt);
            _space.ActiveTab = nt; nt.IsActive = true; _space.SplitTab = null;
            try { await EnsureLoadedAsync(nt); } catch (Exception ex) { ShowFatalWebViewError(ex); }
            SyncWebLayout(); ResetTabLists(); RefreshChrome(); UpdateNotesForActive(true);
            AddressBox.Focus(); AddressBox.SelectAll();
            SaveStateSoon();
            return;
        }

        _closed.Add(new ClosedTab { SpaceId = _space.Id, Url = tab.Url, Title = tab.Title, Index = idx });
        if (_closed.Count > 30) _closed.RemoveAt(0);

        bool wasActive = tab == Active;
        bool wasSplit = tab == Split;
        if (FindBar.Visibility == Visibility.Visible) CloseFind();

        if (wasSplit) { tab.IsSplit = false; _space.SplitTab = null; }

        Tab? nextActive = null;
        if (wasActive)
        {
            // if closing the active tab while a split partner exists, promote the partner
            if (Split != null) { nextActive = Split; _space.SplitTab = null; }
            else nextActive = tabs[idx + 1 <= tabs.Count - 1 ? idx + 1 : idx - 1];
        }

        DisposeTab(tab);
        tabs.Remove(tab);

        if (wasActive && nextActive != null)
        {
            if (Active != null) Active.IsActive = false;
            _space.ActiveTab = nextActive;
            nextActive.IsActive = true;
        }

        try { if (nextActive != null) await EnsureLoadedAsync(nextActive); } catch (Exception ex) { ShowFatalWebViewError(ex); }
        SyncWebLayout();
        ResetTabLists();
        RefreshChrome();
        UpdateNotesForActive();
        if (wasActive) FocusActiveWeb();
        SaveStateSoon();
    }

    void DisposeTab(Tab tab)
    {
        tab.IsDisposed = true;
        _setupSources.Remove(tab.Id);
        _setupFileSource.Remove(tab.Id);
        _internalSection.Remove(tab.Id);
        _faviconLinks.Remove(tab.Id);
        try
        {
            if (tab.Core != null && _findHooked.Remove(tab)) { /* event handlers die with the core */ }
            if (tab.Host != null) WebArea.Children.Remove(tab.Host);
            if (tab.View != null)
            {
                tab.View.Dispose();
            }
        }
        catch { }
        tab.Host = null;
        tab.View = null;
        tab.DetachCore();
        tab.IsAsleep = true;
    }

    /// <summary>Sleeps a background tab: frees its WebView2 while keeping the tab row, URL and title.
    /// Activating it later reloads the page through EnsureLoadedAsync at the saved address.</summary>
    void HibernateTab(Tab tab)
    {
        if (tab.IsDisposed || tab == Active || tab == Split) return;
        if (tab.Core == null && tab.View == null) return;
        try
        {
            if (tab.Core != null) _findHooked.Remove(tab);
            if (tab.Host != null) WebArea.Children.Remove(tab.Host);
            tab.View?.Dispose();
        }
        catch { }
        tab.Host = null;
        tab.View = null;
        tab.DetachCore();
        tab.LoadTask = null;
        tab.IsAsleep = true;
        RefreshChrome();
        SaveStateSoon();
    }

    async Task ReopenClosedTabAsync()
    {
        if (_closed.Count == 0) { ShowToast("No recently closed tabs"); return; }
        var c = _closed[^1];
        _closed.RemoveAt(_closed.Count - 1);
        var sp = _store.Spaces.FirstOrDefault(s => s.Id == c.SpaceId) ?? _space;
        if (sp != _space)
        {
            await SwitchSpaceAsync(sp);
            var t2 = MakeTab(sp, c.Url);
            int ix = Math.Clamp(c.Index, 0, sp.Tabs.Count);
            sp.Tabs.Insert(ix, t2);
            await ActivateTabAsync(t2, exitSplit: true);
            return;
        }
        var t = MakeTab(_space, c.Url);
        int index = Math.Clamp(c.Index, 0, _space.Tabs.Count);
        _space.Tabs.Insert(index, t);
        await ActivateTabAsync(t, exitSplit: true);
    }

    // ───────────────────────────── tab strip events ─────────────────────────────

    void Tab_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Tab t) t.IsHover = true;
    }

    void Tab_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Tab t) t.IsHover = false;
    }

    void Tab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not Tab t) return;
        if (e.ChangedButton == MouseButton.Middle)
        {
            e.Handled = true;
            _ = CloseTabAsync(t);
        }
        else if (e.ChangedButton == MouseButton.Left)
        {
            _dragStart = e.GetPosition(this);
            _dragTab = t;
            _dragging = false;
        }
    }

    void Tab_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (sender is not FrameworkElement fe || fe.DataContext is not Tab t) return;
        if (FindVisualParent<Button>(e.OriginalSource as DependencyObject) != null) return;
        _ = ActivateTabAsync(t, exitSplit: true, focusWeb: true);
    }

    static T? FindVisualParent<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    void Tab_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragTab == null) return;
        if (sender is not FrameworkElement fe) return;
        var pos = e.GetPosition(this);
        if (!_dragging && (Math.Abs(pos.X - _dragStart.X) > 6 || Math.Abs(pos.Y - _dragStart.Y) > 6)) _dragging = true;
        if (_dragging)
        {
            _dragging = false;
            var id = _dragTab.Id;
            _dragTab = null;
            try
            {
                DragDrop.DoDragDrop(fe, new DataObject("NoxiumTab", id), DragDropEffects.Move);
            }
            catch { }
        }
    }

    void Tab_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent("NoxiumTab") ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    void Tab_Drop(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Tab target && e.Data.GetData("NoxiumTab") is string srcId)
        {
            var src = _space.Tabs.FirstOrDefault(t => t.Id == srcId);
            if (src != null && src != target)
            {
                bool horizontal = S.TabsPosition == "top";
                var p = e.GetPosition(fe);
                bool after = horizontal ? p.X > fe.ActualWidth / 2 : p.Y > fe.ActualHeight / 2;
                _space.Tabs.Remove(src);
                int idx = _space.Tabs.IndexOf(target);
                _space.Tabs.Insert(after ? idx + 1 : idx, src);
                ResetTabLists();
                SaveStateSoon();
            }
        }
        e.Handled = true;
    }

    async void TabCloseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Tab t)
        {
            e.Handled = true;
            await CloseTabAsync(t);
        }
    }

    void TabMuteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Tab t)
        {
            e.Handled = true;
            ToggleMute(t);
        }
    }

    void ToggleMute(Tab t)
    {
        if (t.Core == null) return;
        try
        {
            t.Core.IsMuted = !t.Core.IsMuted;
            t.IsMuted = t.Core.IsMuted;
        }
        catch { }
        RefreshNowPlaying();
        RefreshChrome();
    }

    void Tab_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not Tab t) return;
        var cm = new ContextMenu { PlacementTarget = fe, Placement = PlacementMode.MousePoint };
        cm.Items.Add(MakeMenuItem("New tab to the right", "Plus", async (_, _) =>
        {
            int i = _space.Tabs.IndexOf(t);
            var nt = await CreateNewTabAsync("", background: true, activate: false);
            _space.Tabs.Remove(nt);
            _space.Tabs.Insert(Math.Clamp(i + 1, 0, _space.Tabs.Count), nt);
            ResetTabLists();
            await ActivateTabAsync(nt, exitSplit: true);
            AddressBox.Focus();
        }));
        cm.Items.Add(MakeMenuItem("Reload", "RotateCw", (_, _) => { if (t.Core != null) t.Core.Reload(); }));
        cm.Items.Add(MakeMenuItem("Duplicate", "Copy", async (_, _) =>
        {
            var dup = await CreateNewTabAsync(t.Url, background: true, activate: false);
            int i = _space.Tabs.IndexOf(t);
            _space.Tabs.Remove(dup);
            _space.Tabs.Insert(Math.Clamp(i + 1, 0, _space.Tabs.Count), dup);
            await ActivateTabAsync(dup, exitSplit: true);
        }));
        cm.Items.Add(new Separator());
        cm.Items.Add(MakeMenuItem("Pin this page", "Pin", (_, _) => PinPage(t.Url, t.Title, t.Favicon)));
        cm.Items.Add(MakeMenuItem("Copy address", "ExternalLink", (_, _) =>
        {
            try { Clipboard.SetText(t.IsNewTab ? "noxium://newtab" : t.Url); ShowToast("Address copied"); } catch { }
        }));
        cm.Items.Add(new Separator());
        var hibernate = MakeMenuItem("Hibernate tab", "Pause", (_, _) => HibernateTab(t));
        hibernate.IsEnabled = t != Active && t != Split && t.Core != null;
        cm.Items.Add(hibernate);
        cm.Items.Add(new Separator());
        cm.Items.Add(MakeMenuItem("Split with this tab", "Columns2", async (_, _) =>
        {
            if (t == Active) return;
            if (Split != null) { Split.IsSplit = false; _space.SplitTab = null; }
            await EnsureLoadedAsync(t);
            _space.SplitTab = t;
            SyncWebLayout(); ResetTabLists(); RefreshChrome();
        }));
        cm.Items.Add(new Separator());
        cm.Items.Add(MakeMenuItem("Close tab", "X", async (_, _) => await CloseTabAsync(t), "Ctrl+W"));
        cm.Items.Add(MakeMenuItem("Close other tabs", "Trash2", async (_, _) =>
        {
            foreach (var other in _space.Tabs.Where(x => x != t).ToList())
                await CloseTabAsync(other);
            await ActivateTabAsync(t, exitSplit: true);
        }));
        cm.IsOpen = true;
        e.Handled = true;
    }

    // ───────────────────────────── pins ─────────────────────────────

    void PinBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Pin p)
            _ = NavigateActiveInputAsync(p.Url);
    }

    void PinBtn_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not Pin p) return;
        var cm = new ContextMenu { PlacementTarget = fe, Placement = PlacementMode.MousePoint };
        cm.Items.Add(MakeMenuItem("Open pin", "ExternalLink", (_, _) => _ = NavigateActiveInputAsync(p.Url)));
        cm.Items.Add(MakeMenuItem("Open in new tab", "SquareArrowOutUpRight", (_, _) => _ = CreateNewTabAsync(p.Url)));
        cm.Items.Add(new Separator());
        cm.Items.Add(MakeMenuItem("Remove pin", "PinOff", (_, _) => RemovePin(p)));
        cm.IsOpen = true;
        e.Handled = true;
    }

    async Task PinPageAsync(string url, string title, ImageSource? icon)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            ShowToast("Only web pages can be pinned");
            return;
        }
        if (_space.Pins.Any(p => string.Equals(p.Url, url, StringComparison.OrdinalIgnoreCase)))
        {
            ShowToast("Already pinned in this space");
            return;
        }
        if (icon == null && S.ShowFavicons)
        {
            var host = FaviconService.HostKey(url);
            if (host != null) _favicons.TryGetHost(host, out icon, out _);
        }
        var pin = new Pin
        {
            Url = url,
            Title = string.IsNullOrWhiteSpace(title) ? Tab.PrettyHost(url) : title,
            Icon = S.ShowFavicons ? icon : null
        };
        _space.Pins.Add(pin);
        ResetTabLists();
        SaveStateSoon();
        ShowToast("Pinned to " + _space.Name);
        RefreshLocalPages();
    }

    void PinPage(string url, string title, ImageSource? icon) => _ = PinPageAsync(url, title, icon);

    void RemovePin(Pin p)
    {
        _space.Pins.Remove(p);
        ResetTabLists();
        SaveStateSoon();
        ShowToast("Pin removed");
        RefreshLocalPages();
    }

    // ───────────────────────────── pane headers ─────────────────────────────

    void PaneHeader_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe) return;
        if (FindVisualParent<Button>(e.OriginalSource as DependencyObject) != null) return;
        int idx = fe.Tag is string s && int.TryParse(s, out var n) ? n : 0;
        if (idx == 1) _ = SwapPanesAsync();
        else FocusActiveWeb();
    }

    async void PaneExpand_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || Split == null) return;
        int idx = fe.Tag is string s && int.TryParse(s, out var n) ? n : 0;
        if (idx == 1) await SwapPanesAsync();
        var sp = Split;
        if (sp != null) { sp.IsSplit = false; _space.SplitTab = null; }
        SyncWebLayout(); ResetTabLists(); RefreshChrome(); FocusActiveWeb(); SaveStateSoon();
    }

    async void PaneClose_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe) return;
        int idx = fe.Tag is string s && int.TryParse(s, out var n) ? n : 0;
        if (idx == 0)
        {
            // Close the left pane; if split, the right pane takes over.
            if (Active != null) await CloseTabAsync(Active);
        }
        else if (Split != null)
        {
            var sp = Split;
            sp.IsSplit = false;
            _space.SplitTab = null;
            SyncWebLayout(); ResetTabLists(); RefreshChrome(); FocusActiveWeb(); SaveStateSoon();
        }
    }

    async Task ToggleSplitAsync()
    {
        if (Split != null)
        {
            var sp = Split;
            sp.IsSplit = false;
            _space.SplitTab = null;
            SyncWebLayout(); ResetTabLists(); RefreshChrome(); FocusActiveWeb(); SaveStateSoon();
            return;
        }
        var act = Active;
        if (act == null) return;
        int idx = _space.Tabs.IndexOf(act);
        Tab? partner = null;
        for (int i = idx - 1; i >= 0; i--) if (_space.Tabs[i] != act) { partner = _space.Tabs[i]; break; }
        if (partner == null)
            for (int i = idx + 1; i < _space.Tabs.Count; i++) { partner = _space.Tabs[i]; break; }

        if (partner == null)
        {
            var nt = MakeTab(_space, "");
            _space.Tabs.Add(nt);
            try { await EnsureLoadedAsync(nt); } catch (Exception ex) { ShowFatalWebViewError(ex); }
            act.IsActive = false; act.IsSplit = true;
            _space.ActiveTab = nt; nt.IsActive = true;
            _space.SplitTab = act;
            SyncWebLayout(); ResetTabLists(); RefreshChrome(); UpdateNotesForActive(true);
            SaveStateSoon();
            AddressBox.Focus(); AddressBox.SelectAll();
            return;
        }

        try { await EnsureLoadedAsync(partner); } catch (Exception ex) { ShowFatalWebViewError(ex); }
        _space.SplitTab = partner;
        SyncWebLayout(); ResetTabLists(); RefreshChrome();
        SaveStateSoon();
        FocusSplitWeb();
    }

    // ───────────────────────────── sidebar buttons ─────────────────────────────

    void BtnNewTab_Click(object sender, RoutedEventArgs e) => _ = CreateNewTabAsync("", focusAddress: true);

    void BtnFoldSidebar_Click(object sender, RoutedEventArgs e)
    {
        if (S.TabsPosition == "top")
        {
            S.TabsPosition = "left";
            ApplySettingChange();
            return;
        }
        S.SidebarCompact = !S.SidebarCompact;
        ApplySettingChange();
    }
}
