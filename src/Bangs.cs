namespace Noxium;

public record Bang(string Trigger, string Name, string SearchUrl, string HomeUrl);

/// <summary>
/// Local, offline !bang shortcuts resolved before any network call: "!g cats" goes straight to
/// Google, "!w cats" to Wikipedia, "!yt cats" to YouTube, and so on. No remote lookup, no tracking.
/// </summary>
public static class Bangs
{
    public static readonly Bang[] All =
    {
        new("g",     "Google",           "https://www.google.com/search?q={q}",                 "https://www.google.com"),
        new("ddg",   "DuckDuckGo",       "https://duckduckgo.com/?q={q}",                      "https://duckduckgo.com"),
        new("b",     "Bing",             "https://www.bing.com/search?q={q}",                  "https://www.bing.com"),
        new("brave", "Brave Search",     "https://search.brave.com/search?q={q}",              "https://search.brave.com"),
        new("sp",    "Startpage",        "https://www.startpage.com/sp/search?query={q}",      "https://www.startpage.com"),
        new("e",     "Ecosia",           "https://www.ecosia.org/search?q={q}",                "https://www.ecosia.org"),
        new("yt",    "YouTube",          "https://www.youtube.com/results?search_query={q}",   "https://www.youtube.com"),
        new("w",     "Wikipedia",        "https://en.wikipedia.org/w/index.php?search={q}",    "https://en.wikipedia.org"),
        new("gh",    "GitHub",           "https://github.com/search?q={q}",                    "https://github.com"),
        new("so",    "Stack Overflow",   "https://stackoverflow.com/search?q={q}",             "https://stackoverflow.com"),
        new("mdn",   "MDN",              "https://developer.mozilla.org/en-US/search?q={q}",   "https://developer.mozilla.org"),
        new("npm",   "npm",              "https://www.npmjs.com/search?q={q}",                 "https://www.npmjs.com"),
        new("nuget", "NuGet",            "https://www.nuget.org/packages?q={q}",               "https://www.nuget.org"),
        new("pypi",  "PyPI",             "https://pypi.org/search/?q={q}",                     "https://pypi.org"),
        new("imdb",  "IMDb",             "https://www.imdb.com/find/?q={q}",                   "https://www.imdb.com"),
        new("a",     "Amazon",           "https://www.amazon.com/s?k={q}",                     "https://www.amazon.com"),
        new("r",     "Reddit",           "https://www.reddit.com/search/?q={q}",               "https://www.reddit.com"),
        new("maps",  "Google Maps",      "https://www.google.com/maps/search/{q}",             "https://maps.google.com"),
        new("img",   "Google Images",    "https://www.google.com/search?tbm=isch&q={q}",       "https://images.google.com"),
        new("tr",    "Google Translate", "https://translate.google.com/?text={q}",             "https://translate.google.com"),
        new("wa",    "Wolfram Alpha",    "https://www.wolframalpha.com/input?i={q}",           "https://www.wolframalpha.com"),
        new("arch",  "Arch Wiki",        "https://wiki.archlinux.org/index.php?search={q}",    "https://wiki.archlinux.org"),
    };

    public static Bang? Find(string trigger) =>
        All.FirstOrDefault(b => string.Equals(b.Trigger, trigger, StringComparison.OrdinalIgnoreCase));

    /// <summary>Splits "!trigger query" into its parts. Returns false when the input is not a known bang.</summary>
    public static bool TryParse(string? input, out Bang? bang, out string query)
    {
        bang = null;
        query = "";
        var t = (input ?? "").Trim();
        if (t.Length < 2 || t[0] != '!') return false;
        int sp = t.IndexOfAny(new[] { ' ', '\t' });
        var trigger = sp < 0 ? t[1..] : t[1..sp];
        var found = Find(trigger);
        if (found == null) return false;
        bang = found;
        query = sp < 0 ? "" : t[(sp + 1)..].Trim();
        return true;
    }

    /// <summary>Resolves a known bang to the URL it should open (site home when no query is given).</summary>
    public static bool TryResolve(string? input, out string url, out Bang? bang)
    {
        url = "";
        if (!TryParse(input, out bang, out var query) || bang == null) return false;
        url = query.Length == 0 ? bang.HomeUrl : bang.SearchUrl.Replace("{q}", Uri.EscapeDataString(query));
        return true;
    }

    /// <summary>Triggers starting with the typed prefix (or the first few when the prefix is empty).</summary>
    public static IEnumerable<Bang> Matching(string? prefix)
    {
        var p = (prefix ?? "").Trim();
        if (p.StartsWith('!')) p = p[1..];
        if (p.Length == 0) return All.Take(6);
        return All.Where(b => b.Trigger.StartsWith(p, StringComparison.OrdinalIgnoreCase)).Take(6);
    }
}
