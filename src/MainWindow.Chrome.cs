using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Noxium;

public class SuggestionItem
{
    public string IconName { get; set; } = "Search";
    public string Title { get; set; } = "";
    public string Sub { get; set; } = "";
    public string KindLabel { get; set; } = "";
    public string Value { get; set; } = "";
    public string Action { get; set; } = "nav";    // nav | search | tab
    public Tab? Tab { get; set; }
}

// The omnibox: input resolution, suggestions popup and navigation helpers.
public partial class MainWindow
{
    Popup _suggPopup = null!;
    ListBox _suggList = null!;
    readonly List<SuggestionItem> _sugg = new();
    int _suggIndex = -1;
    bool _addrSyncing;

    // ───────────────────────────── popup setup ─────────────────────────────

    void SetupSuggestionPopup()
    {
        _suggList = new ListBox
        {
            Style = (Style)FindResource("CleanList"),
            ItemTemplate = (DataTemplate)FindResource("SuggestionTemplate"),
            Focusable = false,
            MaxHeight = 388,
            Margin = new Thickness(0),
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(_suggList, ScrollBarVisibility.Disabled);
        _suggList.PreviewMouseLeftButtonDown += SuggList_PreviewMouseLeftButtonDown;

        var card = new Border
        {
            Background = ThemeManager.Get("Panel"),
            BorderBrush = ThemeManager.Get("Border"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(5),
            Margin = new Thickness(14),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.20, Color = Colors.Black },
            Child = _suggList,
        };
        var root = new Grid { Margin = new Thickness(14) };
        root.Margin = new Thickness(0);
        // The card's own margin reserves space inside the popup for the shadow.
        card.Margin = new Thickness(14);
        root.Children.Add(card);

        _suggPopup = new Popup
        {
            PlacementTarget = AddressWrap,
            Placement = PlacementMode.Bottom,
            HorizontalOffset = -14,
            VerticalOffset = 2,
            AllowsTransparency = true,
            StaysOpen = false,
            Focusable = false,
            PopupAnimation = S.ReduceMotion ? PopupAnimation.None : PopupAnimation.Fade,
            Child = root,
        };
    }

    // ───────────────────────────── input resolution ─────────────────────────────

    static bool LooksLikeUrl(string q, out string url)
    {
        url = "";
        if (q.Length == 0 || q.Any(char.IsWhiteSpace)) return false;
        if (q.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || q.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            url = q;
            return true;
        }
        var lower = q.ToLowerInvariant();
        if (lower.StartsWith("localhost") || lower.StartsWith("127.0.0.1") || lower.StartsWith("192.168.") ||
            lower.StartsWith("10.") || lower.StartsWith("[::1]"))
        {
            url = "http://" + q;
            return true;
        }
        int slash = q.IndexOf('/');
        var hostPart = slash >= 0 ? q[..slash] : q;
        int qm = hostPart.IndexOf('?');
        if (qm >= 0) hostPart = hostPart[..qm];
        int colon = hostPart.IndexOf(':');
        var host = colon >= 0 ? hostPart[..colon] : hostPart;
        if (host.Length == 0) return false;
        if (!host.Contains('.')) return false;
        var labels = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (labels.Length < 2) return false;
        if (labels.Any(l => l.Length == 0 || l.StartsWith('-') || l.EndsWith('-'))) return false;
        var tld = labels[^1];
        bool allDigits = labels.All(l => l.All(char.IsDigit));
        bool tldOk = tld.Length >= 2 && tld.All(char.IsLetter);
        if (!allDigits && !tldOk) return false;
        url = "https://" + q;
        return true;
    }

    static bool HasWebScheme(string q) =>
        q.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        q.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
        q.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ||
        q.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
        q.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
        q.StartsWith("view-source:", StringComparison.OrdinalIgnoreCase) ||
        q.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase);

    string SearchUrlFor(string q) =>
        SearchEngines.Get(S.SearchEngine).UrlTemplate.Replace("{q}", Uri.EscapeDataString(q));

