using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Noxium;

// Right-docked Notes panel and the Glance (link preview) panel.
public partial class MainWindow
{
    // notes state
    readonly DispatcherTimer _notesTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    string _notesKey = "";
    bool _notesLoading;

    // glance state
    string _glanceSpaceId = "";
    string _glanceCurrentUrl = "";
    bool _rightPanelShown;

    // ───────────────────────────── right panel shell ─────────────────────────────

    void ShowRightPanel()
    {
        if (NotesPanel == null || RightPanel == null) return;
        NotesPanel.Visibility = _notesOpen ? Visibility.Visible : Visibility.Collapsed;
        GlancePanel.Visibility = _glanceOpen ? Visibility.Visible : Visibility.Collapsed;
        bool any = _notesOpen || _glanceOpen;
        double w = ActualWidth > 0 ? Math.Clamp(ActualWidth * 0.38, 300, 430) : 420;
        RightPanel.Width = any ? w : 0;
        RightPanel.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        if (any && !_rightPanelShown)
            Motion.SlideInFromRight(_notesOpen ? NotesPanel : GlancePanel);
        _rightPanelShown = any;

        if (BtnNotesTop != null)
        {
            if (_notesOpen)
            {
                BtnNotesTop.Background = ThemeManager.Get("AccentSoft");
                BtnNotesTop.Foreground = ThemeManager.Get("Accent");
                BtnNotesTop.ToolTip = "Close notes  (Ctrl+Shift+N)";
            }
            else
            {
                BtnNotesTop.Background = Brushes.Transparent;
                BtnNotesTop.ClearValue(ForegroundProperty);
                BtnNotesTop.ToolTip = "Notes  (Ctrl+Shift+N)";
            }
        }
    }

    void CloseRightPanel()
    {
        if (_notesOpen && _notesTimer.IsEnabled) SaveNotesNow();
        _notesOpen = false;
        _glanceOpen = false;
        ShowRightPanel();
    }

    // ───────────────────────────── notes ─────────────────────────────

    string NotesKeyFor(Tab? t)
    {
        if (t == null) return "general";
        if (t.IsWeb)
        {
            var host = Tab.PrettyHost(t.Url);
            return string.IsNullOrWhiteSpace(host) ? "general" : host;
        }
        if (t.IsInternal) return "noxium";
        return "general";
    }

    void UpdateNotesForActive(bool force = false)
    {
        if (NotesBox == null) return;
        var key = NotesKeyFor(Active);
        NotesSiteText.Text = key;
        if (!force && key == _notesKey) return;

        if (!_notesLoading) FlushNotesNow();
        _notesTimer.Stop();
        _notesKey = key;

        _store.Notes.TryGetValue(key, out var note);
        _notesLoading = true;
        NotesBox.Text = note?.Text ?? "";
        _notesLoading = false;
        NotesPlaceholder.Visibility = string.IsNullOrEmpty(NotesBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        NotesStatus.Text = note != null && !string.IsNullOrEmpty(note.Text)
            ? "Saved " + note.UpdatedAt.ToLocalTime().ToString("HH:mm")
            : "";
    }

    void FlushNotesNow()
    {
        if (_notesLoading) return;
        var key = _notesKey;
        if (string.IsNullOrEmpty(key)) return;
        var text = NotesBox.Text ?? "";
        if (text.Trim().Length == 0)
        {
            if (_store.Notes.Remove(key)) _store.SaveNotes();
            return;
        }
        if (!_store.Notes.TryGetValue(key, out var item))
        {
            item = new NoteItem { Key = key };
            _store.Notes[key] = item;
        }
        if (item.Text == text) return;
        item.Text = text;
        item.UpdatedAt = DateTimeOffset.Now;
        _store.SaveNotes();
    }

    void SaveNotesNow()
    {
        _notesTimer.Stop();
        if (string.IsNullOrEmpty(_notesKey)) return;
        FlushNotesNow();
        NotesStatus.Text = (NotesBox.Text ?? "").Trim().Length == 0 ? "" : "Saved " + DateTime.Now.ToString("HH:mm");
    }

    void NotesBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_notesLoading) return;
        NotesPlaceholder.Visibility = string.IsNullOrEmpty(NotesBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        NotesStatus.Text = "Saving…";
        _notesTimer.Stop();
        _notesTimer.Start();
    }

