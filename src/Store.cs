using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Noxium;

public class Store
{
    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string DataDir { get; }
    public string WebDataDir => Path.Combine(DataDir, "WebView2");
    public string AssetsWebDir => Path.Combine(AppContext.BaseDirectory, "Assets", "Web");
    public string StatePath => Path.Combine(DataDir, "state.json");
    public string HistoryPath => Path.Combine(DataDir, "history.json");
    public string BookmarksPath => Path.Combine(DataDir, "bookmarks.json");
    public string NotesPath => Path.Combine(DataDir, "notes.json");
    public string DownloadsPath => Path.Combine(DataDir, "downloads.json");

    public AppState State { get; private set; } = new();
    public Settings Settings => State.Settings;
    public List<Space> Spaces => State.Spaces;
    public List<HistoryEntry> History { get; private set; } = new();
    public List<Bookmark> Bookmarks { get; private set; } = new();
    public Dictionary<string, NoteItem> Notes { get; private set; } = new();
    public List<DownloadItem> Downloads { get; private set; } = new();

    readonly object _gate = new();

    /// <summary>True when this data folder had no state.json before this launch (a brand-new profile).</summary>
    public bool IsFreshProfile { get; private set; }

    /// <summary>First-run setup appears only on a brand-new profile until it has been finished or skipped.</summary>
    public bool ShouldShowFirstRun => IsFreshProfile && !State.SetupComplete;

    public Store(string? dataDir = null)
    {
        DataDir = dataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Noxium");
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(WebDataDir);
        IsFreshProfile = !File.Exists(StatePath);
        LoadAll();
    }

    void LoadAll()
    {
        State = Load<AppState>(StatePath) ?? new AppState();
        State.Settings ??= new Settings();
        State.Spaces ??= new List<Space>();
        if (State.LayoutRevision < 1)
        {
            // One-time move to the minimal chrome for installs created before the redesign.
            State.Settings.TabsPosition = "top";
            State.Settings.SidebarCompact = false;
            State.LayoutRevision = 1;
        }
        History = Load<List<HistoryEntry>>(HistoryPath) ?? new List<HistoryEntry>();
        Bookmarks = Load<List<Bookmark>>(BookmarksPath) ?? new List<Bookmark>();
        Notes = Load<Dictionary<string, NoteItem>>(NotesPath) ?? new Dictionary<string, NoteItem>();
        Downloads = Load<List<DownloadItem>>(DownloadsPath) ?? new List<DownloadItem>();
        foreach (var d in Downloads.Where(d => d.State == "inprogress")) d.State = "interrupted";
        foreach (var sp in State.Spaces)
        {
            sp.Tabs ??= new List<Tab>();
            sp.Pins ??= new List<Pin>();
            foreach (var t in sp.Tabs)
            {
                t.SpaceId = sp.Id;
                t.IsAsleep = true;
                t.Title = string.IsNullOrWhiteSpace(t.Title) ? "New Tab" : t.Title;
            }
        }
    }

    T? Load<T>(string path) where T : class
    {
        try
        {
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json)) return null;
            return JsonSerializer.Deserialize<T>(json, JsonOpts);
        }
        catch
        {
            try { File.Copy(path, path + ".corrupt-" + DateTime.Now.Ticks, true); } catch { }
            return null;
        }
    }

    void Save<T>(string path, T value)
    {
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(DataDir);
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(value, JsonOpts));
                File.Move(tmp, path, true);
            }
        }
        catch { /* never let a failed save crash the browser */ }
    }

    public void EnsureDefaultSpace()
    {
        if (Spaces.Count > 0) return;
        var sp = new Space { Name = "Personal", Color = "#3551D2" };
        var tab = new Tab();
        tab.SpaceId = sp.Id;
        sp.Tabs.Add(tab);
        sp.ActiveTab = tab;
        Spaces.Add(sp);
        State.ActiveSpaceId = sp.Id;
    }

    public void SaveState()
    {
        foreach (var sp in Spaces)
        {
            sp.ActiveTabId = sp.ActiveTab?.Id;
            sp.SplitTabId = sp.SplitTab?.Id;
        }
        Save(StatePath, State);
    }

    public void SaveHistory()
    {
        if (History.Count > 4000) History.RemoveRange(0, History.Count - 4000);
        Save(HistoryPath, History);
    }

    public void SaveBookmarks() => Save(BookmarksPath, Bookmarks);
    public void SaveNotes() => Save(NotesPath, Notes);
    public void SaveDownloads() => Save(DownloadsPath, Downloads);

    public void AddHistory(string url, string title, string spaceId)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
        if (url.Contains("noxium.local", StringComparison.OrdinalIgnoreCase)) return;
        var now = DateTimeOffset.Now;
        var last = History.FirstOrDefault(h => h.Url == url);
        if (last != null && Math.Abs((now - last.VisitedAt).TotalSeconds) < 45)
        {
            last.VisitedAt = now;
            if (!string.IsNullOrWhiteSpace(title)) last.Title = title;
            ScheduleHistorySave();
            return;
        }
        History.Insert(0, new HistoryEntry { Url = url, Title = title, VisitedAt = now, SpaceId = spaceId });
        ScheduleHistorySave();
    }

    public void UpdateLatestTitle(string url, string title)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(url)) return;
        var last = History.FirstOrDefault(h => h.Url == url);
        if (last != null && last.Title != title)
        {
            last.Title = title;
            ScheduleHistorySave();
        }
    }

    System.Timers.Timer? _historyTimer;
    void ScheduleHistorySave()
    {
        _historyTimer?.Dispose();
        _historyTimer = new System.Timers.Timer(1200) { AutoReset = false };
        _historyTimer.Elapsed += (_, _) => SaveHistory();
        _historyTimer.Start();
    }

    public bool IsBookmarked(string url) => Bookmarks.Any(b => b.Url == url);
}

public class RequestLogEntry
{
    public string Url { get; set; } = "";
    public string Type { get; set; } = "";
    public string State { get; set; } = "";
    public DateTimeOffset Time { get; set; } = DateTimeOffset.Now;
}