    /// <summary>Turns whatever the user typed into a logical tab URL ("" = new tab, "noxium://…" or http(s)://…).</summary>
    string ResolveInput(string raw)
    {
        var q = (raw ?? "").Trim();
        if (q.Length == 0) return "";

        if (q.StartsWith("noxium://", StringComparison.OrdinalIgnoreCase))
        {
            var sec = q[9..].Trim('/').ToLowerInvariant();
            return sec switch
            {
                "" or "newtab" => "",
                "bookmarks" => "noxium://bookmarks",
                "downloads" => "noxium://downloads",
                "extensions" => "noxium://extensions",
                "setup" or "welcome" => "noxium://setup",
                "import" => "noxium://import",
                _ => "noxium://history",
            };
        }

        if (HasWebScheme(q)) return q;
        if (Bangs.TryResolve(q, out var bangUrl, out _)) return bangUrl;
        if (LooksLikeUrl(q, out var url)) return url;
        return SearchUrlFor(q);
    }

    // ───────────────────────────── suggestions ─────────────────────────────

    List<SuggestionItem> BuildSuggestions(string raw)
    {
        var q = (raw ?? "").Trim();
        var list = new List<SuggestionItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(SuggestionItem s)
        {
            var key = s.Action + "|" + s.Value;
            if (s.Value.Length == 0 || !seen.Add(key) || list.Count >= 9) return;
            list.Add(s);
        }

        var eng = SearchEngines.Get(S.SearchEngine);

        if (q.Length == 0)
        {
            foreach (var t in _space.Tabs.Where(t => t != Active).Take(5))
            {
                Add(new SuggestionItem
                {
                    IconName = "PanelTop",
                    Title = string.IsNullOrWhiteSpace(t.Title) ? "New tab" : t.Title,
                    Sub = t.IsNewTab ? "Switch to tab" : t.Url,
                    KindLabel = "TAB",
                    Action = "tab",
                    Tab = t,
                    Value = "tab:" + t.Id,
                });
            }
            foreach (var h in _store.History.Take(6))
            {
                var host = Tab.PrettyHost(h.Url);
                Add(new SuggestionItem
                {
                    IconName = "History",
                    Title = string.IsNullOrWhiteSpace(h.Title) ? host : h.Title,
                    Sub = h.Url,
                    KindLabel = RelativeTime(h.VisitedAt),
                    Action = "nav",
                    Value = h.Url,
                });
            }
            return list;
        }

        if (q[0] == '!')
        {
            // Local !bangs: offered straight from the built-in table, no remote lookup.
            int sp = q.IndexOfAny(new[] { ' ', '\t' });
            var trigger = sp < 0 ? q[1..] : q[1..sp];
            var rest = sp < 0 ? "" : q[(sp + 1)..].Trim();
            var matches = Bangs.Matching(trigger).ToList();
            var exact = matches.FirstOrDefault(b => b.Trigger.Equals(trigger, StringComparison.OrdinalIgnoreCase));
            if (exact != null && rest.Length > 0)
            {
                Add(new SuggestionItem
                {
                    IconName = "Search",
                    Title = rest,
                    Sub = $"Search {exact.Name} with !{exact.Trigger}",
                    KindLabel = "BANG",
                    Action = "nav",
                    Value = q,
                });
            }
            foreach (var b in matches)
            {
                var isExact = b == exact;
                Add(new SuggestionItem
                {
                    IconName = "Globe",
                    Title = isExact ? (rest.Length > 0 ? rest : b.Name) : "!" + b.Trigger,
                    Sub = isExact
                        ? $"!{b.Trigger} — {(rest.Length > 0 ? "search " + b.Name : "open " + b.Name)}"
                        : $"{b.Name} — !{b.Trigger}",
                    KindLabel = "BANG",
                    Action = "nav",
                    Value = rest.Length > 0 && isExact ? q : "!" + b.Trigger,
                });
            }
            if (list.Count > 0) return list;
        }

        if (q.StartsWith("noxium://", StringComparison.OrdinalIgnoreCase))
        {
            var resolved = ResolveInput(q);
            Add(new SuggestionItem
            {
                IconName = "Sparkles",
                Title = resolved.Length == 0 ? "New tab" : resolved,
                Sub = "Noxium page",
                KindLabel = "OPEN",
                Action = "nav",
                Value = q,
            });
        }
        else if (LooksLikeUrl(q, out var direct))
        {
            Add(new SuggestionItem
            {
                IconName = "Globe",
                Title = q,
                Sub = "Open address",
                KindLabel = "OPEN",
                Action = "nav",
                Value = direct,
            });
        }
        else
        {
            Add(new SuggestionItem
            {
                IconName = "Search",
                Title = q,
                Sub = "Search with " + eng.Name,
                KindLabel = "SEARCH",
                Action = "search",
                Value = q,
            });

            if (!q.Any(char.IsWhiteSpace) && q.Length >= 3 && q.All(c => char.IsLetterOrDigit(c) || c == '-'))
            {
                var guessed = q.Contains('.') ? q : q + ".com";
                Add(new SuggestionItem
                {
                    IconName = "Globe",
                    Title = guessed,
                    Sub = "Go to site",
                    KindLabel = "OPEN",
                    Action = "nav",
                    Value = "https://" + guessed,
                });
            }
        }

        // open tabs
        foreach (var t in _space.Tabs)
        {
            if (t == Active) continue;
            var title = t.Title ?? "";
            var url = t.Url ?? "";
            if (title.Contains(q, StringComparison.OrdinalIgnoreCase) || url.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                Add(new SuggestionItem
                {
                    IconName = "PanelTop",
                    Title = string.IsNullOrWhiteSpace(title) ? "New tab" : title,
                    Sub = t.IsNewTab ? "Switch to tab" : t.Url,
                    KindLabel = "TAB",
                    Action = "tab",
                    Tab = t,
                    Value = "tab:" + t.Id,
                });
            }
        }

        // bookmarks
        foreach (var b in _store.Bookmarks
                     .Where(b => (b.Title ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) || (b.Url ?? "").Contains(q, StringComparison.OrdinalIgnoreCase))
                     .Take(3))
        {
            var host = Tab.PrettyHost(b.Url);
            Add(new SuggestionItem
            {
                IconName = "Bookmark",
                Title = string.IsNullOrWhiteSpace(b.Title) ? host : b.Title,
                Sub = b.Url,
                KindLabel = "SAVED",
                Action = "nav",
                Value = b.Url,
            });
        }

        // history
        foreach (var h in _store.History
                     .Where(h => (h.Title ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) || (h.Url ?? "").Contains(q, StringComparison.OrdinalIgnoreCase))
                     .Take(5))
        {
            var host = Tab.PrettyHost(h.Url);
            Add(new SuggestionItem
            {
                IconName = "History",
                Title = string.IsNullOrWhiteSpace(h.Title) ? host : h.Title,
                Sub = h.Url,
                KindLabel = RelativeTime(h.VisitedAt),
                Action = "nav",
                Value = h.Url,
            });
        }

        return list;
    }

