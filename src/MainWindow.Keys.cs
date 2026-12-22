using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Noxium;

// Keyboard shortcuts, find bar, reading mode and zoom.
public partial class MainWindow
{
    // find state
    readonly DispatcherTimer _findTimer = new() { Interval = TimeSpan.FromMilliseconds(140) };
    string _findTerm = "";
    bool _findBusy;

    // zoom badge flash
    DispatcherTimer? _zoomTimer;
    bool _zoomFlash;

    // ───────────────────────────── keyboard ─────────────────────────────

    static string WpfCode(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        return key switch
        {
            >= Key.D0 and <= Key.D9 => "Digit" + ((int)key - (int)Key.D0),
            >= Key.NumPad0 and <= Key.NumPad9 => "Numpad" + ((int)key - (int)Key.NumPad0),
            >= Key.A and <= Key.Z => "Key" + key,
            Key.OemPlus or Key.Add => "Equal",
            Key.OemMinus or Key.Subtract => "Minus",
            Key.OemComma => "Comma",
            Key.OemPeriod or Key.Decimal => "Period",
            Key.OemQuestion or Key.Divide => "Slash",
            Key.OemOpenBrackets => "BracketLeft",
            Key.OemCloseBrackets => "BracketRight",
            Key.OemPipe => "Backslash",
            Key.OemSemicolon => "Semicolon",
            Key.OemQuotes => "Quote",
            Key.OemTilde => "Backquote",
            Key.Enter or Key.Return => "Enter",
            Key.Back => "Backspace",
            Key.Escape => "Escape",
            Key.Tab => "Tab",
            Key.Left => "ArrowLeft",
            Key.Right => "ArrowRight",
            Key.Up => "ArrowUp",
            Key.Down => "ArrowDown",
            Key.Delete => "Delete",
            Key.Space => "Space",
            Key.F1 => "F1",
            Key.F2 => "F2",
            Key.F3 => "F3",
            Key.F4 => "F4",
            Key.F5 => "F5",
            Key.F6 => "F6",
            Key.F7 => "F7",
            Key.F8 => "F8",
            Key.F9 => "F9",
            Key.F10 => "F10",
            Key.F11 => "F11",
            Key.F12 => "F12",
            _ => "",
        };
    }

    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool ctrl = (mods & ModifierKeys.Control) != 0;
        bool shift = (mods & ModifierKeys.Shift) != 0;
        bool alt = (mods & ModifierKeys.Alt) != 0;

        // The address box and find box handle their own unmodified keys (Escape, Enter, arrows).
        if (!ctrl && !alt && (AddressBox.IsKeyboardFocusWithin || FindBox.IsKeyboardFocusWithin)) return;

        // While writing a note, only the notes toggle (and clipboard keys) should reach the browser shortcuts.
        if (NotesBox.IsKeyboardFocusWithin && !(ctrl && shift && key == Key.N))
        {
            if (key == Key.Escape) { FocusActiveWeb(); e.Handled = true; }
            return;
        }

