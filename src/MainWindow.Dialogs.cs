using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace Noxium;

// Secondary windows (settings, command palette, clear-data) and the hooks they call back into.
public partial class MainWindow
{
    CommandPalette? _palette;

    // ───────────────────────────── accessors for the palette ─────────────────────────────

    internal Store StoreRef => _store;
    internal Settings SettingsRef => S;
    internal Space CurrentSpace => _space;
    internal Tab? ActiveTabRef => Active;
    internal Tab? SplitTabRef => Split;
    internal IReadOnlyList<Space> AllSpaces => _store.Spaces;
    internal IReadOnlyList<Bookmark> AllBookmarks => _store.Bookmarks;
    internal IReadOnlyList<HistoryEntry> AllHistory => _store.History;
    internal string SearchEngineName => SearchEngines.Get(S.SearchEngine).Name;

    internal void Toast(string text, int ms = 2200) => ShowToast(text, ms);

    // ───────────────────────────── toolbar buttons wired here ─────────────────────────────

    void BtnSplit_Click(object sender, RoutedEventArgs e) => _ = ToggleSplitAsync();
    void BtnSettings_Click(object sender, RoutedEventArgs e) => OpenSettings();

    // ───────────────────────────── settings window ─────────────────────────────

    void OpenSettings(string tab = "general")
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(_store, ApplySettingChange, OpenClearData, OpenBlocklistFile, ReloadBlocklist, OpenImportBookmarks)
            {
                Owner = this,
            };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }
        _settingsWindow.ShowTab(tab);
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    // ───────────────────────────── bookmarks import tab ─────────────────────────────

    /// <summary>Opened from Settings → General → Import bookmarks… as a full tab, never a modal window.</summary>
    void OpenImportBookmarks()
    {
        if (_closing) return;
        CloseSuggestions();
        try { _settingsWindow?.Close(); } catch { }
        var a = Active;
        if (a != null && a.IsNewTab && !a.IsDisposed)
        {
            _ = NavigateTabAsync(a, "noxium://import");
            FocusActiveWeb();
        }
        else
        {
            _ = CreateNewTabAsync("noxium://import");
        }
    }

    internal void OpenBlocklistFile()
    {
        var path = Path.Combine(_store.DataDir, "blocklist.txt");
        try
        {
            if (!File.Exists(path))
            {
                File.WriteAllText(path,
                    "# Noxium user blocklist\r\n" +
                    "# One host per line. Subdomains of a listed host are blocked too.\r\n" +
                    "# Lines starting with # are ignored. Save the file, then choose \"Reload blocklist\".\r\n" +
                    "# Example:\r\n" +
                    "# ads.example.com\r\n");
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe", "\"" + path + "\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowToast("Couldn't open blocklist.txt — " + ex.Message, 3200);
        }
    }

    internal void ReloadBlocklist()
    {
        Blocklist.ReloadUserList(_store.DataDir);
        ShowToast($"Blocklist reloaded — {Blocklist.Count:N0} hosts");
    }

    // ───────────────────────────── command palette ─────────────────────────────

    void OpenPalette()
    {
        if (_palette != null)
        {
            try { _palette.Close(); } catch { }
            _palette = null;
            return;
        }
        if (!_loaded || _closing) return;
        CloseSuggestions();
        var p = new CommandPalette(this);
        _palette = p;
        p.Closed += (_, _) => { if (_palette == p) _palette = null; };
        p.Show();
    }

    internal void PaletteActivateTab(Tab t)
    {
        if (t == null || t.IsDisposed) return;
        _ = ActivateTabAsync(t, exitSplit: true, focusWeb: true);
    }

    internal void PaletteSwitchSpace(Space sp)
    {
        if (sp != null) _ = SwitchSpaceAsync(sp);
    }

    internal void PaletteNavigate(string raw)
    {
        if (!string.IsNullOrWhiteSpace(raw)) _ = NavigateActiveInputAsync(raw);
    }

    internal void PaletteRun(string id)
    {
        switch (id)
        {
            case "new-tab": _ = CreateNewTabAsync("", focusAddress: true); break;
            case "new-space": CreateSpaceDialog(); break;
            case "split": _ = ToggleSplitAsync(); break;
            case "reader": _ = ToggleReaderAsync(); break;
            case "notes": ToggleNotes(); break;
            case "glance": if (Active != null && Active.IsWeb) _ = OpenGlanceAsync(Active.Url); break;
            case "find": OpenFind(); break;
            case "reload": ReloadActive(false); break;
            case "reload-hard": ReloadActive(true); break;
            case "back": GoBackActive(); break;
            case "forward": GoForwardActive(); break;
            case "history": OpenInternal("history"); break;
            case "bookmarks": OpenInternal("bookmarks"); break;
            case "downloads": OpenInternal("downloads"); break;
            case "extensions": OpenInternal("extensions"); break;
            case "bookmark": ToggleBookmark(); break;
            case "bookmarks-bar":
                S.ShowBookmarksBar = !S.ShowBookmarksBar;
                ApplySettingChange();
                ShowToast(S.ShowBookmarksBar ? "Bookmarks bar shown" : "Bookmarks bar hidden");
                break;
            case "sidebar": ToggleSidebarFold(); break;
            case "mute": if (Active != null) ToggleMute(Active); break;
            case "zoom-in": ZoomBy(+0.1); break;
            case "zoom-out": ZoomBy(-0.1); break;
            case "zoom-reset": ZoomReset(); break;
            case "print": PrintActive(); break;
            case "devtools": OpenDevToolsActive(); break;
            case "settings": OpenSettings(); break;
            case "clear-data": OpenClearData(); break;
            case "about": ShowAbout(); break;
        }
    }

    // ───────────────────────────── clear browsing data ─────────────────────────────

    void OpenClearData()
    {
        Window owner = _settingsWindow != null && _settingsWindow.IsVisible ? (Window)_settingsWindow : this;
        var win = new ClearDataWindow(this) { Owner = owner };
        win.ShowDialog();
    }

    /// <summary>
    /// Clears cookies / site data and/or cache. Spaces whose engine is running are cleared through
    /// WebView2's profile API; spaces that are not running simply have their profile folder removed.
    /// Returns the number of spaces touched.
    /// </summary>
    internal async Task<int> ClearWebDataAsync(bool cookies, bool cache)
    {
        if (!cookies && !cache) return 0;

        CoreWebView2BrowsingDataKinds kinds = 0;
        if (cookies)
        {
            kinds |= CoreWebView2BrowsingDataKinds.Cookies
                   | CoreWebView2BrowsingDataKinds.AllDomStorage
                   | CoreWebView2BrowsingDataKinds.IndexedDb
                   | CoreWebView2BrowsingDataKinds.WebSql
                   | CoreWebView2BrowsingDataKinds.FileSystems
                   | CoreWebView2BrowsingDataKinds.ServiceWorkers
                   | CoreWebView2BrowsingDataKinds.GeneralAutofill
                   | CoreWebView2BrowsingDataKinds.PasswordAutosave;
        }
        if (cache)
        {
            kinds |= CoreWebView2BrowsingDataKinds.DiskCache
                   | CoreWebView2BrowsingDataKinds.CacheStorage;
        }

        int touched = 0;
        foreach (var sp in _store.Spaces.ToList())
        {
            CoreWebView2? core = sp.Tabs.Select(t => t.Core).FirstOrDefault(c => c != null);
            if (core == null && _glanceSpaceId == sp.Id) core = _glanceCore;
            if (core != null)
            {
                try
                {
                    await core.Profile.ClearBrowsingDataAsync(kinds);
                    touched++;
                }
                catch { }
            }
            else
            {
                try
                {
                    var dir = Path.Combine(_store.WebDataDir, sp.Id);
                    if (Directory.Exists(dir)) { Directory.Delete(dir, true); touched++; }
                }
                catch { /* files locked by a lingering runtime process are left for next launch */ }
            }
        }
        return touched;
    }

    internal void AfterDataCleared()
    {
        RefreshStarIcon();
        RefreshBookmarksBar();
        RefreshLocalPages();
        SaveStateSoon();
        _settingsWindow?.RefreshFromSettings();
    }

    // ───────────────────────────── eager restore ─────────────────────────────

    /// <summary>When "Keep background tabs asleep" is off, load all restored tabs after startup.</summary>
    internal async Task PreloadRestoredTabsAsync()
    {
        if (S.LazyRestore || !S.RestoreSession) return;
        foreach (var sp in _store.Spaces.ToList())
        {
            foreach (var t in sp.Tabs.ToList())
            {
                if (_closing) return;
                if (t.IsDisposed || t == sp.ActiveTab || t == sp.SplitTab) continue;
                try { await EnsureLoadedAsync(t); } catch { /* a broken tab must not stop the rest */ }
            }
        }
    }
}
