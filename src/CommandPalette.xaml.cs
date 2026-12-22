using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Noxium;

public class PaletteItem
{
    public string IconName { get; set; } = "Search";
    public string Title { get; set; } = "";
    public string Sub { get; set; } = "";
    public string KindLabel { get; set; } = "";
    public string DedupeKey { get; set; } = "";
    public int Score { get; set; }
    public Action? Run { get; set; }
}

/// <summary>Spotlight-style command bar: tabs, commands, spaces, bookmarks, history and web search in one box.</summary>
public partial class CommandPalette : Window
{
    readonly MainWindow _owner;
    List<PaletteItem> _items = new();
    bool _executed;

    record Cmd(string Id, string Title, string Hint, string Shortcut, string Icon, string Keywords);

    static readonly Cmd[] Commands =
    {
        new("new-tab", "New tab", "Open a fresh tab", "Ctrl+T", "Plus", "create open tab window"),
        new("new-space", "New space…", "Start a separate space for tabs and cookies", "", "Layers", "create space workspace profile"),
        new("split", "Toggle split view", "Show two tabs side by side", "Alt+Shift+N", "Columns2", "split view side by side dual pane"),
        new("reader", "Toggle reading mode", "Strip a page down to its article", "Ctrl+Shift+R", "BookOpen", "reader reading mode article distraction"),
        new("notes", "Toggle notes", "Write a note for the current site", "Ctrl+Shift+N", "NotebookPen", "notes notepad write memo"),
        new("glance", "Preview this page in Glance", "Peek at the current page in the side panel", "", "Eye", "glance preview peek side panel"),
        new("find", "Find in page", "Search the text of the current page", "Ctrl+F", "Search", "find search text page"),
        new("bookmark", "Bookmark this page", "Save or remove the current page", "Ctrl+D", "Star", "bookmark star save favorite"),
        new("bookmarks-bar", "Toggle bookmarks bar", "Show or hide the bar under the toolbar", "Ctrl+Shift+B", "Bookmark", "bookmarks bar show hide"),
        new("history", "Open history", "See pages you've visited", "Ctrl+H", "History", "history visited pages"),
        new("bookmarks", "Open bookmarks", "Manage saved links", "Ctrl+Shift+O", "Bookmark", "bookmarks saved links manager"),
        new("downloads", "Open downloads", "See files you've downloaded", "Ctrl+J", "Download", "downloads files"),
        new("extensions", "Open extensions", "Install and manage browser extensions", "", "Blocks", "extensions addons plugins chrome web store"),
        new("sidebar", "Fold or expand sidebar", "Give the page more room", "Ctrl+Shift+S", "PanelLeftClose", "sidebar fold collapse expand hide"),
        new("mute", "Mute or unmute this tab", "Silence audio in the current tab", "Ctrl+Shift+M", "Volume2", "mute audio sound silence"),
        new("reload", "Reload page", "Load the page again", "Ctrl+R", "RefreshCw", "reload refresh"),
        new("reload-hard", "Reload ignoring cache", "Fetch everything fresh from the site", "Shift+F5", "RefreshCw", "hard reload cache bypass"),
        new("back", "Go back", "Previous page in this tab", "Alt+←", "ArrowLeft", "back previous history"),
        new("forward", "Go forward", "Next page in this tab", "Alt+→", "ArrowRight", "forward next"),
        new("zoom-in", "Zoom in", "Make pages larger", "Ctrl+=", "ZoomIn", "zoom in bigger larger"),
        new("zoom-out", "Zoom out", "Make pages smaller", "Ctrl+-", "ZoomOut", "zoom out smaller"),
        new("zoom-reset", "Actual size", "Reset page zoom to 100%", "Ctrl+0", "RotateCcw", "zoom reset actual size 100"),
        new("print", "Print page…", "Open the print dialog", "Ctrl+P", "FileText", "print paper pdf"),
        new("devtools", "Developer tools", "Inspect the current page", "F12", "SlidersHorizontal", "devtools developer inspect console"),
        new("settings", "Open settings", "Appearance, privacy, downloads", "Ctrl+,", "Settings", "settings preferences options"),
        new("clear-data", "Clear browsing data…", "History, cookies, cache and more", "Ctrl+Shift+Del", "Eraser", "clear delete erase history cookies cache"),
        new("about", "About Noxium", "Version and credits", "", "Info", "about version info credits"),
    };