        var code = WpfCode(e);
        if (code.Length == 0) return;
        if (HandleShortcut(code, ctrl, shift, alt)) e.Handled = true;
    }

    /// <summary>Shared shortcut handler for WPF key events and keys forwarded from the web page bridge.</summary>
    bool HandleShortcut(string code, bool ctrl, bool shift, bool alt)
    {
        if (string.IsNullOrEmpty(code)) return false;
        if (ctrl && alt) return false;

        if (ctrl)
        {
            switch (code)
            {
                case "KeyK": OpenPalette(); return true;
                case "KeyL": FocusAddress(); return true;
                case "KeyT":
                    if (shift) _ = ReopenClosedTabAsync();
                    else _ = CreateNewTabAsync("", focusAddress: true);
                    return true;
                case "KeyW":
                    if (Active != null) _ = CloseTabAsync(Active);
                    return true;
                case "KeyD": ToggleBookmark(); return true;
                case "KeyF": OpenFind(); return true;
                case "KeyR":
                    if (shift) _ = ToggleReaderAsync();
                    else ReloadActive(false);
                    return true;
                case "KeyH": OpenInternal("history"); return true;
                case "KeyJ": OpenInternal("downloads"); return true;
                case "KeyO":
                    if (shift) { OpenInternal("bookmarks"); return true; }
                    return false;
                case "KeyS":
                    if (shift) { ToggleSidebarFold(); return true; }
                    return false;
                case "KeyN":
                    if (shift) { ToggleNotes(); return true; }
                    return false;
                case "KeyM":
                    if (shift)
                    {
                        var a = Active;
                        if (a != null) ToggleMute(a);
                        return true;
                    }
                    return false;
                case "KeyB":
                    if (shift)
                    {
                        S.ShowBookmarksBar = !S.ShowBookmarksBar;
                        ApplySettingChange();
                        ShowToast(S.ShowBookmarksBar ? "Bookmarks bar shown" : "Bookmarks bar hidden");
                        return true;
                    }
                    return false;
                case "KeyP": PrintActive(); return true;
                case "Comma": OpenSettings(); return true;
                case "Delete":
                case "Backspace":
                    if (shift) { OpenClearData(); return true; }
                    return false;
                case "Equal":
                case "NumpadAdd":
                    ZoomBy(+0.1);
                    return true;
                case "Minus":
                case "NumpadSubtract":
                    ZoomBy(-0.1);
                    return true;
                case "Digit0":
                case "Numpad0":
                    ZoomReset();
                    return true;
                case "Tab":
                    CycleTab(shift ? -1 : 1);
                    return true;
                case "Digit1": ActivateTabAt(0); return true;
                case "Digit2": ActivateTabAt(1); return true;
                case "Digit3": ActivateTabAt(2); return true;
                case "Digit4": ActivateTabAt(3); return true;
                case "Digit5": ActivateTabAt(4); return true;
                case "Digit6": ActivateTabAt(5); return true;
                case "Digit7": ActivateTabAt(6); return true;
                case "Digit8": ActivateTabAt(7); return true;
                case "Digit9": ActivateLastTab(); return true;
            }
            return false;
        }

        if (alt)
        {
            if (shift && code == "KeyN") { _ = ToggleSplitAsync(); return true; }
            if (shift) return false;
            switch (code)
            {
                case "ArrowLeft": GoBackActive(); return true;
                case "ArrowRight": GoForwardActive(); return true;
                case "KeyD": FocusAddress(); return true;
            }
            return false;
        }

        switch (code)
        {
            case "F3":
                if (shift) FindPrev();
                else FindNext();
                return true;
            case "F5":
                ReloadActive(shift);
                return true;
            case "F12":
                OpenDevToolsActive();
                return true;
            case "Escape":
                return HandleEscape();
        }
        return false;
    }

    bool HandleEscape()
    {
        if (_suggPopup != null && _suggPopup.IsOpen) { CloseSuggestions(); return true; }
        if (FindBar.Visibility == Visibility.Visible) { CloseFind(); return true; }
        var a = Active;
        if (a != null && a.IsReader)
        {
            _ = ToggleReaderAsync();
            return true;
        }
        if (_notesOpen || _glanceOpen)
        {
            CloseRightPanel();
            FocusActiveWeb();
            return true;
        }
        if (a != null && a.IsLoading && a.Core != null)
        {
            try { a.Core.Stop(); } catch { }
            return true;
        }
        return false;
    }

    void ToggleSidebarFold()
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

    void CycleTab(int dir)
    {
        if (_space.Tabs.Count < 2) return;
        int n = _space.Tabs.Count;
        int i = Active != null ? _space.Tabs.IndexOf(Active) : 0;
        if (i < 0) i = 0;
        var next = _space.Tabs[((i + dir) % n + n) % n];
        _ = ActivateTabAsync(next, exitSplit: true);
    }

    void ActivateTabAt(int index)
    {
        if (index < 0 || index >= _space.Tabs.Count) return;
        var t = _space.Tabs[index];
        if (t != Active) _ = ActivateTabAsync(t, exitSplit: true);
        else FocusActiveWeb();
    }

    void ActivateLastTab()
    {
        if (_space.Tabs.Count == 0) return;
        var t = _space.Tabs[^1];
        if (t != Active) _ = ActivateTabAsync(t, exitSplit: true);
        else FocusActiveWeb();
    }

    void PrintActive()
    {
        var core = Active?.Core;
        if (core == null) { ShowToast("Nothing to print yet"); return; }
        try { core.ShowPrintUI(); } catch { ShowToast("Printing isn't available for this page"); }
    }

    void OpenDevToolsActive()
    {
        var core = Active?.Core;
        if (core == null) return;
        try { core.OpenDevToolsWindow(); } catch { ShowToast("Developer tools aren't available yet"); }
    }

    // ───────────────────────────── zoom ─────────────────────────────

    void ZoomBy(double delta)
    {
        var tab = Active;
        var view = tab?.View;
        if (tab == null || view == null) return;
        double z = Math.Clamp(view.ZoomFactor + delta, 0.25, 5.0);
        z = Math.Round(z * 100) / 100.0;
        try { view.ZoomFactor = z; } catch { }
        tab.Zoom = z;
        FlashZoomBadge($"{Math.Round(z * 100)}%");
    }

    void ZoomReset()
    {
        var tab = Active;
        var view = tab?.View;
        if (tab == null || view == null) return;
        try { view.ZoomFactor = 1.0; } catch { }
        tab.Zoom = 1.0;
        FlashZoomBadge("100%");
    }

    void FlashZoomBadge(string label)
    {
        _zoomFlash = true;
        ZoomText.Text = label;
        ZoomBadge.Visibility = Visibility.Visible;
        if (_zoomTimer == null)
        {
            _zoomTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
            _zoomTimer.Tick += (_, _) =>
            {
                _zoomTimer!.Stop();
                _zoomFlash = false;
                if (Active != null) RefreshChrome();
            };
        }
        _zoomTimer.Stop();
        _zoomTimer.Start();
    }

    // ───────────────────────────── find bar ─────────────────────────────

    void OpenFind()
    {
        var a = Active;
        if (a == null || a.Core == null) return;
        FindBar.Visibility = Visibility.Visible;
        Motion.Rise(FindBar, -7, 1.0, 170);
        FindBox.Focus();
        FindBox.SelectAll();
        if (!string.IsNullOrEmpty(FindBox.Text)) _ = StartFindAsync(FindBox.Text, keepSelection: false);
    }

    void CloseFind(bool silent = false, bool focusWeb = true)
    {
        _findTimer.Stop();
        _findBusy = false;
        _findTerm = "";
        var core = Active?.Core;
        if (core != null)
        {
            try { core.Find.Stop(); } catch { }
        }
        FindBar.Visibility = Visibility.Collapsed;
        FindCount.Text = "";
        if (!silent && focusWeb) FocusActiveWeb();
    }

    void FindBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _findTimer.Stop();
        var text = FindBox.Text ?? "";
        if (text.Length == 0)
        {
            _findTerm = "";
            FindCount.Text = "";
            var core = Active?.Core;
            if (core != null) { try { core.Find.Stop(); } catch { } }
            return;
        }
        _findTimer.Start();
    }

    void FindBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) FindPrev();
            else FindNext();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseFind();
        }
    }

    void FindClose_Click(object sender, RoutedEventArgs e) => CloseFind();
    void FindNext_Click(object sender, RoutedEventArgs e) => FindNext();
    void FindPrev_Click(object sender, RoutedEventArgs e) => FindPrev();

    async Task StartFindAsync(string text, bool keepSelection = false)
    {
        var tab = Active;
        var core = tab?.Core;
        if (tab == null || core == null) return;
        var term = text ?? "";
        if (term.Length == 0)
        {
            _findTerm = "";
            FindCount.Text = "";
            try { core.Find.Stop(); } catch { }
            return;
        }
        if (keepSelection && term == _findTerm && core.Find.MatchCount > 0) return;
        if (term == _findTerm && _findBusy) return;

        _findTerm = term;
        _findBusy = true;
        try
        {
            var opts = core.Environment.CreateFindOptions();
            opts.FindTerm = term;
            opts.IsCaseSensitive = false;
            opts.ShouldMatchWord = false;
            opts.ShouldHighlightAllMatches = true;
            opts.SuppressDefaultFindDialog = true;
            await core.Find.StartAsync(opts);
        }
        catch { _findBusy = false; }
    }

    void FindNext()
    {
        var tab = Active;
        var core = tab?.Core;
        if (core == null) return;
        if (FindBar.Visibility != Visibility.Visible) { OpenFind(); return; }
        if (string.IsNullOrEmpty(_findTerm)) { _ = StartFindAsync(FindBox.Text, keepSelection: false); return; }
        try { core.Find.FindNext(); } catch { }
    }

    void FindPrev()
    {
        var tab = Active;
        var core = tab?.Core;
        if (core == null) return;
        if (FindBar.Visibility != Visibility.Visible) return;
        if (string.IsNullOrEmpty(_findTerm)) { _ = StartFindAsync(FindBox.Text, keepSelection: false); return; }
        try { core.Find.FindPrevious(); } catch { }
    }

    void OnFindUpdated(Tab tab)
    {
        if (tab != Active || tab.Core == null) return;
        if (FindBar.Visibility != Visibility.Visible) return;
        _findBusy = false;
        UpdateFindCount(tab.Core);
    }

    void UpdateFindCount(CoreWebView2 core)
    {
        try
        {
            if (string.IsNullOrEmpty(_findTerm)) { FindCount.Text = ""; return; }
            int n = core.Find.MatchCount;
            int i = core.Find.ActiveMatchIndex;
            FindCount.Text = n <= 0 ? "No matches" : (i >= 1 ? $"{i} of {n}" : n.ToString());
        }
        catch { }
    }

    // ───────────────────────────── reading mode ─────────────────────────────

    string ReaderOptsJs()
    {
        using var doc = JsonDocument.Parse(ThemeManager.ThemeJson(S));
        var r = doc.RootElement;
        string G(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        string J(string s) => JsonSerializer.Serialize(s);
        bool serif = !string.Equals(S.LastReaderFont, "sans", StringComparison.OrdinalIgnoreCase);
        int step = Math.Clamp(S.ReaderFontStep, -4, 8);
        return "{bg:" + J(G("bg")) + ",text:" + J(G("text")) + ",body:" + J(G("text")) + ",muted:" + J(G("muted")) +
               ",accent:" + J(G("accent")) + ",accentText:" + J(G("accentText")) + ",panel:" + J(G("panel")) +
               ",fillHover:" + J(G("fillHover")) + ",border:" + J(G("border")) + ",step:" + step + ",serif:" + (serif ? "true" : "false") + "}";
    }

    async Task ToggleReaderAsync()
    {
        var tab = Active;
        var core = tab?.Core;
        if (tab == null || core == null) return;

        if (tab.IsReader)
        {
            try { await core.ExecuteScriptAsync("window.__noxReader && window.__noxReader.exit()"); } catch { }
            if (Active == tab)
            {
                tab.IsReader = false;
                tab.ReaderActive = false;
                RefreshChrome();
                FocusActiveWeb();
            }
            return;
        }

        if (!tab.CanRead) return;

        string result = "null";
        try { result = await core.ExecuteScriptAsync("window.__noxReader ? JSON.stringify(window.__noxReader.enter(" + ReaderOptsJs() + ")) : null"); }
        catch { }
        if (Active != tab || tab.IsDisposed) return;

        // ExecuteScriptAsync returns a JSON-encoded value: a JSON string is therefore double-encoded.
        if (result.Contains("\\\"ok\\\":true", StringComparison.Ordinal) || result.Contains("\"ok\":true", StringComparison.Ordinal))
        {
            tab.IsReader = true;
            tab.ReaderActive = true;
            RefreshChrome();
            FocusActiveWeb();
        }
        else if (result.Contains("short", StringComparison.Ordinal))
        {
            ShowToast("Not enough article text on this page for reading mode");
        }
        else
        {
            ShowToast("No article was found on this page");
        }
    }

    void BtnReader_Click(object sender, RoutedEventArgs e) => _ = ToggleReaderAsync();
}
