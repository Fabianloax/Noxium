using System.IO;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Noxium;

/// <summary>A place bookmarks can be imported from: a detected browser profile or a file the user picked.</summary>
public sealed class BookmarkSource
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string Path { get; init; } = "";
    public string Kind { get; init; } = "json";   // json (Chromium "Bookmarks") | html (Netscape export)
    public int Count { get; init; }
}

public sealed record BookmarkEntry(string Title, string Url);

/// <summary>
/// Reads bookmarks from other browsers on this PC (read-only) and merges them into Noxium's list.
/// Supports Chromium-family "Bookmarks" JSON files (Helium, Chrome, Edge, Brave, Vivaldi, Opera, Chromium)
/// and Netscape bookmark exports (.html) from any browser including Firefox.
/// Extensions, cookies, passwords and sessions are intentionally not touched — they can't be moved.
/// </summary>
public static class BookmarksImporter
{
    static readonly Regex HtmlAnchorRx = new(
        @"<a\b[^>]*?\bhref\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))[^>]*>(.*?)</a\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    static readonly Regex HtmlTagRx = new(@"<[^>]+>", RegexOptions.Compiled);
    static readonly Regex SpacesRx = new(@"\s+", RegexOptions.Compiled);

    // ───────────────────────────── discovery ─────────────────────────────

    public static List<BookmarkSource> Discover()
    {
        var list = new List<BookmarkSource>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        var roots = new (string Family, string Root)[]
        {
            ("Helium", Path.Combine(local, "imput", "Helium", "User Data")),
            ("Google Chrome", Path.Combine(local, "Google", "Chrome", "User Data")),
            ("Microsoft Edge", Path.Combine(local, "Microsoft", "Edge", "User Data")),
            ("Brave", Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data")),
            ("Vivaldi", Path.Combine(local, "Vivaldi", "User Data")),
            ("Chromium", Path.Combine(local, "Chromium", "User Data")),
            ("Opera GX", Path.Combine(roaming, "Opera Software", "Opera GX Stable")),
            ("Opera", Path.Combine(roaming, "Opera Software", "Opera Stable")),
        };

        foreach (var (family, root) in roots)
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                var names = ReadProfileNames(root);
                foreach (var dir in Directory.GetDirectories(root))
                {
                    var dirName = Path.GetFileName(dir);
                    bool isProfile = string.Equals(dirName, "Default", StringComparison.OrdinalIgnoreCase)
                                     || dirName.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase);
                    if (!isProfile) continue;

                    var file = Path.Combine(dir, "Bookmarks");
                    if (!File.Exists(file)) continue;
                    if (!seenPaths.Add(file)) continue;

                    int count = TryCount(file, "json");
                    if (count <= 0) continue;

                    string profile = names.TryGetValue(dirName, out var n) && !string.IsNullOrWhiteSpace(n) ? n : dirName;
                    list.Add(new BookmarkSource
                    {
                        Id = "browser:" + file.ToLowerInvariant(),
                        Label = $"{family} \u2014 {profile}",
                        Path = file,
                        Kind = "json",
                        Count = count,
                    });
                }
            }
            catch { /* an unreadable browser folder must never break setup */ }
        }