    public CommandPalette(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        Owner = owner;
        Width = 680;

        var wa = SystemParameters.WorkArea;
        double left = owner.Left + (owner.ActualWidth - Width) / 2;
        double top = owner.Top + 92;
        if (wa.Width > 0)
        {
            left = Math.Clamp(left, wa.Left + 16, Math.Max(wa.Left + 16, wa.Right - Width - 16));
            top = Math.Clamp(top, wa.Top + 16, Math.Max(wa.Top + 16, wa.Bottom - 320));
        }
        Left = left;
        Top = top;

        Rebuild();
    }

    void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Motion.Rise(Card, 12, 0.98, 190);
        Activate();
        try { QueryBox.Focus(); Keyboard.Focus(QueryBox); } catch { }
    }

    void Window_Deactivated(object? sender, EventArgs e)
    {
        if (!_executed) Close();
    }

    // ───────────────────────────── building results ─────────────────────────────

    void QueryBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        Rebuild();
    }

    void Rebuild()
    {
        var q = (QueryBox.Text ?? "").Trim();
        Placeholder.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var items = q.Length == 0 ? BuildDefault() : BuildSearch(q);
        _items = items;
        ResultList.ItemsSource = items;
        ResultList.SelectedIndex = items.Count > 0 ? 0 : -1;
        EmptyBox.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ResultList.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (items.Count > 0) ResultList.ScrollIntoView(items[0]);
    }

    List<PaletteItem> BuildDefault()
    {
        var list = new List<PaletteItem>();
        var space = _owner.CurrentSpace;

        if (space != null)
        {
            foreach (var t in space.Tabs.Take(8))
            {
                if (t.IsDisposed) continue;
                var tab = t;
                var isActive = tab == _owner.ActiveTabRef;
                var isSplit = tab == _owner.SplitTabRef;
                list.Add(new PaletteItem
                {
                    IconName = TabIcon(tab),
                    Title = TabTitle(tab),
                    Sub = isActive ? "Current tab" : (tab.IsNewTab ? "New tab" : tab.Url),
                    KindLabel = isSplit ? "SPLIT" : (isActive ? "CURRENT" : "TAB"),
                    Run = () => _owner.PaletteActivateTab(tab),
                });
            }
        }

        foreach (var c in Commands) list.Add(CommandItem(c));

        foreach (var sp in _owner.AllSpaces)
        {
            if (sp == space) continue;
            var target = sp;
            list.Add(new PaletteItem
            {
                IconName = "Layers",
                Title = target.Name,
                Sub = $"{target.Tabs.Count(t => !t.IsDisposed)} tab{(target.Tabs.Count(t => !t.IsDisposed) == 1 ? "" : "s")} · Switch space",
                KindLabel = "SPACE",
                Run = () => _owner.PaletteSwitchSpace(target),
            });
        }

        foreach (var b in _owner.AllBookmarks.Take(5))
        {
            var url = b.Url;
            list.Add(new PaletteItem
            {
                IconName = "Bookmark",
                Title = string.IsNullOrWhiteSpace(b.Title) ? Tab.PrettyHost(b.Url) : b.Title,
                Sub = b.Url,
                KindLabel = "BOOKMARK",
                Run = () => _owner.PaletteNavigate(url),
            });
        }

        foreach (var h in _owner.AllHistory.Take(5))
        {
            var url = h.Url;
            list.Add(new PaletteItem
            {
                IconName = "History",
                Title = string.IsNullOrWhiteSpace(h.Title) ? Tab.PrettyHost(h.Url) : h.Title,
                Sub = h.Url,
                KindLabel = "HISTORY",
                Run = () => _owner.PaletteNavigate(url),
            });
        }

        return list;
    }

    List<PaletteItem> BuildSearch(string q)
    {
        var scored = new List<PaletteItem>();
        var space = _owner.CurrentSpace;

        // tabs
        if (space != null)
        {
            foreach (var t in space.Tabs)
            {
                if (t.IsDisposed || t == _owner.ActiveTabRef) continue;
                var tab = t;
                int s = Score(TabTitle(tab) + " " + tab.Url, q);
                if (s < 0) continue;
                scored.Add(new PaletteItem
                {
                    IconName = TabIcon(tab),
                    Title = TabTitle(tab),
                    Sub = tab.IsNewTab ? "Switch to tab" : tab.Url,
                    KindLabel = "TAB",
                    Score = s + 30,
                    Run = () => _owner.PaletteActivateTab(tab),
                });
            }
        }

        // commands
        foreach (var c in Commands)
        {
            int s = Score(c.Title + " " + c.Keywords, q);
            if (s < 0) continue;
            var it = CommandItem(c);
            it.Score = s + 20;
            scored.Add(it);
        }

        // other spaces
        foreach (var sp in _owner.AllSpaces)
        {
            if (sp == space) continue;
            var target = sp;
            int s = Score(sp.Name, q);
            if (s < 0) continue;
            scored.Add(new PaletteItem
            {
                IconName = "Layers",
                Title = target.Name,
                Sub = "Switch space",
                KindLabel = "SPACE",
                Score = s,
                Run = () => _owner.PaletteSwitchSpace(target),
            });
        }

        // bookmarks
        foreach (var b in _owner.AllBookmarks)
        {
            int s = Score((b.Title ?? "") + " " + b.Url, q);
            if (s < 0) continue;
            var url = b.Url;
            scored.Add(new PaletteItem
            {
                IconName = "Bookmark",
                Title = string.IsNullOrWhiteSpace(b.Title) ? Tab.PrettyHost(b.Url) : b.Title,
                Sub = b.Url,
                KindLabel = "BOOKMARK",
                Score = s,
                DedupeKey = DedupeOf(b.Url),
                Run = () => _owner.PaletteNavigate(url),
            });
        }

        // history
        foreach (var h in _owner.AllHistory.Take(400))
        {
            int s = Score((h.Title ?? "") + " " + h.Url, q);
            if (s < 0) continue;
            var url = h.Url;
            scored.Add(new PaletteItem
            {
                IconName = "History",
                Title = string.IsNullOrWhiteSpace(h.Title) ? Tab.PrettyHost(h.Url) : h.Title,
                Sub = h.Url,
                KindLabel = "HISTORY",
                Score = s - 5,
                DedupeKey = DedupeOf(h.Url),
                Run = () => _owner.PaletteNavigate(url),
            });
        }

        // best matches first; on ties keep tabs > commands > spaces > bookmarks > history (stable order)
        var ordered = scored.OrderByDescending(x => x.Score).ToList();

        var limits = new Dictionary<string, int>
        {
            ["TAB"] = 4, ["COMMAND"] = 6, ["SPACE"] = 2, ["BOOKMARK"] = 4, ["HISTORY"] = 4,
        };
        var counts = new Dictionary<string, int>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<PaletteItem>();

        bool urlLike = LooksLikeAddress(q);
        if (urlLike)
        {
            list.Add(new PaletteItem
            {
                IconName = "Globe",
                Title = q,
                Sub = "Open address in this tab",
                KindLabel = "OPEN",
                Run = () => _owner.PaletteNavigate(q),
            });
        }

        foreach (var it in ordered)
        {
            var kind = it.KindLabel;
            counts.TryGetValue(kind, out var n);
            if (n >= limits.GetValueOrDefault(kind, 4)) continue;
            if (it.DedupeKey.Length > 0 && !seen.Add(it.DedupeKey)) continue;
            counts[kind] = n + 1;
            list.Add(it);
        }

        if (!urlLike)
        {
            list.Add(new PaletteItem
            {
                IconName = "Search",
                Title = $"Search {_owner.SearchEngineName} for “{q}”",
                Sub = "Press Enter to search the web",
                KindLabel = "SEARCH",
                Run = () => _owner.PaletteNavigate(q),
            });
        }

        return list;
    }

    PaletteItem CommandItem(Cmd c)
    {
        return new PaletteItem
        {
            IconName = c.Icon,
            Title = c.Title,
            Sub = string.IsNullOrEmpty(c.Shortcut) ? c.Hint : $"{c.Hint}  ·  {c.Shortcut}",
            KindLabel = "COMMAND",
            Run = () => _owner.PaletteRun(c.Id),
        };
    }

    static string TabTitle(Tab t)
    {
        if (t.IsNewTab) return "New tab";
        return string.IsNullOrWhiteSpace(t.Title) ? Tab.PrettyHost(t.Url) : t.Title;
    }

    static string TabIcon(Tab t)
    {
        if (t.IsNewTab) return "Plus";
        if (t.IsInternal)
        {
            var u = t.Url.ToLowerInvariant();
            if (u.Contains("bookmarks")) return "Bookmark";
            if (u.Contains("downloads")) return "Download";
            return "History";
        }
        return "PanelTop";
    }

    static string DedupeOf(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        var u = url.Trim();
        int hash = u.IndexOf('#');
        if (hash >= 0) u = u[..hash];
        return u.TrimEnd('/').ToLowerInvariant();
    }

    static bool LooksLikeAddress(string q)
    {
        if (q.Length == 0 || q.Contains(' ')) return false;
        if (q.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || q.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return true;
        if (q.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        return q.Contains('.') && !q.EndsWith('.') && q.IndexOf('.') > 0;
    }

    /// <summary>Substring match scores highest; otherwise an in-order (fuzzy) subsequence match. -1 = no match.</summary>
    static int Score(string text, string q)
    {
        if (string.IsNullOrEmpty(q)) return 1;
        if (string.IsNullOrEmpty(text)) return -1;
        text = text.ToLowerInvariant();
        q = q.ToLowerInvariant();

        int idx = text.IndexOf(q, StringComparison.Ordinal);
        if (idx >= 0)
        {
            bool boundary = idx == 0 || text[idx - 1] == ' ' || text[idx - 1] == '-' || text[idx - 1] == '/' || text[idx - 1] == ':' || text[idx - 1] == '.';
            return 1000 - idx * 4 - Math.Min(180, text.Length) + (idx == 0 ? 160 : 0) + (boundary ? 60 : 0) + (text.StartsWith(q + " ") ? 120 : 0) + (text == q ? 400 : 0);
        }

        int ti = 0, score = 0, streak = 0, first = -1;
        foreach (var ch in q)
        {
            if (ch == ' ') continue;
            int found = -1;
            for (int i = ti; i < text.Length; i++)
            {
                if (text[i] == ch) { found = i; break; }
            }
            if (found < 0) return -1;
            if (first < 0) first = found;
            bool boundary = found == 0 || text[found - 1] == ' ' || text[found - 1] == '-' || text[found - 1] == ':' || text[found - 1] == '/' || text[found - 1] == '.';
            score += 10 + (streak > 0 ? 8 : 0) + (boundary ? 14 : 0);
            streak = found == ti ? streak + 1 : 0;
            ti = found + 1;
        }
        score -= first * 2 + Math.Min(24, text.Length / 4);
        return Math.Max(1, score);
    }

    // ───────────────────────────── interaction ─────────────────────────────

    void QueryBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                MoveSelection(+1);
                e.Handled = true;
                break;
            case Key.Up:
                MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.PageDown:
                MoveSelection(+6);
                e.Handled = true;
                break;
            case Key.PageUp:
                MoveSelection(-6);
                e.Handled = true;
                break;
            case Key.Enter:
                ExecuteSelected();
                e.Handled = true;
                break;
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
        }
    }

    void MoveSelection(int delta)
    {
        int n = _items.Count;
        if (n == 0) return;
        int i = ResultList.SelectedIndex;
        i = ((i < 0 ? 0 : i) + delta) % n;
        if (i < 0) i += n;
        ResultList.SelectedIndex = i;
        ResultList.ScrollIntoView(_items[i]);
    }

    void ResultList_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Released) return;
        var lbi = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        if (lbi != null && !lbi.IsSelected) lbi.IsSelected = true;
    }

    void ResultList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var lbi = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
        if (lbi?.DataContext is PaletteItem)
        {
            ResultList.SelectedItem = lbi.DataContext;
            ExecuteSelected();
            e.Handled = true;
        }
    }

    void ExecuteSelected()
    {
        if (_executed) return;
        if (ResultList.SelectedItem is not PaletteItem item) return;
        _executed = true;
        var run = item.Run;
        Close();
        if (run != null) Dispatcher.BeginInvoke(new Action(() => { try { run(); } catch { } }));
    }

    static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }
}
