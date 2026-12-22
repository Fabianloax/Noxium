using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Noxium;

public class NavItem
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string IconName { get; set; } = "";
}

public partial class SettingsWindow : Window
{
    readonly Store _store;
    readonly Action _onChange;
    readonly Action _openClearData;
    readonly Action _openBlocklist;
    readonly Action _reloadBlocklist;
    readonly Action _openImportBookmarks;
    bool _loading;

    Settings S => _store.Settings;

    public SettingsWindow(Store store, Action onChange, Action openClearData, Action openBlocklist, Action reloadBlocklist, Action openImportBookmarks)
    {
        _store = store;
        _onChange = onChange;
        _openClearData = openClearData;
        _openBlocklist = openBlocklist;
        _reloadBlocklist = reloadBlocklist;
        _openImportBookmarks = openImportBookmarks;
        InitializeComponent();

        NavList.ItemsSource = new[]
        {
            new NavItem { Key = "general", Label = "General", IconName = "SlidersHorizontal" },
            new NavItem { Key = "appearance", Label = "Appearance", IconName = "Palette" },
            new NavItem { Key = "privacy", Label = "Privacy", IconName = "ShieldCheck" },
            new NavItem { Key = "downloads", Label = "Downloads", IconName = "Download" },
        };
        NavList.SelectedIndex = 0;

        BuildAccents();
        RefreshFromSettings();

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        };
        Loaded += (_, _) => Motion.Rise(Card, 10, 0.985, 220);
    }

    // ───────────────────────────── navigation ─────────────────────────────

    public void ShowTab(string tab)
    {
        int idx = tab switch
        {
            "appearance" or "theme" => 1,
            "privacy" or "blocklist" or "clear" => 2,
            "downloads" or "saving" => 3,
            _ => 0,
        };
        if (NavList.SelectedIndex != idx) NavList.SelectedIndex = idx;
        ShowPanel(idx);
    }

    void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return;
        ShowPanel(Math.Max(0, NavList.SelectedIndex));
    }

    void ShowPanel(int idx)
    {
        if (PanelGeneral == null) return;
        var panels = new[] { PanelGeneral, PanelAppearance, PanelPrivacy, PanelDownloads };
        for (int i = 0; i < panels.Length; i++)
        {
            bool show = i == idx;
            bool was = panels[i].Visibility == Visibility.Visible;
            panels[i].Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show && !was && IsLoaded) Motion.Rise(panels[i], 6, 1.0, 170);
        }
    }

    void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    // ───────────────────────────── accent swatches ─────────────────────────────

    void BuildAccents()
    {
        AccentRow.Children.Clear();
        foreach (var a in Palette.Accents)
        {
            var hex = ThemeManager.IsDark ? a.Dark : a.Light;
            var id = a.Id;
            var rb = new RadioButton
            {
                GroupName = "NoxiumAccent",
                Tag = id,
                Width = 38,
                Height = 38,
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                ToolTip = a.Label,
            };

            var tpl = new ControlTemplate(typeof(RadioButton));
            var root = new FrameworkElementFactory(typeof(Grid));
            var ring = new FrameworkElementFactory(typeof(Border), "Ring");
            ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(19));
            ring.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            ring.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            var swatch = new FrameworkElementFactory(typeof(Border), "Swatch");
            swatch.SetValue(Border.WidthProperty, 26.0);
            swatch.SetValue(Border.HeightProperty, 26.0);
            swatch.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
            swatch.SetValue(Border.BackgroundProperty, Palette.Brush(hex));
            swatch.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            swatch.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var check = new FrameworkElementFactory(typeof(Icon), "Check");
            check.SetValue(Noxium.Icon.GlyphProperty, "Check");
            check.SetValue(WidthProperty, 15.0);
            check.SetValue(HeightProperty, 15.0);
            check.SetValue(Noxium.Icon.StrokeProperty, Brushes.White);
            check.SetValue(Noxium.Icon.StrokeThicknessProperty, 2.6);
            check.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);

            root.AppendChild(ring);
            root.AppendChild(swatch);
            root.AppendChild(check);
            tpl.VisualTree = root;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, ThemeManager.Get("BorderStrong"), "Ring"));
            tpl.Triggers.Add(hover);

            var isChecked = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            isChecked.Setters.Add(new Setter(Border.BorderBrushProperty, ThemeManager.Get("Text"), "Ring"));
            isChecked.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "Check"));
            tpl.Triggers.Add(isChecked);

            rb.Template = tpl;
            rb.Checked += (_, _) =>
            {
                if (_loading) return;
                if (S.Accent == id) return;
                S.Accent = id;
                _onChange();
            };
            AccentRow.Children.Add(rb);
        }
    }

    static void CheckByTag(Panel row, string tag, Func<RadioButton, string?> tagOf)
    {
        foreach (var rb in row.Children.OfType<RadioButton>())
            rb.IsChecked = string.Equals(tagOf(rb), tag, StringComparison.OrdinalIgnoreCase);
    }

    // ───────────────────────────── refresh from settings ─────────────────────────────

    public void RefreshFromSettings()
    {
        if (!IsLoaded && PanelGeneral == null) return;
        _loading = true;
        try
        {
            var s = S;

            // sync accent ring if theme changed the palette brightness
            CheckByTag(AccentRow, s.Accent, rb => rb.Tag as string);

            SelectByTag(EngineBox, s.SearchEngine);
            SetSwitch("restore", s.RestoreSession);
            SetSwitch("lazy", s.LazyRestore);
            SetSwitch("bookmarksbar", s.ShowBookmarksBar);
            LazyRow.Visibility = s.RestoreSession ? Visibility.Visible : Visibility.Collapsed;

            SelectByTag(ThemeBox, s.Theme);
            SelectByTag(TabsPosBox, s.TabsPosition);
            SetSwitch("compact", s.SidebarCompact);
            SetSwitch("favicons", s.ShowFavicons);
            SetSwitch("nowplaying", s.ShowNowPlaying);
            SetSwitch("reducemotion", s.ReduceMotion);

            SetSwitch("blockads", s.BlockAds);
            SetSwitch("tracking", s.TrackingPrevention);
            SetSwitch("strip", s.StripTrackingParams);
            SetSwitch("gpc", s.SendGpc);
            SetSwitch("notifications", s.BlockNotifications);

            ShieldSummary.Text = s.BlockAds ? "Shield is on" : "Shield is off";
            BlockedSummary.Text = s.BlockedTotal > 0
                ? $"{s.BlockedTotal:N0} ad & tracker request{(s.BlockedTotal == 1 ? "" : "s")} blocked since install"
                : "Nothing blocked yet — the badge on the toolbar counts what's stopped on each page";
            BlocklistSummary.Text = $"{Blocklist.Count:N0} hosts on the active list: a built-in list plus your own blocklist.txt.";

            SetSwitch("ask", s.AskWhereToSave);
            DownloadDirBox.Text = EffectiveDir(s.DownloadDir);
        }
        finally
        {
            _loading = false;
        }
    }

    static string EffectiveDir(string? dir)
    {
        if (!string.IsNullOrWhiteSpace(dir)) return dir;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    static void SelectByTag(ComboBox box, string tag)
    {
        for (int i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is ComboBoxItem ci && string.Equals(ci.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedIndex = i;
                return;
            }
        }
    }

    void SetSwitch(string tag, bool value)
    {
        foreach (var tb in FindTaggedSwitches(this, tag)) tb.IsChecked = value;
    }

    static IEnumerable<ToggleButton> FindTaggedSwitches(DependencyObject root, string tag)
    {
        // switches live directly in the visual tree of the four panels
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            if (d is ToggleButton tb && !(d is ComboBoxItem) && string.Equals(tb.Tag as string, tag, StringComparison.Ordinal))
                yield return tb;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) stack.Push(VisualTreeHelper.GetChild(d, i));
        }
    }

    // ───────────────────────────── handlers ─────────────────────────────

    void Combo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (sender is not ComboBox cb || cb.Tag is not string tag) return;
        var val = (cb.SelectedItem as ComboBoxItem)?.Tag as string;
        if (string.IsNullOrEmpty(val)) return;

        switch (tag)
        {
            case "engine": S.SearchEngine = val; break;
            case "theme": S.Theme = val; break;
            case "tabs": S.TabsPosition = val; break;
            default: return;
        }
        _onChange();
        if (tag == "theme") BuildAccents();
        RefreshFromSettings();
    }

    void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (sender is not ToggleButton tb || tb.Tag is not string tag) return;
        bool on = tb.IsChecked == true;
        switch (tag)
        {
            case "restore": S.RestoreSession = on; break;
            case "lazy": S.LazyRestore = on; break;
            case "bookmarksbar": S.ShowBookmarksBar = on; break;
            case "compact": S.SidebarCompact = on; break;
            case "favicons": S.ShowFavicons = on; break;
            case "nowplaying": S.ShowNowPlaying = on; break;
            case "reducemotion": S.ReduceMotion = on; break;
            case "blockads": S.BlockAds = on; break;
            case "tracking": S.TrackingPrevention = on; break;
            case "strip": S.StripTrackingParams = on; break;
            case "gpc": S.SendGpc = on; break;
            case "notifications":
                // Notifications are always denied by Noxium; turning this "off" simply records the preference.
                S.BlockNotifications = on;
                break;
            case "ask": S.AskWhereToSave = on; break;
            default: return;
        }
        _onChange();
        RefreshFromSettings();
    }

    void OpenBlocklist_Click(object sender, RoutedEventArgs e) => _openBlocklist();

    void ReloadBlocklist_Click(object sender, RoutedEventArgs e)
    {
        _reloadBlocklist();
        RefreshFromSettings();
    }

    void ClearData_Click(object sender, RoutedEventArgs e)
    {
        _openClearData();
        RefreshFromSettings();
    }

    void ImportBookmarks_Click(object sender, RoutedEventArgs e)
    {
        _openImportBookmarks();
        RefreshFromSettings();
    }

    void ChangeDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Choose a download folder",
            InitialDirectory = Directory.Exists(EffectiveDir(S.DownloadDir)) ? EffectiveDir(S.DownloadDir) : "",
            Multiselect = false,
        };
        if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            S.DownloadDir = dlg.FolderName;
            _onChange();
            RefreshFromSettings();
        }
    }

    void DefaultDir_Click(object sender, RoutedEventArgs e)
    {
        S.DownloadDir = "";
        _onChange();
        RefreshFromSettings();
    }
}