        // Biggest collections first, so the default pick is usually the most useful one.
        return list.OrderByDescending(s => s.Count).ThenBy(s => s.Label, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static Dictionary<string, string> ReadProfileNames(string root)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var statePath = Path.Combine(root, "Local State");
            if (!File.Exists(statePath)) return map;
            using var doc = JsonDocument.Parse(File.ReadAllText(statePath), LenientJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("profile", out var prof) && prof.ValueKind == JsonValueKind.Object
                && prof.TryGetProperty("info_cache", out var cache) && cache.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in cache.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.Object
                        && prop.Value.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                        map[prop.Name] = n.GetString() ?? "";
                }
            }
        }
        catch { }
        return map;
    }

    static int TryCount(string path, string kind)
    {
        try { return Read(path, kind).Count; }
        catch { return 0; }
    }

    // ───────────────────────────── reading ─────────────────────────────

    static readonly JsonDocumentOptions LenientJson = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public static string GuessKind(string path, string? text = null)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".html" or ".htm") return "html";
        if (ext == ".json") return "json";
        if (text != null && text.TrimStart().StartsWith("{")) return "json";
        return text == null ? "json" : "html";
    }

    public static List<BookmarkEntry> Read(string path, string? kindHint = null)
    {
        string text = ReadText(path);
        var kind = string.IsNullOrEmpty(kindHint) || kindHint == "auto" ? GuessKind(path, text) : kindHint;
        return kind == "html" ? ParseHtml(text) : ParseChromiumJson(text);
    }

    /// <summary>Reads a file chosen by the user and reports which format it was detected as.</summary>
    public static List<BookmarkEntry> ReadWithKind(string path, out string kind)
    {
        string text = ReadText(path);
        kind = GuessKind(path, text);
        return kind == "html" ? ParseHtml(text) : ParseChromiumJson(text);
    }

    static string ReadText(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception ex) { throw new InvalidOperationException("Couldn't open the file (" + ex.Message + ").", ex); }
    }

    public static List<BookmarkEntry> ParseChromiumJson(string json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json, LenientJson); }
        catch (JsonException) { throw new InvalidOperationException("That file isn't a valid bookmarks file."); }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("roots", out var roots) || roots.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException("That file doesn't look like a browser bookmarks file.");

            var result = new List<BookmarkEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots.EnumerateObject()) WalkChromium(root.Value, result, seen);
            return result;
        }
    }

    static void WalkChromium(JsonElement el, List<BookmarkEntry> list, HashSet<string> seen)
    {
        if (el.ValueKind != JsonValueKind.Object) return;

        string type = el.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : "";
        if (type == "url")
        {
            string? url = el.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
            string? name = el.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            AddEntry(list, seen, url, name);
            return;
        }

        if (el.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            foreach (var child in children.EnumerateArray()) WalkChromium(child, list, seen);
    }

    public static List<BookmarkEntry> ParseHtml(string html)
    {
        var result = new List<BookmarkEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in HtmlAnchorRx.Matches(html))
        {
            string rawHref = m.Groups[1].Success ? m.Groups[1].Value
                            : m.Groups[2].Success ? m.Groups[2].Value
                            : m.Groups[3].Value;
            string href = WebUtility.HtmlDecode(rawHref).Trim();
            string inner = m.Groups[4].Value;
            string title = WebUtility.HtmlDecode(HtmlTagRx.Replace(inner, " "));
            AddEntry(result, seen, href, title);
        }
        return result;
    }

    static void AddEntry(List<BookmarkEntry> list, HashSet<string> seen, string? url, string? title)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        url = url.Trim();
        if (url.Length > 4096) return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return;
        if (!seen.Add(url)) return;

        string clean = SpacesRx.Replace(title ?? "", " ").Trim();
        if (clean.Length == 0) clean = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        if (clean.Length > 300) clean = clean[..300].TrimEnd();
        list.Add(new BookmarkEntry(clean, url));
    }

    // ───────────────────────────── import ─────────────────────────────

    /// <summary>Adds entries that aren't already bookmarked. Returns how many were added and how many were duplicates.</summary>
    public static (int Added, int Skipped) Import(Store store, IEnumerable<BookmarkEntry> entries)
    {
        var seen = new HashSet<string>(
            store.Bookmarks.Select(b => (b.Url ?? "").Trim()).Where(u => u.Length > 0),
            StringComparer.OrdinalIgnoreCase);

        int added = 0, skipped = 0;
        var now = DateTimeOffset.Now;
        foreach (var e in entries)
        {
            if (string.IsNullOrWhiteSpace(e.Url)) { skipped++; continue; }
            if (!seen.Add(e.Url.Trim())) { skipped++; continue; }
            store.Bookmarks.Add(new Bookmark { Url = e.Url.Trim(), Title = e.Title, AddedAt = now });
            added++;
        }
        if (added > 0) store.SaveBookmarks();
        return (added, skipped);
    }
}
