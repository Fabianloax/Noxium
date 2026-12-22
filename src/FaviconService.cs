using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Noxium;

/// <summary>
/// Real site icons for tabs, pins, the bookmarks bar, split headers and library rows.
/// Resolution order: live WebView2 icon (ingested) / page-declared link icons → cached PNG
/// → /favicon.ico → /apple-touch-icon.png → DuckDuckGo icon service. Every candidate is
/// validated as an actual image and normalised to a small PNG kept in memory and on disk.
/// Letter tiles are only the last resort when no real icon exists anywhere.
/// </summary>
public sealed class FaviconService
{
    public const string GuestHost = "noxium.local";

    const int MaxBytes = 512 * 1024;
    const int MaxDim = 128;
    const int MaxDataUri = 180_000;
    static readonly TimeSpan MissTtl = TimeSpan.FromMinutes(30);
    static readonly TimeSpan HopTimeout = TimeSpan.FromMilliseconds(3500);
    static readonly TimeSpan ChainBudget = TimeSpan.FromSeconds(7);

    // Source ranks: a better source replaces a weaker one, never the other way round.
    const int RankDisk = 0, RankService = 1, RankDirect = 2, RankLinks = 3, RankLive = 4;

    const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0";

    sealed record Entry(ImageSource Image, string DataUri, byte[] Png, int Rank);

    readonly string _dir;
    readonly HttpClient _http;
    readonly SemaphoreSlim _gate = new(4);
    readonly object _sync = new();

    readonly Dictionary<string, Entry> _mem = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _diskTried = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DateTimeOffset> _misses = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Task<ImageSource?>> _inflight = new(StringComparer.OrdinalIgnoreCase);

    public ImageSource? BrandIcon { get; }
    public string? BrandDataUri { get; }

    public FaviconService(string dataDir)
    {
        _dir = Path.Combine(dataDir, "favicons");
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 4,
            AutomaticDecompression = DecompressionMethods.All,
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };
        try { _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.8"); } catch { }

        try
        {
            var (img, png) = LoadBrand();
            BrandIcon = img;
            BrandDataUri = "data:image/png;base64," + Convert.ToBase64String(png);
        }
        catch { }
    }

    // ───────────────────────────── host keys ─────────────────────────────

    /// <summary>Normalised host for an http(s) URL ("www." dropped, lower-case). Null for non-web URLs.</summary>
    public static string? HostKey(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return null;
        return NormalizeHost(u.Host);
    }

    public static string? OriginOf(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return null;
        return u.Scheme + "://" + u.Authority;
    }

    public static string? NormalizeHost(string? host)
    {
        var h = (host ?? "").Trim().TrimEnd('.').ToLowerInvariant();
        if (h.StartsWith("www.", StringComparison.Ordinal)) h = h[4..];
        return h.Length == 0 ? null : h;
    }

    public static bool IsPublicHost(string host)
    {
        if (host == "localhost" || host.EndsWith(".local", StringComparison.Ordinal) || host.EndsWith(".localhost", StringComparison.Ordinal)) return false;
        if (IPAddress.TryParse(host, out _)) return false;
        if (host.Contains(':') || host.Contains('[')) return false;
        return host.Contains('.');
    }

    // ───────────────────────────── public API ─────────────────────────────

    /// <summary>Sync lookup (memory, then the disk cache once). Used for pins, bookmarks, libraries.</summary>
    public bool TryGetHost(string? host, out ImageSource? image, out string? dataUri)
    {
        image = null;
        dataUri = null;
        var key = NormalizeHost(host);
        if (key == null) return false;
        if (key == GuestHost && BrandIcon != null)
        {
            image = BrandIcon;
            dataUri = BrandDataUri;
            return true;
        }
        lock (_sync)
        {
            if (_mem.TryGetValue(key, out var e)) { image = e.Image; dataUri = e.DataUri; return true; }
        }

        bool tried;
        lock (_sync)
        {
            tried = _diskTried.Contains(key);
            if (!tried) _diskTried.Add(key);
        }
        if (tried) return false;

        try
        {
            var path = DiskPath(key);
            if (!File.Exists(path)) return false;
            var png = File.ReadAllBytes(path);
            if (png.Length == 0 || png.Length > MaxBytes) return false;
            var img = DecodePng(png);
            if (img == null) return false;
            var entry = new Entry(img, "data:image/png;base64," + Convert.ToBase64String(png), png, RankDisk);
            lock (_sync)
            {
                if (_mem.TryGetValue(key, out var existing))
                {
                    image = existing.Image;
                    dataUri = existing.DataUri;
                    return true;
                }
                _mem[key] = entry;
            }
            image = entry.Image;
            dataUri = entry.DataUri;
            return true;
        }
        catch { return false; }
    }