    void ToggleNotes()
    {
        if (_notesOpen)
        {
            CloseRightPanel();
            FocusActiveWeb();
            return;
        }
        if (_notesTimer.IsEnabled) SaveNotesNow();
        _notesOpen = true;
        _glanceOpen = false;
        ShowRightPanel();
        UpdateNotesForActive(true);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            NotesBox.Focus();
            NotesBox.CaretIndex = NotesBox.Text.Length;
        }));
    }

    void BtnNotes_Click(object sender, RoutedEventArgs e) => ToggleNotes();

    void BtnNotesClose_Click(object sender, RoutedEventArgs e)
    {
        CloseRightPanel();
        FocusActiveWeb();
    }

    void BtnNotesDelete_Click(object sender, RoutedEventArgs e)
    {
        _notesTimer.Stop();
        _notesLoading = true;
        NotesBox.Text = "";
        _notesLoading = false;
        NotesPlaceholder.Visibility = Visibility.Visible;
        NotesStatus.Text = "";
        if (!string.IsNullOrEmpty(_notesKey) && _store.Notes.Remove(_notesKey)) _store.SaveNotes();
        FocusActiveWeb();
    }

    // ───────────────────────────── glance ─────────────────────────────

    async Task OpenGlanceAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        if (_closing || !_loaded) return;

        if (_notesOpen)
        {
            if (_notesTimer.IsEnabled) SaveNotesNow();
            _notesOpen = false;
        }
        var spaceAtStart = _space;
        _glanceOpen = true;
        ShowRightPanel();

        if (_glanceView == null || _glanceSpaceId != spaceAtStart.Id)
        {
            DisposeGlance();
            var view = new WebView2
            {
                DefaultBackgroundColor = ToDrawing(ThemeManager.BgColor),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
            };
            GlanceHostGrid.Children.Add(view);
            _glanceView = view;
            _glanceSpaceId = spaceAtStart.Id;
            try
            {
                var env = await GetEnvAsync(spaceAtStart.Id);
                await view.EnsureCoreWebView2Async(env);
            }
            catch (Exception ex)
            {
                if (_glanceView == view) DisposeGlance();
                _glanceOpen = false;
                ShowRightPanel();
                ShowFatalWebViewError(ex);
                return;
            }
            if (_closing || _glanceView != view || _space != spaceAtStart)
            {
                if (_glanceView == view) DisposeGlance();
                _glanceOpen = false;
                ShowRightPanel();
                return;
            }
            _glanceCore = view.CoreWebView2;
            if (_glanceCore != null) ConfigureGlance(_glanceCore);
        }

        if (!_glanceOpen || _glanceCore == null) return;
        _glanceCurrentUrl = url;
        GlanceHost.Text = Tab.PrettyHost(url);
        GlanceUrl.Text = url;
        try { _glanceCore.Navigate(url); } catch { }
    }

    void DisposeGlance()
    {
        if (_glanceView != null)
        {
            try { GlanceHostGrid.Children.Remove(_glanceView); } catch { }
            try { _glanceView.Dispose(); } catch { }
        }
        _glanceView = null;
        _glanceCore = null;
        _glanceSpaceId = "";
        _glanceCurrentUrl = "";
    }

    void ConfigureGlance(CoreWebView2 core)
    {
        try
        {
            var st = core.Settings;
            st.AreBrowserAcceleratorKeysEnabled = false;
            st.IsStatusBarEnabled = false;
            st.IsZoomControlEnabled = false;
            st.AreDefaultContextMenusEnabled = true;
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
        try { _ = core.AddScriptToExecuteOnDocumentCreatedAsync(Bridge.Js); } catch { }
        try
        {
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += Glance_WebResourceRequested;
        }
        catch { }

        core.NavigationStarting += (_, e) =>
        {
            if (_glanceCore != core) return;
            var u = e.Uri ?? "";
            if (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                _glanceCurrentUrl = u;
                GlanceHost.Text = Tab.PrettyHost(u);
            }
        };
        core.NavigationCompleted += (_, e) =>
        {
            if (_glanceCore != core) return;
            string? dt = null;
            try { dt = core.DocumentTitle; } catch { }
            if (!e.IsSuccess)
            {
                if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled) GlanceUrl.Text = "Couldn't load this page";
            }
            else if (!string.IsNullOrWhiteSpace(dt))
            {
                GlanceUrl.Text = dt;
            }
        };
        core.DocumentTitleChanged += (_, _) =>
        {
            if (_glanceCore != core) return;
            try
            {
                var dt = core.DocumentTitle;
                if (!string.IsNullOrWhiteSpace(dt)) GlanceUrl.Text = dt;
            }
            catch { }
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            try { if (_glanceCore == core) e.NewWindow = core; } catch { }
        };
        core.PermissionRequested += (_, e) =>
        {
            e.State = CoreWebView2PermissionState.Deny;
            e.Handled = true;
        };
        core.ProcessFailed += (_, _) =>
        {
            if (_glanceCore == core) GlanceUrl.Text = "This page stopped responding";
        };
        core.WebMessageReceived += Glance_WebMessageReceived;
    }

    void Glance_WebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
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
            if (e.ResourceContext == CoreWebView2WebResourceContext.Document) return;
            if (!Blocklist.IsBlocked(u.Host)) return;
            var core = _glanceCore;
            if (core == null) return;
            e.Response = core.Environment.CreateWebResourceResponse(
                new MemoryStream(Array.Empty<byte>(), writable: false),
                403, "Blocked",
                "Content-Type: text/plain\r\nAccess-Control-Allow-Origin: *\r\nCache-Control: no-store");
            S.BlockedTotal++;
        }
        catch { }
    }

    void Glance_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var json = e.WebMessageAsJson;
            if (string.IsNullOrEmpty(json)) return;
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            switch (JStr(root, "type") ?? "")
            {
                case "glance":
                    {
                        var u = JStr(root, "url");
                        if (!string.IsNullOrWhiteSpace(u)) _ = OpenGlanceAsync(u);
                        break;
                    }
                case "openTab":
                    {
                        var u = JStr(root, "url");
                        if (!string.IsNullOrWhiteSpace(u)) _ = CreateNewTabAsync(u, background: JBool(root, "background"));
                        break;
                    }
                case "key":
                    HandleShortcut(JStr(root, "code") ?? "", JBool(root, "ctrl"), JBool(root, "shift"), JBool(root, "alt"));
                    break;
                case "focusAddress":
                    FocusAddress();
                    break;
                case "newTab":
                    _ = CreateNewTabAsync("", focusAddress: true);
                    break;
            }
        }
        catch { }
    }

    void GlanceOpen_Click(object sender, RoutedEventArgs e)
    {
        var url = _glanceCurrentUrl;
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
        CloseRightPanel();
        _ = CreateNewTabAsync(url);
    }

    void GlanceClose_Click(object sender, RoutedEventArgs e)
    {
        CloseRightPanel();
        FocusActiveWeb();
    }
}
