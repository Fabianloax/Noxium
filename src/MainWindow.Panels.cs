using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Noxium;

// Menus, toasts, shield popover, bookmarking, now-playing, settings application and space dialogs.
public partial class MainWindow
{
    // now playing
    readonly DispatcherTimer _nowTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    Tab? _nowTab;

    // toast
    Border? _toast;
    DispatcherTimer? _toastTimer;

    SettingsWindow? _settingsWindow;

    void SetupMenusTimersAndOverlays()
    {
        SetupSuggestionPopup();
        _findTimer.Tick += (_, _) => { _findTimer.Stop(); _ = StartFindAsync(FindBox.Text ?? "", keepSelection: false); };
        _notesTimer.Tick += (_, _) => SaveNotesNow();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2200) };
        _toastTimer.Tick += (_, _) => { _toastTimer!.Stop(); HideToast(); };
        _nowTimer.Tick += (_, _) => RefreshNowPlaying();
    }

    void StartBackgroundTimers()
    {
        _nowTimer.Start();
        RefreshNowPlaying();
        RefreshShieldBadge();
        UpdateNotesForActive(true);
    }

    void SaveStateSoon()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    // ───────────────────────────── toast ─────────────────────────────

    void ShowToast(string text, int ms = 2200)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (_toast == null)
        {
            var tb = new TextBlock
            {
                Name = "ToastText",
                FontFamily = (FontFamily)FindResource("BodyFont"),
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                MaxWidth = 560,
                Foreground = ThemeManager.Get("Text"),
            };
            _toast = new Border
            {
                Name = "Toast",
                Background = ThemeManager.Get("Panel"),
                BorderBrush = ThemeManager.Get("BorderStrong"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 9, 14, 9),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(16, 0, 16, 26),
                Child = tb,
                Opacity = 0,
                IsHitTestVisible = false,
                Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 3, Opacity = 0.20, Color = Colors.Black },
            };
            Panel.SetZIndex(_toast, 300);
            Root.Children.Add(_toast);
        }
        _toast.Background = ThemeManager.Get("Panel");
        _toast.BorderBrush = ThemeManager.Get("BorderStrong");
        if (_toast.Child is TextBlock t)
        {
            t.Text = text;
            t.Foreground = ThemeManager.Get("Text");
        }
        _toastTimer!.Stop();
        _toastTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(600, ms));
        _toast.BeginAnimation(OpacityProperty, null);
        _toast.Opacity = 1;
        Motion.Rise(_toast, 8, 1.0, 180);
        _toastTimer.Start();
    }

    void HideToast()
    {
        if (_toast == null) return;
        if (S.ReduceMotion) { _toast.Opacity = 0; return; }
        var t = _toast;
        var fade = new DoubleAnimation(t.Opacity, 0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fade.Completed += (_, _) =>
        {
            t.BeginAnimation(OpacityProperty, null);
            t.Opacity = 0;
        };
        t.BeginAnimation(OpacityProperty, fade);
    }

    // ───────────────────────────── menu helpers ─────────────────────────────

    MenuItem MakeMenuItem(string header, string? icon, RoutedEventHandler handler, string? gesture = null)
    {
        var mi = new MenuItem { Header = header, InputGestureText = gesture ?? "" };
        if (!string.IsNullOrEmpty(icon))
            mi.Icon = new Icon { Glyph = icon, Width = 15, Height = 15, StrokeThickness = 1.7 };
        if (handler != null) mi.Click += handler;
        return mi;
    }

    MenuItem InfoMenuItem(string text, string? icon = null)
    {
        var mi = new MenuItem { Header = text, IsEnabled = false };
        if (!string.IsNullOrEmpty(icon))
            mi.Icon = new Icon { Glyph = icon, Width = 15, Height = 15, StrokeThickness = 1.7 };
        return mi;
    }

    void BtnMenu_Click(object sender, RoutedEventArgs e)
    {
        var cm = new ContextMenu
        {
            PlacementTarget = BtnMenu,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 6,
            HorizontalOffset = -210,
        };
        // Deliberately short, like a browser that trusts its toolbar: everyday places up top,
        // everything else folded into Tools.
        cm.Items.Add(MakeMenuItem("New tab", "Plus", (_, _) => _ = CreateNewTabAsync("", focusAddress: true), "Ctrl+T"));
        cm.Items.Add(new Separator());
        cm.Items.Add(MakeMenuItem("History", "History", (_, _) => OpenInternal("history"), "Ctrl+H"));
        cm.Items.Add(MakeMenuItem("Bookmarks", "Bookmark", (_, _) => OpenInternal("bookmarks"), "Ctrl+Shift+O"));
        cm.Items.Add(MakeMenuItem("Downloads", "Download", (_, _) => OpenInternal("downloads"), "Ctrl+J"));
        cm.Items.Add(MakeMenuItem("Extensions", "Blocks", (_, _) => OpenInternal("extensions"), ""));
        cm.Items.Add(new Separator());

        var tools = new MenuItem { Header = "Tools" };
        tools.Icon = new Icon { Glyph = "SlidersHorizontal", Width = 15, Height = 15, StrokeThickness = 1.7 };
        var reader = MakeMenuItem(Active?.IsReader == true ? "Exit reading mode" : "Reading mode", "BookOpen", (_, _) => _ = ToggleReaderAsync(), "Ctrl+Shift+R");
        reader.IsEnabled = Active != null && (Active.CanRead || Active.IsReader);
        tools.Items.Add(reader);
        tools.Items.Add(MakeMenuItem(Split != null ? "Close split view" : "Split view", "Columns2", (_, _) => _ = ToggleSplitAsync(), "Alt+Shift+N"));
        tools.Items.Add(MakeMenuItem("Notes", "NotebookPen", (_, _) => ToggleNotes(), "Ctrl+Shift+N"));
        tools.Items.Add(MakeMenuItem("Find in page", "Search", (_, _) => OpenFind(), "Ctrl+F"));
        tools.Items.Add(new Separator());
        tools.Items.Add(MakeMenuItem("Zoom in", "ZoomIn", (_, _) => ZoomBy(+0.1), "Ctrl+="));
        tools.Items.Add(MakeMenuItem("Zoom out", "ZoomOut", (_, _) => ZoomBy(-0.1), "Ctrl+-"));
        tools.Items.Add(MakeMenuItem("Actual size", "RotateCcw", (_, _) => ZoomReset(), "Ctrl+0"));
        tools.Items.Add(MakeMenuItem("Print…", "FileText", (_, _) => PrintActive(), "Ctrl+P"));
        tools.Items.Add(new Separator());
        tools.Items.Add(MakeMenuItem("New space…", "Layers", (_, _) => CreateSpaceDialog()));
        tools.Items.Add(MakeMenuItem("Command palette", "Command", (_, _) => OpenPalette(), "Ctrl+K"));
        cm.Items.Add(tools);

        cm.Items.Add(MakeMenuItem("Clear browsing data…", "Eraser", (_, _) => OpenClearData(), "Ctrl+Shift+Del"));
        cm.Items.Add(MakeMenuItem("Settings", "Settings", (_, _) => OpenSettings(), "Ctrl+,"));
        cm.Items.Add(new Separator());
        cm.Items.Add(MakeMenuItem("About Noxium", "Info", (_, _) => ShowAbout()));
        cm.IsOpen = true;
    }

    void ShowAbout()
    {
        ShowToast("Noxium 0.2.0 — a calm, fast browser for Windows. Built on .NET 10 and the Edge WebView2 runtime. Free, local-first and private by default.", 5200);
    }

    // ───────────────────────────── shield ─────────────────────────────

    int _shieldLastShown = -1;

    void RefreshShieldBadge()
    {
        var a = Active;
        if (a == null) return;
        bool on = S.BlockAds;
        bool blocked = on && a.HasBlocked;
        ShieldBadge.Visibility = blocked ? Visibility.Visible : Visibility.Collapsed;
        ShieldCount.Text = blocked ? a.Blocked.ToString() : "0";
        if (blocked && _shieldLastShown != a.Blocked)
        {
            Motion.Pop(ShieldBadge, 1.28, 260);
            _shieldLastShown = a.Blocked;
        }
        else if (!blocked) _shieldLastShown = -1;
        ShieldIcon.Glyph = on ? "ShieldCheck" : "ShieldAlert";
        ShieldIcon.Stroke = !on ? ThemeManager.Get("Danger") : (blocked ? ThemeManager.Get("Accent") : ThemeManager.Get("Muted"));
        BtnShield.ToolTip = on
            ? (blocked ? $"{a.Blocked} ad / tracker requests blocked on this page" : "Protection is on — nothing blocked on this page yet")
            : "Protection is off";
    }

    void BtnShield_Click(object sender, RoutedEventArgs e)
    {
        var a = Active;
        var cm = new ContextMenu
        {
            PlacementTarget = BtnShield,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 6,
            HorizontalOffset = -170,
        };
        cm.Items.Add(InfoMenuItem($"{(a?.Blocked ?? 0):N0} blocked on this page", "ShieldCheck"));
        cm.Items.Add(InfoMenuItem($"{S.BlockedTotal:N0} blocked with this profile"));
        cm.Items.Add(new Separator());
        cm.Items.Add(InfoMenuItem(S.BlockAds ? "Protection is on" : "Protection is off", S.BlockAds ? "Shield" : "ShieldAlert"));
        cm.Items.Add(MakeMenuItem(S.BlockAds ? "Turn protection off" : "Turn protection on", S.BlockAds ? "Ban" : "ShieldCheck", (_, _) =>
        {
            S.BlockAds = !S.BlockAds;
            ApplySettingChange();
            ShowToast(S.BlockAds ? "Ad & tracker blocking is on" : "Ad & tracker blocking is off");
        }));
        cm.Items.Add(MakeMenuItem("Manage blocklist…", "ListFilter", (_, _) => OpenSettings("privacy")));
        cm.IsOpen = true;
    }

    // ───────────────────────────── bookmarks ─────────────────────────────

    void ToggleBookmark()
    {
        var a = Active;
        if (a == null || !a.IsWeb) return;
        var existing = _store.Bookmarks.FirstOrDefault(b => b.Url == a.Url);
        if (existing != null)
        {
            _store.Bookmarks.Remove(existing);
            _store.SaveBookmarks();
            ShowToast("Bookmark removed");
        }
        else
        {
            ImageSource? bIcon = null;
            var host = FaviconService.HostKey(a.Url);
            if (S.ShowFavicons && host != null) _favicons.TryGetHost(host, out bIcon, out _);
            _store.Bookmarks.Insert(0, new Bookmark
            {
                Url = a.Url,
                Title = string.IsNullOrWhiteSpace(a.Title) ? Tab.PrettyHost(a.Url) : a.Title,
                Icon = bIcon,
            });
            _store.SaveBookmarks();
            ShowToast("Bookmarked");
        }
        RefreshStarIcon();
        Motion.Pop(StarIcon, 1.22, 280);
        RefreshBookmarksBar();
        RefreshLocalPages();
        SaveStateSoon();
    }

    void BtnStar_Click(object sender, RoutedEventArgs e) => ToggleBookmark();

    // ───────────────────────────── now playing ─────────────────────────────

    void RefreshNowPlaying()
    {
        if (!S.ShowNowPlaying)
        {
            NowPlaying.Visibility = Visibility.Collapsed;
            _nowTab = null;
            return;
        }

        Tab? loud = null;
        Tab? muted = null;
        foreach (var sp in _store.Spaces)
        {
            foreach (var t in sp.Tabs)
            {
                if (t.IsDisposed || t.Core == null || !t.IsAudible) continue;
                if (!t.IsMuted) { loud ??= t; }
                else { muted ??= t; }
            }
        }
        var found = loud ?? muted;
        if (found == null)
        {
            NowPlaying.Visibility = Visibility.Collapsed;
            _nowTab = null;
            return;
        }
        _nowTab = found;
        var title = string.IsNullOrWhiteSpace(found.Title) ? Tab.PrettyHost(found.Url) : found.Title;
        NowPlayingText.Text = found.IsMuted ? title + "  (muted)" : title;
        NowPlaying.ToolTip = found == Active ? "Playing in this tab" : $"Playing in “{title}”";
        NowPlaying.Visibility = Visibility.Visible;
    }

    void BtnNowMute_Click(object sender, RoutedEventArgs e)
    {
        if (_nowTab != null) ToggleMute(_nowTab);
    }

    // ───────────────────────────── settings application ─────────────────────────────

    void ApplySettingChange()
    {
        ThemeManager.Apply(S);

        var scheme = ThemeManager.IsDark ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light;
        var tp = S.TrackingPrevention ? CoreWebView2TrackingPreventionLevel.Balanced : CoreWebView2TrackingPreventionLevel.None;
        var bg = ToDrawing(ThemeManager.BgColor);

        foreach (var sp in _store.Spaces)
        {
            foreach (var t in sp.Tabs)
            {
                if (t.Host != null) t.Host.Background = ThemeManager.Get("Bg");
                if (t.View != null) { try { t.View.DefaultBackgroundColor = bg; } catch { } }
                var core = t.Core;
                if (core == null) continue;
                try
                {
                    core.Profile.PreferredColorScheme = scheme;
                    core.Profile.PreferredTrackingPreventionLevel = tp;
                }
                catch { }
                SendTheme(core);
            }
        }
        if (_glanceView != null)
        {
            try { _glanceView.DefaultBackgroundColor = bg; } catch { }
            try { if (_glanceCore != null) _glanceCore.Profile.PreferredColorScheme = scheme; } catch { }
        }
        if (_toast != null)
        {
            _toast.Background = ThemeManager.Get("Panel");
            _toast.BorderBrush = ThemeManager.Get("BorderStrong");
            if (_toast.Child is TextBlock tb) tb.Foreground = ThemeManager.Get("Text");
        }

        ApplyChromeLayout();
        SyncCachedIcons();
        RefreshBookmarksBar();
        PinList.Items.Refresh();
        UpdatePaneHeaders();
        RefreshChrome();
        RefreshShieldBadge();
        RefreshNowPlaying();
        RefreshLocalPages();
        PushInternalPages();
        RefreshNewTabPages();
        if (_glanceOpen) ShowRightPanel();
        SaveStateSoon();
        _settingsWindow?.RefreshFromSettings();
    }

    // ───────────────────────────── spaces ─────────────────────────────

    void CreateSpaceDialog()
    {
        var win = new SpaceEditWindow(null, _store.Spaces.Select(s => s.Name).ToList()) { Owner = this };
        if (win.ShowDialog() != true) return;
        var sp = new Space { Name = win.SpaceName, Color = win.SpaceColor };
        var nt = MakeTab(sp, "");
        sp.Tabs.Add(nt);
        sp.ActiveTab = nt;
        _store.Spaces.Add(sp);
        _store.SaveState();
        _ = SwitchSpaceAsync(sp);
        ShowToast($"Space “{sp.Name}” created");
    }

    void EditSpace(Space sp)
    {
        var win = new SpaceEditWindow(sp.Name, _store.Spaces.Where(x => x != sp).Select(s => s.Name).ToList(), sp.Color, "Edit space") { Owner = this };
        if (win.ShowDialog() != true) return;
        sp.Name = win.SpaceName;
        sp.Color = win.SpaceColor;
        ResetSpaceRail();
        ResetTabLists();
        RefreshChrome();
        RefreshLocalPages();
        SaveStateSoon();
    }

    async Task DeleteSpaceAsync(Space sp)
    {
        if (_store.Spaces.Count <= 1)
        {
            ShowToast("Keep at least one space");
            return;
        }
        bool ok = ConfirmWindow.Ask(this, $"Delete “{sp.Name}”?",
            "Its tabs and pins will be closed, and the browsing data Noxium stored for this space is removed from this PC. This can't be undone.",
            "Delete space");
        if (!ok) return;

        bool wasCurrent = sp == _space;
        if (_glanceSpaceId == sp.Id) DisposeGlance();
        CloseRightPanel();
        foreach (var t in sp.Tabs.ToList()) DisposeTab(t);
        _store.Spaces.Remove(sp);
        _envs.Remove(sp.Id);
        _envTasks.Remove(sp.Id);
        try
        {
            var dir = Path.Combine(_store.WebDataDir, sp.Id);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch { /* files may still be held by the runtime; they are cleaned up next launch */ }

        if (!wasCurrent)
        {
            ResetSpaceRail();
            RefreshLocalPages();
            SaveStateSoon();
            ShowToast("Space deleted");
            return;
        }

        var next = _store.Spaces[0];
        _space = null!;
        await SwitchSpaceAsync(next);
        UpdateNotesForActive(true);
        ShowToast("Space deleted");
    }

    // ───────────────────────────── closing ─────────────────────────────

    void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_closing) return;
        _closing = true;
        try
        {
            _saveTimer.Stop();
            _nowTimer.Stop();
            _toastTimer?.Stop();
            _findTimer.Stop();
            if (_notesTimer.IsEnabled || _notesOpen)
            {
                _notesTimer.Stop();
                FlushNotesNow();
            }
            try { Active?.Core?.Find.Stop(); } catch { }
            try { _glanceCore?.Stop(); } catch { }

            var st = _store.State;
            var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (b.Width >= MinWidth && b.Width <= 10000) { st.WindowWidth = b.Width; st.WindowHeight = b.Height; }

            _store.SaveState();
            _store.SaveHistory();
            _store.SaveBookmarks();
            _store.SaveNotes();
            _store.SaveDownloads();

            foreach (var sp in _store.Spaces)
            {
                foreach (var t in sp.Tabs.ToList()) DisposeTab(t);
            }
            DisposeGlance();
            if (_settingsWindow != null)
            {
                try { _settingsWindow.Close(); } catch { }
                _settingsWindow = null;
            }
        }
        catch { /* closing must never fail */ }
    }
}