    void UpdateSuggestions()
    {
        var list = BuildSuggestions(AddressBox.Text ?? "");
        _sugg.Clear();
        _sugg.AddRange(list);
        _suggIndex = -1;
        _suggList.ItemsSource = null;
        _suggList.ItemsSource = _sugg;
        if (_sugg.Count == 0)
        {
            CloseSuggestions();
            return;
        }
        if (!_suggPopup.IsOpen) OpenSuggestions();
    }

    void OpenSuggestions()
    {
        double w = AddressWrap.ActualWidth;
        if (w < 40) return;
        _suggPopup.Width = w + 28;
        _suggPopup.IsOpen = true;
    }

    void CloseSuggestions()
    {
        if (_suggPopup != null && _suggPopup.IsOpen) _suggPopup.IsOpen = false;
        _suggIndex = -1;
        if (_suggList != null) _suggList.SelectedIndex = -1;
    }

    void MoveSuggestion(int delta)
    {
        if (_sugg.Count == 0) return;
        if (_suggIndex < 0) _suggIndex = delta > 0 ? 0 : _sugg.Count - 1;
        else _suggIndex = (_suggIndex + delta + _sugg.Count) % _sugg.Count;
        _suggList.SelectedIndex = _suggIndex;
        _suggList.ScrollIntoView(_sugg[_suggIndex]);
    }