    public ImageSource? TryGet(string? url)
    {
        var host = HostKey(url);
        if (host == null) return null;
        return TryGetHost(host, out var img, out _) ? img : null;
    }

    public string? TryGetDataUri(string? url)
    {
        var host = HostKey(url);
        return host == null ? null : TryGetDataUriHost(host);
    }

    public string? TryGetDataUriHost(string? host)
    {
        return TryGetHost(host, out _, out var uri) ? uri : null;
    }

    /// <summary>Ingest the engine's live favicon bytes (PNG from GetFaviconAsync). The site's own icon wins.</summary>
    public ImageSource? IngestHost(string host, byte[]? raw)
    {
        var key = NormalizeHost(host);
        if (key == null || key == GuestHost || raw == null || raw.Length < 12) return null;
        var norm = Normalize(raw);
        if (norm == null) return null;
        var (img, png) = norm.Value;
        // Chromium reports a placeholder "blank document" glyph as the favicon of pages that
        // declare none. Ignore it, so icon-less sites fall back to their letter tile instead.
        if (img is BitmapSource bs && IsPlaceholderIcon(bs)) return null;
        try
        {
            lock (_sync)
            {
                if (_mem.TryGetValue(key, out var cur) && cur.Png.AsSpan().SequenceEqual(png)) return cur.Image;
            }
            var uri = "data:image/png;base64," + Convert.ToBase64String(png);
            Store(key, img, uri, png, RankLive);
            return img;
        }
        catch { return null; }
    }

    /// <summary>Resolve an icon for a host. <paramref name="links"/> are page-declared icon URLs (tried first).</summary>
    public async Task<ImageSource?> GetForHostAsync(string host, string? origin = null, IReadOnlyList<string>? links = null)
    {
        var key = NormalizeHost(host);
        if (key == null) return null;
        if (key == GuestHost) return BrandIcon;
        if (TryGetHost(key, out var cached, out _)) return cached;

        bool hasLinks = links is { Count: > 0 };
        if (!hasLinks && IsRecentMiss(key)) return null;

        Task<ImageSource?> task;
        bool owner = false;
        lock (_sync)
        {
            if (_inflight.TryGetValue(key, out var running)) task = running;
            else
            {
                task = ResolveSafeAsync(key, origin, links);
                _inflight[key] = task;
                owner = true;
            }
        }

        var result = await task.ConfigureAwait(false);
        if (result != null || !hasLinks || owner) return result;

        // A link-less lookup ran first and found nothing: give the page's declared icons a chance.
        return await ResolveSafeAsync(key, origin, links).ConfigureAwait(false);
    }

    public Task<ImageSource?> GetAsync(string url, IReadOnlyList<string>? links = null)
    {
        var host = HostKey(url);
        return host == null ? Task.FromResult<ImageSource?>(null) : GetForHostAsync(host, OriginOf(url), links);
    }

    /// <summary>True when the host was looked up recently and nothing was found (avoids hammering dead hosts).</summary>
    public bool IsRecentMiss(string host)
    {
        var key = NormalizeHost(host);
        if (key == null) return false;
        lock (_sync)
        {
            return _misses.TryGetValue(key, out var at) && DateTimeOffset.UtcNow - at < MissTtl;
        }
    }

    // ───────────────────────────── resolution chain ─────────────────────────────

    async Task<ImageSource?> ResolveSafeAsync(string key, string? origin, IReadOnlyList<string>? links)
    {
        try { return await ResolveAsync(key, origin, links).ConfigureAwait(false); }
        finally { lock (_sync) { _inflight.Remove(key); } }
    }

