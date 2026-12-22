using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;

namespace Noxium;

public class ExtensionRecord
{
    public string Key { get; set; } = "";
    public string ExtensionId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Description { get; set; } = "";
    public string Source { get; set; } = "";
    public string StoreId { get; set; } = "";
    public string Icon { get; set; } = "";
    public string OptionsPage { get; set; } = "";
    public string PopupPage { get; set; } = "";
    public DateTimeOffset InstalledAt { get; set; } = DateTimeOffset.Now;
    public Dictionary<string, bool> Spaces { get; set; } = new();

    [JsonIgnore]
    public string OptionsUrl => PageUrl(OptionsPage);
    [JsonIgnore]
    public string PopupUrl => PageUrl(PopupPage);

    string PageUrl(string page) =>
        string.IsNullOrEmpty(page) || string.IsNullOrEmpty(ExtensionId)
            ? ""
            : $"chrome-extension://{ExtensionId}/{page.TrimStart('/')}";
}

public class ExtensionIndex
{
    public List<ExtensionRecord> Extensions { get; set; } = new();
}

/// <summary>
/// Installs, stores and syncs browser extensions per space. WebView2 loads each extension from a
/// stable, Noxium-managed copy under &lt;data&gt;\extensions\&lt;key&gt;; the per-space WebView2
/// profile remembers the install. Built-in runtime extensions are never shown or touched.
/// </summary>
public sealed class ExtensionService
{
    const long MaxArchiveBytes = 220L * 1024 * 1024;
    const int MaxArchiveEntries = 12000;
    const int MaxIconBytes = 160 * 1024;