    void SuggList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var item = FindVisualParent<ListBoxItem>(e.OriginalSource as DependencyObject);
        if (item?.DataContext is SuggestionItem s)
        {
            e.Handled = true;
            AcceptSuggestion(s);
        }
    }

    void AcceptSuggestion(SuggestionItem s)
    {
        CloseSuggestions();
        if (s.Action == "tab" && s.Tab != null)
        {
            if (s.Tab.IsDisposed) return;
            _ = ActivateTabAsync(s.Tab, exitSplit: true);
            return;
        }
        _ = NavigateActiveInputAsync(s.Value);
    }

    // ───────────────────────────── address box events ─────────────────────────────

    void AddressBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        AddressBox.SelectAll();
        AddressPlaceholder.Visibility = Visibility.Collapsed;
    }

    void AddressBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (AddressBox.IsKeyboardFocusWithin) return;
            if (_suggPopup != null && _suggPopup.IsOpen && (_suggPopup.IsMouseOver || _suggList.IsKeyboardFocusWithin || _suggList.IsMouseOver)) return;
            CloseSuggestions();
            var a = Active;
            AddressPlaceholder.Visibility = (a != null && a.IsNewTab && string.IsNullOrEmpty(AddressBox.Text)) ? Visibility.Visible : Visibility.Collapsed;
        }));
    }

    void AddressBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!AddressBox.IsKeyboardFocusWithin)
        {
            AddressBox.Focus();
            AddressBox.SelectAll();
            e.Handled = true;
        }
    }

    void AddressBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_addrSyncing) return;
        var a = Active;
        bool focused = AddressBox.IsKeyboardFocusWithin;
        AddressPlaceholder.Visibility = (a != null && a.IsNewTab && !focused && AddressBox.Text.Length == 0) ? Visibility.Visible : Visibility.Collapsed;
        if (!focused) return;
        UpdateSuggestions();
    }

    void AddressBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                if (_suggPopup.IsOpen) { MoveSuggestion(+1); e.Handled = true; }
                break;
            case Key.Up:
                if (_suggPopup.IsOpen) { MoveSuggestion(-1); e.Handled = true; }
                break;
            case Key.Enter:
                e.Handled = true;
                if (_suggPopup.IsOpen && _suggIndex >= 0 && _suggIndex < _sugg.Count) AcceptSuggestion(_sugg[_suggIndex]);
                else
                {
                    CloseSuggestions();
                    _ = NavigateActiveInputAsync(AddressBox.Text);
                }
                break;
            case Key.Tab:
                if (_suggPopup.IsOpen && _sugg.Count > 0)
                {
                    var pick = _suggIndex >= 0 && _suggIndex < _sugg.Count ? _sugg[_suggIndex] : _sugg[0];
                    if (pick.Action != "tab")
                    {
                        _addrSyncing = true;
                        AddressBox.Text = pick.Value;
                        _addrSyncing = false;
                        AddressBox.CaretIndex = AddressBox.Text.Length;
                        CloseSuggestions();
                    }
                    e.Handled = true;
                }
                break;
            case Key.Escape:
                e.Handled = true;
                if (_suggPopup.IsOpen)
                {
                    CloseSuggestions();
                }
                else
                {
                    var a = Active;
                    _addrSyncing = true;
                    AddressBox.Text = (a == null || a.IsNewTab) ? "" : a.Url;
                    _addrSyncing = false;
                    if (a != null && a.IsNewTab && string.IsNullOrEmpty(AddressBox.Text))
                        AddressPlaceholder.Visibility = Visibility.Collapsed;
                    FocusActiveWeb();
                    RefreshChrome();
                }
                break;
        }
    }

    // ───────────────────────────── navigation ─────────────────────────────

    void FocusAddress()
    {
        if (!IsActive) return;
        AddressBox.Focus();
        AddressBox.SelectAll();
    }

    void FocusActiveWeb()
    {
        try { Active?.View?.Focus(); } catch { }
    }

    void FocusSplitWeb()
    {
        try { Split?.View?.Focus(); } catch { }
    }

    async Task NavigateTabAsync(Tab tab, string logicalUrl)
    {
        if (tab.IsDisposed) return;
        logicalUrl ??= "";

        if (logicalUrl.StartsWith("noxium://", StringComparison.OrdinalIgnoreCase))
        {
            var sec = SectionFromLogical(logicalUrl);
            logicalUrl = "noxium://" + sec;
            _internalSection[tab.Id] = sec;
        }

        try { await EnsureLoadedAsync(tab); } catch (Exception ex) { ShowFatalWebViewError(ex); return; }
        var core = tab.Core;
        if (core == null || tab.IsDisposed) return;

        tab.Url = logicalUrl;
        tab.Title = logicalUrl.StartsWith("noxium://", StringComparison.OrdinalIgnoreCase)
            ? InternalTitle(logicalUrl)
            : (logicalUrl.Length == 0 ? "New Tab" : Tab.PrettyHost(logicalUrl));
        tab.IsReader = false;
        tab.ReaderActive = false;
        tab.IsLoading = true;
        tab.Progress = 0.05;
        tab.RefreshLocalized();
        try { core.Navigate(PhysicalUrl(logicalUrl)); }
        catch { ShowToast("That address can't be opened"); return; }

        if (tab == Active)
        {
            RefreshChrome();
            ResetTabLists();
            UpdateNotesForActive();
        }
        SaveStateSoon();
    }

    async Task NavigateActiveInputAsync(string raw)
    {
        var url = ResolveInput(raw);
        if (url.Length == 0) return;
        CloseSuggestions();
        var tab = Active;
        if (tab == null) return;

        // A split partner would be hidden by a foreground navigation from the toolbar; keep the navigated tab in view.
        if (tab == Active && Split != null)
        {
            var sp = Split;
            sp.IsSplit = false;
            _space.SplitTab = null;
        }

        _addrSyncing = true;
        AddressBox.Text = url;
        _addrSyncing = false;
        AddressPlaceholder.Visibility = Visibility.Collapsed;

        await NavigateTabAsync(tab, url);
        if (Active == tab) SyncWebLayout();
        FocusActiveWeb();
    }

    void GoBackActive()
    {
        var core = Active?.Core;
        if (core == null) return;
        try
        {
            if (core.CanGoBack) core.GoBack();
        }
        catch { }
        FocusActiveWeb();
    }

    void GoForwardActive()
    {
        var core = Active?.Core;
        if (core == null) return;
        try
        {
            if (core.CanGoForward) core.GoForward();
        }
        catch { }
        FocusActiveWeb();
    }

    void ReloadActive(bool ignoreCache = false)
    {
        var tab = Active;
        if (tab == null) return;
        if (tab.Core == null) { _ = EnsureLoadedAsync(tab); return; }
        try
        {
            if (ignoreCache) _ = tab.Core.CallDevToolsProtocolMethodAsync("Page.reload", "{\"ignoreCache\":true}");
            else tab.Core.Reload();
        }
        catch { }
    }

    void OpenInternal(string section)
    {
        if (section is not ("history" or "bookmarks" or "downloads" or "extensions")) section = "history";
        var url = "noxium://" + section;
        var a = Active;
        if (a != null && a.Url.Equals(url, StringComparison.OrdinalIgnoreCase))
        {
            FocusActiveWeb();
            return;
        }
        if (a != null && a.IsNewTab)
        {
            _ = NavigateTabAsync(a, url);
            FocusActiveWeb();
        }
        else
        {
            _ = CreateNewTabAsync(url);
        }
    }

    // toolbar buttons wired in XAML
    void BtnBack_Click(object sender, RoutedEventArgs e) => GoBackActive();
    void BtnForward_Click(object sender, RoutedEventArgs e) => GoForwardActive();

    void BtnReload_Click(object sender, RoutedEventArgs e)
    {
        var a = Active;
        if (a == null) return;
        if (a.IsLoading && a.Core != null)
        {
            try { a.Core.Stop(); } catch { }
            return;
        }
        ReloadActive(false);
    }

    void BtnHistory_Click(object sender, RoutedEventArgs e) => OpenInternal("history");
    void BtnDownloads_Click(object sender, RoutedEventArgs e) => OpenInternal("downloads");
}
