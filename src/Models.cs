using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Noxium;

// ───────────────────────────── Settings ─────────────────────────────

public class Settings
{
    public string Theme { get; set; } = "light";           // light | dark | system
    public string Accent { get; set; } = "cobalt";
    public string SearchEngine { get; set; } = "duckduckgo";
    public bool BlockAds { get; set; } = true;
    public bool TrackingPrevention { get; set; } = true;   // Edge tracking prevention (WebView2)
    public bool StripTrackingParams { get; set; } = true;
    public bool SendGpc { get; set; } = true;
    public bool BlockNotifications { get; set; } = true;
    public bool SidebarCompact { get; set; } = false;
    public string TabsPosition { get; set; } = "top";      // top | left
    public bool ShowFavicons { get; set; } = true;
    public bool ShowBookmarksBar { get; set; } = false;
    public bool CompactToolbar { get; set; } = false;
    public bool ReduceMotion { get; set; } = false;
    public bool RestoreSession { get; set; } = true;       // reopen tabs on launch
    public bool LazyRestore { get; set; } = true;          // restored background tabs stay asleep until opened
    public bool ShowNowPlaying { get; set; } = true;
    public bool AskWhereToSave { get; set; } = false;
    public string DownloadDir { get; set; } = "";
    public long BlockedTotal { get; set; } = 0;
    public int ReaderFontStep { get; set; } = 0;           // 0 default, -2..+4
    public string LastReaderFont { get; set; } = "serif";
}

// ───────────────────────────── Space / Pin ─────────────────────────────

public class Space
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Space";
    public string Color { get; set; } = "#3551D2";
    public List<Tab> Tabs { get; set; } = new();
    public List<Pin> Pins { get; set; } = new();
    public string? ActiveTabId { get; set; }
    public string? SplitTabId { get; set; }

    [JsonIgnore] public Tab? ActiveTab { get; set; }
    [JsonIgnore] public Tab? SplitTab { get; set; }
    [JsonIgnore] public string Letter => string.IsNullOrWhiteSpace(Name) ? "?" : Name.Trim()[..1].ToUpperInvariant();
    [JsonIgnore] public bool IsActive { get; set; }
    [JsonIgnore] public Brush ColorBrush => Palette.Brush(string.IsNullOrWhiteSpace(Color) ? "#3551D2" : Color);
}

public class Pin : INotifyPropertyChanged
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";

    ImageSource? _icon;
    [JsonIgnore] public ImageSource? Icon
    {
        get => _icon;
        set
        {
            if (ReferenceEquals(_icon, value)) return;
            _icon = value;
            Refresh();
        }
    }
    [JsonIgnore] public bool HasIcon => _icon != null;
    [JsonIgnore] public string Letter => string.IsNullOrWhiteSpace(Title) ? "?" : Title.Trim()[..1].ToUpperInvariant();
    [JsonIgnore] public Brush LetterBrush => Palette.TileBrush(Url);
    [JsonIgnore] public string Domain => Tab.PrettyHost(Url);

    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }
}

// ───────────────────────────── Tab ─────────────────────────────

public class Tab : INotifyPropertyChanged
{
    // persisted
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Url { get; set; } = "";            // logical url: "" = new tab, "noxium://history" etc.
    public string Title { get; set; } = "New Tab";

    // runtime
    [JsonIgnore] public string SpaceId { get; set; } = "";
    [JsonIgnore] public ImageSource? Favicon { get; private set; }
    [JsonIgnore] public string? FaviconHost { get; set; }       // normalised host the displayed icon belongs to
    bool _showFavicon = true;
    [JsonIgnore] public bool ShowFavicon { get => _showFavicon; set { if (Set(ref _showFavicon, value)) OnPropertyChanged(nameof(HasFavicon)); } }
    [JsonIgnore] public bool HasFavicon => Favicon != null && _showFavicon;
    [JsonIgnore] public int LoadGen { get; set; }
    [JsonIgnore] public int FaviconGen { get; set; }
    [JsonIgnore] public bool LoadFailed { get; set; }
    [JsonIgnore] public bool IsAsleep { get; set; } = true;
    [JsonIgnore] public bool IsDisposed { get; set; }
    [JsonIgnore] public bool IsInitialized { get; private set; }
    [JsonIgnore] public WebView2? View { get; set; }
    [JsonIgnore] public System.Windows.Controls.Border? Host { get; set; }
    [JsonIgnore] public CoreWebView2? Core { get; private set; }
    [JsonIgnore] public Task? LoadTask { get; set; }
    [JsonIgnore] public bool ReaderActive { get; set; }

