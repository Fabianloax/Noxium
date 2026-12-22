using System.Windows;
using System.Windows.Input;

namespace Noxium;

public partial class ClearDataWindow : Window
{
    readonly MainWindow _owner;
    bool _busy;
    bool _finished;

    public ClearDataWindow(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        Loaded += (_, _) => { Motion.Rise(Card, 10, 0.985, 220); try { ClearBtn.Focus(); } catch { } };
    }

    void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch { } } }

    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_busy) { Close(); e.Handled = true; }
    }

    void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy) Close();
    }

    async void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (_finished) { Close(); return; }

        var s = _owner.StoreRef;
        bool history = CbHistory.IsChecked == true;
        bool cookies = CbCookies.IsChecked == true;
        bool cache = CbCache.IsChecked == true;
        bool bookmarks = CbBookmarks.IsChecked == true;
        bool notes = CbNotes.IsChecked == true;
        bool downloads = CbDownloads.IsChecked == true;

        if (!(history || cookies || cache || bookmarks || notes || downloads))
        {
            StatusText.Visibility = Visibility.Visible;
            StatusText.Text = "Choose at least one thing to clear.";
            return;
        }

        _busy = true;
        SetBoxesEnabled(false);
        ClearBtn.IsEnabled = false;
        CancelBtn.IsEnabled = false;
        StatusText.Visibility = Visibility.Visible;
        StatusText.Text = "Clearing…";

        var parts = new List<string>();
        string webNote = "";
        try
        {
            if (cookies || cache)
            {
                StatusText.Text = "Clearing site data and cache…";
                int spaces = await _owner.ClearWebDataAsync(cookies, cache);
                if (cookies) parts.Add("cookies and site data");
                if (cache) parts.Add("cached files");
                if (spaces > 0) webNote = $" across {spaces} space{(spaces == 1 ? "" : "s")}";
            }
            if (history) { s.History.Clear(); s.SaveHistory(); parts.Add("browsing history"); }
            if (bookmarks) { s.Bookmarks.Clear(); s.SaveBookmarks(); parts.Add("bookmarks"); }
            if (notes) { s.Notes.Clear(); s.SaveNotes(); parts.Add("notes"); }
            if (downloads) { s.Downloads.Clear(); s.SaveDownloads(); parts.Add("download list"); }

            _owner.AfterDataCleared();
            _owner.Toast("Browsing data cleared");
        }
        catch (Exception ex)
        {
            _busy = false;
            SetBoxesEnabled(true);
            ClearBtn.IsEnabled = true;
            CancelBtn.IsEnabled = true;
            StatusText.Text = "Couldn't clear everything: " + ex.Message;
            return;
        }

        _busy = false;
        _finished = true;
        StatusText.Text = $"Cleared {JoinParts(parts)}{webNote}. Other open tabs keep what they already loaded until you reload them.";
        CancelBtn.Visibility = Visibility.Collapsed;
        ClearBtn.Content = "Done";
        ClearBtn.Style = (Style)FindResource("PrimaryBtn");
        ClearBtn.IsEnabled = true;
        try { ClearBtn.Focus(); } catch { }
    }

    static string JoinParts(List<string> parts)
    {
        if (parts.Count == 0) return "nothing";
        if (parts.Count == 1) return parts[0];
        if (parts.Count == 2) return parts[0] + " and " + parts[1];
        return string.Join(", ", parts.Take(parts.Count - 1)) + ", and " + parts[^1];
    }

    void SetBoxesEnabled(bool on)
    {
        foreach (var cb in new[] { CbHistory, CbCookies, CbCache, CbBookmarks, CbNotes, CbDownloads })
            cb.IsEnabled = on;
    }
}