    static readonly JsonSerializerOptions IndexJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    static readonly JsonSerializerOptions ManifestJson = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    static readonly HttpClient Http = CreateHttp();
    static readonly Regex StoreIdRx = new(@"(?<![A-Za-z0-9])([a-p]{32})(?![A-Za-z0-9])", RegexOptions.Compiled);
    static readonly Regex MsgRx = new(@"__MSG_([A-Za-z0-9_@]+?)__", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    sealed class Prepared
    {
        public string StageDir = "";
        public ExtensionRecord Record = new();
    }

    sealed class CrxInfo
    {
        public int ZipOffset;
        public byte[]? PublicKey;
        public string? ExtensionId;
    }

    sealed class ExtMeta
    {
        public string Name = "";
        public string Version = "";
        public string Description = "";
        public string Icon = "";
        public string OptionsPage = "";
        public string PopupPage = "";
    }

    readonly string _root;
    readonly string _indexPath;
    readonly Dictionary<string, SemaphoreSlim> _syncLocks = new();
    ExtensionIndex _index = new();

    public ExtensionService(string dataDir)
    {
        _root = Path.GetFullPath(Path.Combine(dataDir, "extensions"));
        _indexPath = Path.Combine(dataDir, "extensions.json");
        Directory.CreateDirectory(_root);
        LoadIndex();
        CleanupOrphans();
    }

    static HttpClient CreateHttp()
    {
        var http = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All,
        })
        {
            Timeout = TimeSpan.FromSeconds(45),
        };
        http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/159.0.0.0 Safari/537.36");
        http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
        return http;
    }

    // ───────────────────────────── index ─────────────────────────────

    void LoadIndex()
    {
        try
        {
            if (File.Exists(_indexPath))
            {
                var json = File.ReadAllText(_indexPath);
                if (!string.IsNullOrWhiteSpace(json))
                    _index = JsonSerializer.Deserialize<ExtensionIndex>(json, IndexJson) ?? new ExtensionIndex();
            }
        }
        catch { _index = new ExtensionIndex(); }
        _index.Extensions ??= new List<ExtensionRecord>();

        bool changed = false;
        for (int i = _index.Extensions.Count - 1; i >= 0; i--)
        {
            var rec = _index.Extensions[i];
            if (rec == null || string.IsNullOrWhiteSpace(rec.Key)) { _index.Extensions.RemoveAt(i); changed = true; continue; }
            rec.Spaces ??= new Dictionary<string, bool>();
            rec.Name ??= "";
            rec.ExtensionId ??= "";
            // Drop records whose managed copy is gone (nothing WebView2 could load).
            if (!File.Exists(Path.Combine(_root, rec.Key, "manifest.json")))
            {
                _index.Extensions.RemoveAt(i);
                changed = true;
            }
        }
        if (changed) SaveIndex();
    }

    void SaveIndex()
    {
        try
        {
            var tmp = _indexPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_index, IndexJson), new UTF8Encoding(false));
            File.Move(tmp, _indexPath, true);
        }
        catch { /* never crash the browser because of a save */ }
    }

    void CleanupOrphans()
    {
        try
        {
            var keep = new HashSet<string>(_index.Extensions.Select(e => e.Key), StringComparer.OrdinalIgnoreCase);
            foreach (var dir in Directory.EnumerateDirectories(_root))
            {
                var name = Path.GetFileName(dir);
                if (!keep.Contains(name)) TryDeleteDir(dir);
            }
            foreach (var file in Directory.EnumerateFiles(_root))
            {
                if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) { try { File.Delete(file); } catch { } }
            }
        }
        catch { }
    }

    SemaphoreSlim LockFor(string spaceId)
    {
        lock (_syncLocks)
        {
            if (!_syncLocks.TryGetValue(spaceId, out var sem))
            {
                sem = new SemaphoreSlim(1, 1);
                _syncLocks[spaceId] = sem;
            }
            return sem;
        }
    }

    public List<ExtensionRecord> ListForSpace(string spaceId) =>
        _index.Extensions.Where(e => e.Spaces.ContainsKey(spaceId)).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public ExtensionRecord? FindForSpace(string spaceId, string key) =>
        _index.Extensions.FirstOrDefault(e => e.Key == key && e.Spaces.ContainsKey(spaceId));

    static void TryDeleteDir(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
    }

    // ───────────────────────────── Chrome Web Store ─────────────────────────────

    public static string? ParseStoreId(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var m = StoreIdRx.Match(input.Trim());
        return m.Success ? m.Groups[1].Value : null;
    }

    public async Task<ExtensionRecord> InstallFromStoreAsync(
        string spaceId, CoreWebView2Profile profile, string input, string? browserVersion, CancellationToken ct = default)
    {
        var id = ParseStoreId(input)
            ?? throw new InvalidOperationException("Paste a Chrome Web Store link or a 32-character extension ID.");

        var existing = _index.Extensions.FirstOrDefault(e => e.StoreId == id || e.ExtensionId.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            if (existing.Spaces.ContainsKey(spaceId))
                throw new InvalidOperationException($"{existing.Name} is already installed in this space.");
            if (File.Exists(Path.Combine(_root, existing.Key, "manifest.json")))
            {
                existing.Spaces[spaceId] = true;
                SaveIndex();
                try { await SyncCoreAsync(spaceId, profile, existing); }
                catch { existing.Spaces.Remove(spaceId); SaveIndex(); throw; }
                return existing;
            }
        }

        var prod = string.IsNullOrWhiteSpace(browserVersion) ? "159.0.0.0" : browserVersion.Trim();
        var url = "https://clients2.google.com/service/update2/crx?response=redirect&prodversion="
            + Uri.EscapeDataString(prod)
            + "&acceptformat=crx2,crx3&x=" + Uri.EscapeDataString("id=" + id + "&uc");

        byte[] crx;
        try
        {
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
            {
                if ((int)resp.StatusCode == 404)
                    throw new InvalidOperationException("That extension ID wasn't found on the Chrome Web Store.");
                throw new InvalidOperationException($"The Chrome Web Store answered {(int)resp.StatusCode}. Try again in a moment.");
            }
            if (resp.Content.Headers.ContentLength is long cl && cl > MaxArchiveBytes)
                throw new InvalidOperationException("That extension package is too large to install.");
            using var ms = new MemoryStream();
            await using (var stream = await resp.Content.ReadAsStreamAsync(ct))
            {
                var buf = new byte[81920];
                int n;
                while ((n = await stream.ReadAsync(buf, ct)) > 0)
                {
                    if (ms.Length + n > MaxArchiveBytes)
                        throw new InvalidOperationException("That extension package is too large to install.");
                    ms.Write(buf, 0, n);
                }
            }
            crx = ms.ToArray();
        }
        catch (InvalidOperationException) { throw; }
        catch (OperationCanceledException) { throw new InvalidOperationException("The Chrome Web Store took too long to answer. Try again."); }
        catch (Exception) { throw new InvalidOperationException("Couldn't reach the Chrome Web Store. Check your connection and try again."); }

        if (!HasMagic(crx, "Cr24"))
            throw new InvalidOperationException("The Chrome Web Store didn't return an extension package.");

        var prepared = await Task.Run(() => PreparePackage(crx, isCrx: true, wantedId: id, source: "Chrome Web Store", forcedKey: id), ct);
        return await FinalizePreparedAsync(spaceId, profile, prepared);
    }

    // ───────────────────────────── local installs ─────────────────────────────

    public async Task<ExtensionRecord> InstallFromFolderAsync(string spaceId, CoreWebView2Profile profile, string folder)
    {
        var src = Path.GetFullPath(folder);
        if (!File.Exists(Path.Combine(src, "manifest.json")))
            throw new InvalidOperationException("That folder doesn't contain a manifest.json at its top level, so it isn't an unpacked extension.");

        var prepared = await Task.Run(() =>
        {
            var stage = NewStageDir();
            try
            {
                CopyFolder(src, stage);
                var manifest = ParseManifest(Path.Combine(stage, "manifest.json"));
                var id = "";
                if (manifest["key"] is JsonValue kv && kv.TryGetValue<string>(out var keyB64))
                {
                    try { id = ComputeId(Convert.FromBase64String(keyB64)); } catch { id = ""; }
                }
                var meta = ReadMeta(stage, manifest);
                // Keyless folders: derive the local key from the source path so re-installing the
                // same folder maps to the same record instead of piling up copies.
                var norm = src.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToLowerInvariant();
                return new Prepared
                {
                    StageDir = stage,
                    Record = new ExtensionRecord
                    {
                        ExtensionId = id,
                        Key = id.Length > 0 ? id : LocalKey("folder:" + norm),
                        Name = meta.Name,
                        Version = meta.Version,
                        Description = meta.Description,
                        Icon = meta.Icon,
                        OptionsPage = meta.OptionsPage,
                        PopupPage = meta.PopupPage,
                        Source = "Unpacked folder",
                        InstalledAt = DateTimeOffset.Now,
                    },
                };
            }
            catch
            {
                TryDeleteDir(stage);
                throw;
            }
        });
        return await FinalizePreparedAsync(spaceId, profile, prepared);
    }

    public async Task<ExtensionRecord> InstallFromArchiveAsync(string spaceId, CoreWebView2Profile profile, string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            throw new InvalidOperationException("That file no longer exists.");
        var fi = new FileInfo(filePath);
        if (fi.Length < 4) throw new InvalidOperationException("That file isn't a valid .crx or .zip extension package.");
        if (fi.Length > MaxArchiveBytes) throw new InvalidOperationException("That extension package is too large to install.");

        var data = await File.ReadAllBytesAsync(filePath);
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var isCrx = HasMagic(data, "Cr24");
        if (!isCrx && !(data.Length >= 4 && data[0] == (byte)'P' && data[1] == (byte)'K'))
            throw new InvalidOperationException("That file isn't a valid .crx or .zip extension package.");
        var source = ext == ".crx" || isCrx ? "CRX package" : "ZIP package";
        var prepared = await Task.Run(() => PreparePackage(data, isCrx, wantedId: null, source: source, forcedKey: null));
        return await FinalizePreparedAsync(spaceId, profile, prepared);
    }

    // ───────────────────────────── enable / remove / sync ─────────────────────────────

    public async Task<ExtensionRecord> SetEnabledAsync(string spaceId, CoreWebView2Profile profile, string key, bool enabled)
    {
        var rec = FindForSpace(spaceId, key)
            ?? throw new InvalidOperationException("That extension is no longer installed in this space.");
        var old = rec.Spaces[spaceId];
        if (old == enabled) return rec;
        rec.Spaces[spaceId] = enabled;
        SaveIndex();
        try { await SyncCoreAsync(spaceId, profile, rec); }
        catch
        {
            rec.Spaces[spaceId] = old;
            SaveIndex();
            throw;
        }
        return rec;
    }

    public async Task RemoveAsync(string spaceId, CoreWebView2Profile profile, string key)
    {
        var rec = FindForSpace(spaceId, key);
        if (rec == null) return;
        rec.Spaces.Remove(spaceId);
        SaveIndex();
        await SyncCoreAsync(spaceId, profile, null);
        if (rec.Spaces.Count == 0 && _index.Extensions.Remove(rec))
        {
            SaveIndex();
            TryDeleteDir(Path.Combine(_root, rec.Key));
        }
    }

    /// <summary>Makes the running profile match the extension list for this space. Never throws.</summary>
    public async Task SyncProfileAsync(string spaceId, CoreWebView2Profile profile)
    {
        try { await SyncCoreAsync(spaceId, profile, null); } catch { }
    }

    async Task SyncCoreAsync(string spaceId, CoreWebView2Profile profile, ExtensionRecord? strictRec)
    {
        var sem = LockFor(spaceId);
        await sem.WaitAsync();
        try
        {
            IReadOnlyList<CoreWebView2BrowserExtension> existing;
            try { existing = await profile.GetBrowserExtensionsAsync(); }
            catch (Exception ex)
            {
                if (strictRec != null)
                    throw new InvalidOperationException($"Couldn't read this space's extensions: {ex.Message}", ex);
                return;
            }

            var byId = new Dictionary<string, CoreWebView2BrowserExtension>(StringComparer.OrdinalIgnoreCase);
            foreach (var ext in existing) byId[ext.Id] = ext;

            bool changed = false;
            foreach (var rec in _index.Extensions.ToList())
            {
                bool desired = rec.Spaces.ContainsKey(spaceId);
                CoreWebView2BrowserExtension? live = null;
                if (rec.ExtensionId.Length > 0) byId.TryGetValue(rec.ExtensionId, out live);
                bool isStrict = ReferenceEquals(rec, strictRec);

                if (desired)
                {
                    bool wantEnabled = rec.Spaces[spaceId];
                    if (live != null)
                    {
                        if (live.IsEnabled != wantEnabled)
                        {
                            try { await live.EnableAsync(wantEnabled); }
                            catch (Exception ex)
                            {
                                if (isStrict)
                                    throw new InvalidOperationException($"Couldn't {(wantEnabled ? "enable" : "disable")} {rec.Name}: {ex.Message}", ex);
                            }
                        }
                        continue;
                    }

                    var folder = Path.GetFullPath(Path.Combine(_root, rec.Key));
                    if (!File.Exists(Path.Combine(folder, "manifest.json")))
                    {
                        if (isStrict)
                            throw new InvalidOperationException($"{rec.Name} is missing its stored files. Remove it and install it again.");
                        continue;
                    }

                    try
                    {
                        var added = await profile.AddBrowserExtensionAsync(folder);
                        var oldId = rec.ExtensionId;
                        rec.ExtensionId = added.Id;
                        if (added.Id != oldId) changed = true;
                        if (!string.IsNullOrWhiteSpace(added.Name) && added.Name != rec.Name)
                        {
                            rec.Name = added.Name;
                            changed = true;
                        }
                        if (added.IsEnabled != wantEnabled)
                        {
                            try { await added.EnableAsync(wantEnabled); }
                            catch (Exception ex)
                            {
                                if (isStrict)
                                    throw new InvalidOperationException($"Couldn't {(wantEnabled ? "enable" : "disable")} {rec.Name}: {ex.Message}", ex);
                            }
                        }
                    }
                    catch (InvalidOperationException) { if (isStrict) throw; }
                    catch (Exception ex)
                    {
                        if (isStrict)
                            throw new InvalidOperationException($"Couldn't load {rec.Name}: {ex.Message}", ex);
                    }
                }
                else if (live != null)
                {
                    try { await live.RemoveAsync(); } catch { }
                }
            }
            if (changed) SaveIndex();
        }
        finally
        {
            sem.Release();
        }
    }

    async Task<ExtensionRecord> FinalizePreparedAsync(string spaceId, CoreWebView2Profile profile, Prepared prepared)
    {
        var rec = prepared.Record;
        var stage = prepared.StageDir;
        try
        {
            var existing = rec.ExtensionId.Length > 0
                ? _index.Extensions.FirstOrDefault(e => e.ExtensionId.Equals(rec.ExtensionId, StringComparison.OrdinalIgnoreCase))
                : null;
            existing ??= _index.Extensions.FirstOrDefault(e => e.Key.Equals(rec.Key, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                TryDeleteDir(stage);
                if (existing.Spaces.ContainsKey(spaceId))
                    throw new InvalidOperationException($"{existing.Name} is already installed in this space.");
                if (!File.Exists(Path.Combine(_root, existing.Key, "manifest.json")))
                    throw new InvalidOperationException("An existing copy of this extension is incomplete. Remove it first, then try again.");
                existing.Spaces[spaceId] = true;
                SaveIndex();
                try { await SyncCoreAsync(spaceId, profile, existing); }
                catch
                {
                    existing.Spaces.Remove(spaceId);
                    SaveIndex();
                    throw;
                }
                return existing;
            }

            var final = Path.Combine(_root, rec.Key);
            if (Directory.Exists(final))
            {
                try { Directory.Delete(final, true); }
                catch { throw new InvalidOperationException("An old copy of this extension is still in use. Restart Noxium and try again."); }
            }
            Directory.Move(stage, final);
            rec.Spaces[spaceId] = true;
            _index.Extensions.Add(rec);
            SaveIndex();
            try { await SyncCoreAsync(spaceId, profile, rec); }
            catch
            {
                _index.Extensions.Remove(rec);
                SaveIndex();
                TryDeleteDir(final);
                throw;
            }
            return rec;
        }
        catch
        {
            if (Directory.Exists(stage)) TryDeleteDir(stage);
            throw;
        }
    }

    // ───────────────────────────── packages & manifests ─────────────────────────────

    string NewStageDir()
    {
        var dir = Path.Combine(_root, ".stage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static string LocalKey(string seed)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(seed), hash);
        return "loc-" + Convert.ToHexString(hash[..6]).ToLowerInvariant();
    }

    static bool HasMagic(byte[] d, string magic)
    {
        if (d.Length < magic.Length) return false;
        for (int i = 0; i < magic.Length; i++) if (d[i] != (byte)magic[i]) return false;
        return true;
    }

    Prepared PreparePackage(byte[] data, bool isCrx, string? wantedId, string source, string? forcedKey)
    {
        byte[]? pubKey = null;
        string? crxId = null;
        int zipOffset = 0;
        if (isCrx)
        {
            var info = ParseCrx(data);
            pubKey = info.PublicKey;
            crxId = info.ExtensionId;
            zipOffset = info.ZipOffset;
            if (wantedId != null)
            {
                if (!string.Equals(crxId, wantedId, StringComparison.Ordinal))
                    throw new InvalidOperationException("The downloaded package didn't match that extension ID.");
                if (pubKey == null || ComputeId(pubKey) != wantedId)
                    throw new InvalidOperationException("The downloaded package didn't include a matching signing key.");
            }
        }
        else if (!(data.Length >= 4 && data[0] == (byte)'P' && data[1] == (byte)'K'))
        {
            throw new InvalidDataException("That file isn't a valid .crx or .zip extension package.");
        }

        if (zipOffset < 0 || zipOffset >= data.Length)
            throw new InvalidDataException("That extension package is damaged or incomplete.");

        var stage = NewStageDir();
        try
        {
            using (var zip = new MemoryStream(data, zipOffset, data.Length - zipOffset, writable: false))
                ExtractZip(zip, stage);

            var manifestPath = Path.Combine(stage, "manifest.json");
            if (!File.Exists(manifestPath))
                throw new InvalidDataException("That package has no manifest.json, so it isn't a browser extension.");
            var manifest = ParseManifest(manifestPath);

            string manifestKeyId = "";
            if (pubKey != null)
            {
                manifest["key"] = Convert.ToBase64String(pubKey);
                WriteManifest(manifestPath, manifest);
                manifestKeyId = ComputeId(pubKey);
            }
            else if (manifest["key"] is JsonValue kv && kv.TryGetValue<string>(out var keyB64))
            {
                try { manifestKeyId = ComputeId(Convert.FromBase64String(keyB64)); } catch { manifestKeyId = ""; }
            }

            var id = !string.IsNullOrEmpty(crxId) ? crxId : manifestKeyId;
            var meta = ReadMeta(stage, manifest);
            var rec = new ExtensionRecord
            {
                ExtensionId = id,
                // Keyless packages (no signing key, no manifest "key"): the same file maps to the
                // same local key, so installing it twice is recognised instead of duplicated.
                Key = forcedKey ?? (!string.IsNullOrEmpty(id) ? id : LocalKey("package:" + Convert.ToHexString(SHA256.HashData(data)))),
                Name = meta.Name,
                Version = meta.Version,
                Description = meta.Description,
                Icon = meta.Icon,
                OptionsPage = meta.OptionsPage,
                PopupPage = meta.PopupPage,
                Source = source,
                StoreId = wantedId ?? "",
                InstalledAt = DateTimeOffset.Now,
            };
            return new Prepared { StageDir = stage, Record = rec };
        }
        catch
        {
            TryDeleteDir(stage);
            throw;
        }
    }

    static JsonObject ParseManifest(string manifestPath)
    {
        try
        {
            var text = File.ReadAllText(manifestPath);
            return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            }) as JsonObject ?? throw new InvalidDataException("The extension's manifest.json isn't a JSON object.");
        }
        catch (InvalidDataException) { throw; }
        catch (Exception) { throw new InvalidDataException("The extension's manifest.json isn't valid JSON."); }
    }

    static void WriteManifest(string manifestPath, JsonObject manifest)
    {
        File.WriteAllText(manifestPath, manifest.ToJsonString(ManifestJson), new UTF8Encoding(false));
    }

    static CrxInfo ParseCrx(byte[] data)
    {
        if (!HasMagic(data, "Cr24") || data.Length < 12)
            throw new InvalidDataException("That .crx file is damaged or incomplete.");
        uint version = BitConverter.ToUInt32(data, 4);
        if (version == 3)
        {
            uint headerSize = BitConverter.ToUInt32(data, 8);
            if (headerSize == 0 || 12L + headerSize > data.Length || headerSize > 16 * 1024 * 1024)
                throw new InvalidDataException("That .crx file has a damaged header.");
            var top = ReadFields(data, 12, (int)headerSize);
            var proofs = new List<byte[]>();
            byte[]? crxIdBytes = null;
            foreach (var f in top)
            {
                if (f.Field == 2 && f.Bytes != null)
                {
                    var inner = ReadFields(f.Bytes, 0, f.Bytes.Length);
                    var pub = inner.FirstOrDefault(x => x.Field == 1 && x.Bytes != null).Bytes;
                    if (pub is { Length: > 0 }) proofs.Add(pub);
                }
                else if (f.Field == 10000 && f.Bytes != null)
                {
                    var inner = ReadFields(f.Bytes, 0, f.Bytes.Length);
                    crxIdBytes = inner.FirstOrDefault(x => x.Field == 1 && x.Bytes != null).Bytes;
                }
            }

            string? extId = crxIdBytes is { Length: 16 } ? IdFromBytes(crxIdBytes) : null;
            var matching = extId != null ? proofs.FirstOrDefault(p => ComputeId(p) == extId) : null;
            var pubKey = matching ?? (extId == null ? proofs.FirstOrDefault() : null);
            if (extId == null && pubKey != null) extId = ComputeId(pubKey);
            return new CrxInfo { ZipOffset = 12 + (int)headerSize, PublicKey = pubKey, ExtensionId = extId };
        }
        if (version == 2)
        {
            if (data.Length < 16) throw new InvalidDataException("That .crx file has a damaged header.");
            uint keyLen = BitConverter.ToUInt32(data, 8);
            uint sigLen = BitConverter.ToUInt32(data, 12);
            long offset = 16L + keyLen + sigLen;
            if (keyLen == 0 || keyLen > 64 * 1024 || offset >= data.Length)
                throw new InvalidDataException("That .crx file has a damaged header.");
            var pubKey = new byte[keyLen];
            Array.Copy(data, 16, pubKey, 0, keyLen);
            return new CrxInfo { ZipOffset = (int)offset, PublicKey = pubKey, ExtensionId = ComputeId(pubKey) };
        }
        throw new InvalidDataException("That .crx file uses an unsupported CRX version.");
    }

    readonly record struct ProtoField(int Field, int Wire, byte[]? Bytes, ulong Varint)
    {
        public static ProtoField Missing => new(-1, -1, null, 0);
    }

    static bool TryReadVarint(byte[] b, ref int i, int end, out ulong value)
    {
        value = 0;
        int shift = 0;
        while (i < end && shift < 64)
        {
            byte c = b[i++];
            value |= (ulong)(c & 0x7F) << shift;
            if ((c & 0x80) == 0) return true;
            shift += 7;
        }
        return false;
    }

    static List<ProtoField> ReadFields(byte[] b, int offset, int count)
    {
        var list = new List<ProtoField>();
        int i = offset, end = offset + count;
        if (offset < 0 || count < 0 || end > b.Length) throw new InvalidDataException("That .crx file has a damaged header.");
        while (i < end)
        {
            if (!TryReadVarint(b, ref i, end, out var tag)) throw new InvalidDataException("That .crx file has a damaged header.");
            int field = (int)(tag >> 3), wire = (int)(tag & 7);
            if (field <= 0) throw new InvalidDataException("That .crx file has a damaged header.");
            if (wire == 0)
            {
                if (!TryReadVarint(b, ref i, end, out var v)) throw new InvalidDataException("That .crx file has a damaged header.");
                list.Add(new ProtoField(field, wire, null, v));
            }
            else if (wire == 2)
            {
                if (!TryReadVarint(b, ref i, end, out var len) || len > (ulong)(end - i)) throw new InvalidDataException("That .crx file has a damaged header.");
                var bytes = new byte[(int)len];
                Array.Copy(b, i, bytes, 0, (int)len);
                i += (int)len;
                list.Add(new ProtoField(field, wire, bytes, 0));
            }
            else if (wire == 1) { if (end - i < 8) throw new InvalidDataException("That .crx file has a damaged header."); i += 8; }
            else if (wire == 5) { if (end - i < 4) throw new InvalidDataException("That .crx file has a damaged header."); i += 4; }
            else throw new InvalidDataException("That .crx file has a damaged header.");
        }
        return list;
    }

    public static string ComputeId(byte[] publicKey)
    {
        var hash = SHA256.HashData(publicKey);
        return IdFromBytes(hash.AsSpan(0, 16));
    }

    static string IdFromBytes(ReadOnlySpan<byte> id)
    {
        var sb = new StringBuilder(id.Length * 2);
        foreach (var b in id)
        {
            sb.Append((char)('a' + (b >> 4)));
            sb.Append((char)('a' + (b & 15)));
        }
        return sb.ToString();
    }

    static void ExtractZip(Stream zipStream, string destDir)
    {
        var root = Path.GetFullPath(destDir);
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);
        long total = 0;
        int count = 0;
        var buf = new byte[81920];
        foreach (var entry in archive.Entries)
        {
            if (++count > MaxArchiveEntries) throw new InvalidDataException("That package has too many files.");
            var name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/')) continue;
            if (name.Length == 0 || name.Length > 400) throw new InvalidDataException("That package contains an invalid file path.");
            if (name.StartsWith('/') || name.Contains(':')) throw new InvalidDataException("That package contains an unsafe file path.");
            var parts = name.Split('/');
            foreach (var p in parts)
                if (p.Length == 0 || p is "." or "..") throw new InvalidDataException("That package contains an unsafe file path.");
            var dest = Path.GetFullPath(Path.Combine(root, Path.Combine(parts)));
            if (!dest.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("That package contains an unsafe file path.");
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            using var es = entry.Open();
            using var fs = File.Create(dest);
            int n;
            while ((n = es.Read(buf, 0, buf.Length)) > 0)
            {
                total += n;
                if (total > MaxArchiveBytes) throw new InvalidDataException("That package is too large to install.");
                fs.Write(buf, 0, n);
            }
        }
    }

    static void CopyFolder(string src, string dest)
    {
        var srcRoot = Path.GetFullPath(src);
        var stack = new Stack<string>();
        stack.Push(srcRoot);
        int files = 0;
        long bytes = 0;
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue;
                var rel = Path.GetRelativePath(srcRoot, sub);
                var parts = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (parts.Any(p => p.Length == 0 || p is "." or "..")) continue;
                Directory.CreateDirectory(Path.Combine(dest, rel));
                stack.Push(sub);
            }
            foreach (var f in Directory.EnumerateFiles(dir))
            {
                var fi = new FileInfo(f);
                if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (++files > MaxArchiveEntries) throw new InvalidDataException("That folder has too many files to copy.");
                bytes += fi.Length;
                if (bytes > MaxArchiveBytes) throw new InvalidDataException("That folder is too large to install.");
                var rel = Path.GetRelativePath(srcRoot, f);
                var target = Path.Combine(dest, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(f, target, true);
            }
        }
    }

    // ───────────────────────────── manifest metadata ─────────────────────────────

    static string JsonStr(JsonObject o, string name) =>
        o[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    static string SafePage(string? raw)
    {
        var p = (raw ?? "").Trim().TrimStart('/');
        if (p.Length == 0 || p.Length > 300) return "";
        if (p.Contains(':') || p.Contains('\\') || p.StartsWith("//")) return "";
        foreach (var seg in p.Split('/'))
            if (seg is ".." or ".") return "";
        return p;
    }

    static ExtMeta ReadMeta(string folder, JsonObject manifest)
    {
        var messages = LoadMessages(folder, JsonStr(manifest, "default_locale"));
        string Localize(string s) => MsgRx.Replace(s, m =>
            messages.TryGetValue(m.Groups[1].Value, out var val) ? val : m.Value);

        var meta = new ExtMeta
        {
            Name = Localize(JsonStr(manifest, "name")).Trim(),
            Version = JsonStr(manifest, "version").Trim(),
            Description = Localize(JsonStr(manifest, "description")).Trim(),
        };
        if (meta.Name.Length == 0) meta.Name = "Unnamed extension";
        if (meta.Name.Length > 120) meta.Name = meta.Name[..120];
        if (meta.Description.Length > 400) meta.Description = meta.Description[..400];
        if (meta.Version.Length > 40) meta.Version = meta.Version[..40];

        var opt = JsonStr(manifest, "options_page");
        if (opt.Length == 0 && manifest["options_ui"] is JsonObject oui) opt = JsonStr(oui, "page");
        meta.OptionsPage = SafePage(opt);

        var pop = "";
        if (manifest["action"] is JsonObject act) pop = JsonStr(act, "default_popup");
        if (pop.Length == 0 && manifest["page_action"] is JsonObject pact) pop = JsonStr(pact, "default_popup");
        meta.PopupPage = SafePage(pop);

        meta.Icon = ReadIcon(folder, manifest);
        return meta;
    }

    static Dictionary<string, string> LoadMessages(string folder, string defaultLocale)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var localesDir = Path.Combine(folder, "_locales");
        if (!Directory.Exists(localesDir)) return dict;
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(defaultLocale)) candidates.Add(defaultLocale);
        candidates.Add("en");
        candidates.Add("en_US");
        foreach (var loc in candidates)
        {
            string? dir = null;
            try
            {
                dir = Directory.EnumerateDirectories(localesDir)
                    .FirstOrDefault(d => Path.GetFileName(d).Equals(loc, StringComparison.OrdinalIgnoreCase));
            }
            catch { }
            if (dir == null) continue;
            var file = Path.Combine(dir, "messages.json");
            if (!File.Exists(file)) continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip,
                });
                if (doc.RootElement.ValueKind != JsonValueKind.Object) continue;
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.Object
                        && prop.Value.TryGetProperty("message", out var m)
                        && m.ValueKind == JsonValueKind.String)
                    {
                        var val = m.GetString() ?? "";
                        if (!dict.ContainsKey(prop.Name)) dict[prop.Name] = val;
                    }
                }
                if (dict.Count > 0) break;
            }
            catch { }
        }
        return dict;
    }

    static string ReadIcon(string folder, JsonObject manifest)
    {
        if (manifest["icons"] is not JsonObject icons) return "";
        var choices = new List<(int Size, string Path)>();
        foreach (var kv in icons)
        {
            if (!int.TryParse(kv.Key, out var size)) continue;
            if (kv.Value is JsonValue v && v.TryGetValue<string>(out var p) && !string.IsNullOrWhiteSpace(p))
                choices.Add((size, p));
        }
        var ordered = choices.Where(c => c.Size <= 128).OrderByDescending(c => c.Size)
            .Concat(choices.Where(c => c.Size > 128).OrderBy(c => c.Size));
        var root = Path.GetFullPath(folder);
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        foreach (var (_, rel) in ordered)
        {
            var safe = SafePage(rel);
            if (safe.Length == 0 || safe.Contains('?') || safe.Contains('#')) continue;
            var full = Path.GetFullPath(Path.Combine(root, safe.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) continue;
            var mime = Path.GetExtension(full).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                ".bmp" => "image/bmp",
                ".ico" => "image/x-icon",
                _ => "",
            };
            if (mime.Length == 0) continue;
            try
            {
                var fi = new FileInfo(full);
                if (fi.Length <= 0 || fi.Length > MaxIconBytes) continue;
                return "data:" + mime + ";base64," + Convert.ToBase64String(File.ReadAllBytes(full));
            }
            catch { }
        }
        return "";
    }
}