    bool _isActive;
    [JsonIgnore] public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }
    bool _isSplit;
    [JsonIgnore] public bool IsSplit { get => _isSplit; set => Set(ref _isSplit, value); }
    bool _isLoading;
    [JsonIgnore] public bool IsLoading { get => _isLoading; set => Set(ref _isLoading, value); }
    bool _canGoBack;
    [JsonIgnore] public bool CanGoBack { get => _canGoBack; set => Set(ref _canGoBack, value); }
    bool _canGoForward;
    [JsonIgnore] public bool CanGoForward { get => _canGoForward; set => Set(ref _canGoForward, value); }
    bool _isMuted;
    [JsonIgnore] public bool IsMuted { get => _isMuted; set { if (Set(ref _isMuted, value)) { OnPropertyChanged(nameof(ShowAudio)); OnPropertyChanged(nameof(ShowMuteIcon)); OnPropertyChanged(nameof(ShowAudibleDot)); } } }
    bool _isAudible;
    [JsonIgnore] public bool IsAudible { get => _isAudible; set { if (Set(ref _isAudible, value)) { OnPropertyChanged(nameof(ShowAudio)); OnPropertyChanged(nameof(ShowMuteIcon)); OnPropertyChanged(nameof(ShowAudibleDot)); } } }
    [JsonIgnore] public bool ShowAudio => _isAudible || _isMuted;
    [JsonIgnore] public bool ShowMuteIcon => _isMuted;
    [JsonIgnore] public bool ShowAudibleDot => _isAudible && !_isMuted;
    bool _isAudibleKnown;
    [JsonIgnore] public bool IsAudibleKnown { get => _isAudibleKnown; set { if (Set(ref _isAudibleKnown, value)) OnPropertyChanged(nameof(ShowAudio)); } }
    bool _isReader;
    [JsonIgnore] public bool IsReader { get => _isReader; set => Set(ref _isReader, value); }
    double _progress;
    [JsonIgnore] public double Progress { get => _progress; set => Set(ref _progress, Math.Clamp(value, 0, 1)); }   // load progress 0..1
    double _scrollProgress;
    [JsonIgnore] public double ScrollProgress { get => _scrollProgress; set => Set(ref _scrollProgress, Math.Clamp(value, 0, 1)); }
    int _blocked;
    [JsonIgnore] public int Blocked { get => _blocked; set { if (Set(ref _blocked, value)) OnPropertyChanged(nameof(HasBlocked)); } }
    [JsonIgnore] public bool HasBlocked => _blocked > 0;
    double _zoom = 1;
    [JsonIgnore] public double Zoom { get => _zoom; set { if (Set(ref _zoom, value)) OnPropertyChanged(nameof(ZoomLabel)); } }
    [JsonIgnore] public string ZoomLabel => $"{Math.Round(_zoom * 100)}%";
    bool _isHover;
    [JsonIgnore] public bool IsHover { get => _isHover; set => Set(ref _isHover, value); }

    [JsonIgnore] public bool IsNewTab => string.IsNullOrEmpty(Url);
    [JsonIgnore] public bool IsInternal => Url.StartsWith("noxium://", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public bool IsWeb => Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public bool IsLocalPage => IsNewTab || IsInternal;
    [JsonIgnore] public bool CanRead => IsWeb && !Url.Contains("noxium.local", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public string Domain => PrettyHost(Url);
    [JsonIgnore] public string Letter => string.IsNullOrWhiteSpace(Domain) ? (IsNewTab ? "N" : "i") : Domain.TrimStart('w','w','w','.').ToUpperInvariant()[..1];
    [JsonIgnore] public Brush LetterBrush => Palette.TileBrush(IsNewTab || IsInternal ? Title : Domain);
    [JsonIgnore] public string AddressText
    {
        get
        {
            if (IsNewTab) return "";
            if (Url.StartsWith("noxium://", StringComparison.OrdinalIgnoreCase)) return Url;
            return Url;
        }
    }

    public static string PrettyHost(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.StartsWith("noxium://")) return "";
        if (Uri.TryCreate(url, UriKind.Absolute, out var u)) return u.Host.StartsWith("www.") ? u.Host[4..] : u.Host;
        return url;
    }

    public void SetFavicon(ImageSource? img)
    {
        Favicon = img;
        OnPropertyChanged(nameof(Favicon));
        OnPropertyChanged(nameof(HasFavicon));
    }

    public void AttachCore(CoreWebView2 core)
    {
        Core = core;
        IsInitialized = true;
        IsMuted = core.IsMuted;
        try { if (View != null) Zoom = View.ZoomFactor; } catch { }
    }

    public void DetachCore()
    {
        Core = null;
        IsInitialized = false;
    }

    public void RefreshLocalized()
    {
        OnPropertyChanged(nameof(IsNewTab));
        OnPropertyChanged(nameof(IsInternal));
        OnPropertyChanged(nameof(IsWeb));
        OnPropertyChanged(nameof(IsLocalPage));
        OnPropertyChanged(nameof(CanRead));
        OnPropertyChanged(nameof(Domain));
        OnPropertyChanged(nameof(Letter));
        OnPropertyChanged(nameof(LetterBrush));
        OnPropertyChanged(nameof(AddressText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}

// ───────────────────────────── Stores ─────────────────────────────

public class HistoryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset VisitedAt { get; set; } = DateTimeOffset.Now;
    public string SpaceId { get; set; } = "";
}

public class Bookmark
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.Now;

    [JsonIgnore] public ImageSource? Icon { get; set; }
    [JsonIgnore] public bool HasIcon => Icon != null;
    [JsonIgnore] public string Letter => string.IsNullOrWhiteSpace(Title) ? (string.IsNullOrEmpty(Url) ? "?" : "B") : Title.Trim()[..1].ToUpperInvariant();
    [JsonIgnore] public Brush LetterBrush => Palette.TileBrush(Tab.PrettyHost(Url));
    [JsonIgnore] public string Domain => Tab.PrettyHost(Url);
}

public class NoteItem
{
    public string Key { get; set; } = "";
    public string Text { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
}

public class DownloadItem : INotifyPropertyChanged
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FileName { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string Url { get; set; } = "";
    public long TotalBytes { get; set; }
    public long ReceivedBytes { get; set; }
    public string State { get; set; } = "inprogress";   // inprogress | completed | interrupted | cancelled
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.Now;

    [JsonIgnore] public CoreWebView2DownloadOperation? Operation { get; set; }
    [JsonIgnore] public double Fraction => TotalBytes > 0 ? Math.Clamp((double)ReceivedBytes / TotalBytes, 0, 1) : 0;
    [JsonIgnore] public bool IsActive => State == "inprogress";
    [JsonIgnore] public string SizeText
    {
        get
        {
            var b = State == "completed" && ReceivedBytes == 0 ? TotalBytes : ReceivedBytes;
            return FormatBytes(b);
        }
    }
    [JsonIgnore] public string StatusText => State switch
    {
        "completed" => SizeText,
        "inprogress" => TotalBytes > 0 ? $"{FormatBytes(ReceivedBytes)} of {FormatBytes(TotalBytes)}" : FormatBytes(ReceivedBytes),
        "interrupted" => "Interrupted",
        _ => "Cancelled"
    };

    public static string FormatBytes(long b)
    {
        if (b < 1024) return $"{b} B";
        double kb = b / 1024.0;
        if (kb < 1024) return $"{kb:0.#} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:0.#} MB";
        return $"{mb / 1024.0:0.##} GB";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public void Bump(string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class AppState
{
    public Settings Settings { get; set; } = new();
    public List<Space> Spaces { get; set; } = new();
    public string ActiveSpaceId { get; set; } = "";
    public double SplitRatio { get; set; } = 0.5;
    public double WindowWidth { get; set; } = 1320;
    public double WindowHeight { get; set; } = 840;
    public int LayoutRevision { get; set; } = 0;   // bumped when a redesign changes the default chrome
    public bool SetupComplete { get; set; } = false;   // first-run setup was shown and finished (or skipped)
}

public class ClosedTab
{
    public string SpaceId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public int Index { get; set; }
}

// ───────────────────────────── Search engines ─────────────────────────────

public record SearchEngine(string Id, string Name, string UrlTemplate);

public static class SearchEngines
{
    public static readonly SearchEngine[] All =
    {
        new("duckduckgo", "DuckDuckGo", "https://duckduckgo.com/?q={q}"),
        new("google", "Google", "https://www.google.com/search?q={q}"),
        new("bing", "Bing", "https://www.bing.com/search?q={q}"),
        new("brave", "Brave Search", "https://search.brave.com/search?q={q}"),
        new("startpage", "Startpage", "https://www.startpage.com/sp/search?query={q}"),
        new("ecosia", "Ecosia", "https://www.ecosia.org/search?q={q}"),
    };

    public static SearchEngine Get(string id) => All.FirstOrDefault(e => e.Id == id) ?? All[0];
}