    async Task<ImageSource?> ResolveAsync(string key, string? origin, IReadOnlyList<string>? links)
    {
        try
        {
            var candidates = new List<string>();
            void Add(string? c)
            {
                if (string.IsNullOrWhiteSpace(c) || c.Length > MaxDataUri) return;
                if (c.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    if (!c.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) return;
                    if (c.Length > 12 && c[..40].Contains("svg", StringComparison.OrdinalIgnoreCase)) return; // WPF cannot rasterise SVG
                }
                else if (!c.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !c.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return;
                if (!candidates.Contains(c)) candidates.Add(c);
            }

            if (links != null)
                foreach (var l in links) { Add(l); if (candidates.Count >= 6) break; }

            var baseOrigin = (origin ?? "").TrimEnd('/');
            if (!baseOrigin.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !baseOrigin.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                baseOrigin = "https://" + key;
            bool pub = IsPublicHost(key);
            var direct = new List<string> { baseOrigin + "/favicon.ico" };
            if (pub) { direct.Add("https://" + key + "/apple-touch-icon.png"); direct.Add("https://" + key + "/apple-touch-icon-precomposed.png"); }
            var ddg = pub ? "https://icons.duckduckgo.com/ip3/" + Uri.EscapeDataString(key) + ".ico" : null;

            var started = DateTimeOffset.UtcNow;
            bool ddgTried = false;

            async Task<ImageSource?> TryOne(string candidate, int rank)
            {
                var raw = await FetchAsync(candidate).ConfigureAwait(false);
                if (raw == null) return null;
                var norm = Normalize(raw);
                if (norm == null) return null;
                var (img, png) = norm.Value;
                var uri = "data:image/png;base64," + Convert.ToBase64String(png);
                Store(key, img, uri, png, rank);
                return img;
            }

            foreach (var c in candidates)
            {
                if (DateTimeOffset.UtcNow - started > ChainBudget) break;
                var img = await TryOne(c, RankLinks).ConfigureAwait(false);
                if (img != null) return img;
            }

            if (ddg != null && DateTimeOffset.UtcNow - started > ChainBudget)
            {
                // Out of budget for direct guesses: the icon service is the most reliable single hop.
                ddgTried = true;
                var img = await TryOne(ddg, RankService).ConfigureAwait(false);
                if (img != null) return img;
            }

            foreach (var c in direct)
            {
                if (DateTimeOffset.UtcNow - started > ChainBudget) break;
                var img = await TryOne(c, RankDirect).ConfigureAwait(false);
                if (img != null) return img;
            }

            if (ddg != null && !ddgTried)
            {
                var img = await TryOne(ddg, RankService).ConfigureAwait(false);
                if (img != null) return img;
            }

            lock (_sync) { _misses[key] = DateTimeOffset.UtcNow; }
            return null;
        }
        catch
        {
            lock (_sync) { _misses[key] = DateTimeOffset.UtcNow; }
            return null;
        }
    }

    async Task<byte[]?> FetchAsync(string url)
    {
        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return DecodeDataUri(url);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp) return null;

        bool gate = false;
        try
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            gate = true;
            using var cts = new CancellationTokenSource(HopTimeout);
            using var req = new HttpRequestMessage(HttpMethod.Get, u);
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            req.Headers.TryAddWithoutValidation("Accept", "image/avif,image/webp,image/apng,image/x-icon,image/*,*/*;q=0.8");
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;

            var media = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (media.Contains("html", StringComparison.OrdinalIgnoreCase) || media.Contains("json", StringComparison.OrdinalIgnoreCase)) return null;

            var declared = resp.Content.Headers.ContentLength;
            if (declared is > MaxBytes) return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
            using var ms = new MemoryStream();
            var buf = new byte[8192];
            int n;
            while ((n = await stream.ReadAsync(buf.AsMemory(0, buf.Length), cts.Token).ConfigureAwait(false)) > 0)
            {
                ms.Write(buf, 0, n);
                if (ms.Length > MaxBytes) return null;
            }
            if (ms.Length < 12) return null;
            return ms.ToArray();
        }
        catch { return null; }
        finally { if (gate) _gate.Release(); }
    }

    static byte[]? DecodeDataUri(string dataUri)
    {
        try
        {
            var comma = dataUri.IndexOf(',');
            if (comma < 6) return null;
            var meta = dataUri[5..comma].ToLowerInvariant();
            if (!meta.StartsWith("image/", StringComparison.Ordinal)) return null;
            if (meta.Contains("svg")) return null; // WPF cannot rasterise SVG; fall through to other sources
            if (!meta.Contains(";base64")) return null;
            var payload = dataUri[(comma + 1)..].Trim();
            if (payload.Length > MaxDataUri) return null;
            var bytes = Convert.FromBase64String(Uri.UnescapeDataString(payload));
            return bytes.Length >= 12 && bytes.Length <= MaxBytes ? bytes : null;
        }
        catch { return null; }
    }

    // ───────────────────────────── decoding & cache ─────────────────────────────

    static bool LooksLikeImage(byte[] b)
    {
        if (b == null || b.Length < 12) return false;
        if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return true;                       // PNG
        if (b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return true;                                      // JPEG
        if (b[0] == 0x47 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x38) return true;                       // GIF
        if (b[0] == 0x00 && b[1] == 0x00 && (b[2] == 0x01 || b[2] == 0x02) && b[3] == 0x00) return true;     // ICO / CUR
        if (b[0] == 0x42 && b[1] == 0x4D) return true;                                                       // BMP
        if (b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46 &&
            b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50) return true;                     // WEBP
        return false;
    }

    /// <summary>Validate + normalise arbitrary image bytes into a frozen ≤128px BitmapImage and PNG bytes.</summary>
    static (ImageSource Image, byte[] Png)? Normalize(byte[] raw)
    {
        try
        {
            if (raw == null || raw.Length < 12 || raw.Length > MaxBytes || !LooksLikeImage(raw)) return null;
            using var ms = new MemoryStream(raw, writable: false);
            var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0) return null;

            // Multi-resolution icons (ICO) carry several frames: pick the largest for crisp rendering.
            BitmapSource src = decoder.Frames[0];
            for (int i = 1; i < decoder.Frames.Count; i++)
            {
                var f = decoder.Frames[i];
                if ((long)f.PixelWidth * f.PixelHeight > (long)src.PixelWidth * src.PixelHeight) src = f;
            }

            double w = src.PixelWidth, h = src.PixelHeight;
            // Reject tracker pixels and absurd images; real favicons are at least 8px and never huge.
            if (w < 8 || h < 8 || w > 4096 || h > 4096) return null;

            double scale = Math.Min(1.0, MaxDim / Math.Max(w, h));
            BitmapSource sized = src;
            if (scale < 0.999)
                sized = new TransformedBitmap(src, new ScaleTransform(scale, scale));

            var bgra = new FormatConvertedBitmap(sized, PixelFormats.Bgra32, null, 0);
            bgra.Freeze();

            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bgra));
            using var outMs = new MemoryStream();
            enc.Save(outMs);
            var png = outMs.ToArray();
            if (png.Length < 12 || png.Length > MaxBytes) return null;
            var img = DecodePng(png);
            return img == null ? null : (img, png);
        }
        catch { return null; }
    }

    /// <summary>The engine's generic fallback: a small, uniformly dark, monochrome glyph on a mostly
    /// transparent square (measured 16×16, pure black with alpha, ~36% transparent).</summary>
    static bool IsPlaceholderIcon(BitmapSource src)
    {
        try
        {
            int w = src.PixelWidth, h = src.PixelHeight;
            if (w < 12 || h < 12 || w > 32 || h > 32) return false;
            BitmapSource bgra = src.Format == PixelFormats.Bgra32
                ? src
                : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);
            int clear = 0, solid = 0, colored = 0, lit = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                byte b = px[i], g = px[i + 1], r = px[i + 2], a = px[i + 3];
                if (a < 8) { clear++; continue; }
                solid++;
                int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
                if (mx - mn > 12) colored++;
                if (mx > 24) lit++;
            }
            int total = w * h;
            return colored == 0 && lit == 0 && solid >= total / 4 && clear >= total / 10;
        }
        catch { return false; }
    }

    static ImageSource? DecodePng(byte[] png)
    {
        try
        {
            if (png.Length < 12 || png[0] != 0x89 || png[1] != 0x50 || png[2] != 0x4E || png[3] != 0x47) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = new MemoryStream(png, writable: false);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    void Store(string key, ImageSource img, string dataUri, byte[] png, int rank)
    {
        lock (_sync)
        {
            if (_mem.TryGetValue(key, out var cur) && cur.Rank > rank) return; // never downgrade a better icon
            _mem[key] = new Entry(img, dataUri, png, rank);
            _misses.Remove(key);
            _diskTried.Add(key);
        }
        try
        {
            Directory.CreateDirectory(_dir);
            var path = DiskPath(key);
            var tmp = path + "." + Environment.CurrentManagedThreadId.ToString() + ".tmp";
            File.WriteAllBytes(tmp, png);
            File.Move(tmp, path, overwrite: true);
        }
        catch { /* cache write is best-effort */ }
    }

    string DiskPath(string key)
    {
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
        return Path.Combine(_dir, hash + ".png");
    }

    static (ImageSource Image, byte[] Png) LoadBrand()
    {
        BitmapImage? bmp = null;
        try
        {
            bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri("pack://application:,,,/Assets/noxium_256.png", UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
        }
        catch
        {
            try
            {
                var file = Path.Combine(AppContext.BaseDirectory, "Assets", "noxium_256.png");
                if (File.Exists(file))
                {
                    bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = new MemoryStream(File.ReadAllBytes(file));
                    bmp.EndInit();
                    bmp.Freeze();
                }
            }
            catch { }
        }
        if (bmp == null) throw new InvalidOperationException("brand icon unavailable");
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return (bmp, ms.ToArray());
    }
}
