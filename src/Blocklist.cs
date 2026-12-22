using System.IO;
namespace Noxium;

/// <summary>
/// Built-in content blocker. A curated list of ad / tracker / analytics hosts, plus an optional
/// user list at %LOCALAPPDATA%\Noxium\blocklist.txt (one host per line, # comments allowed).
/// Matching is host-based (domain or any subdomain). Not a replacement for a full filter-list engine.
/// </summary>
public static class Blocklist
{
    public static readonly string[] Domains =
    {
        // Google ads / analytics
        "doubleclick.net", "googlesyndication.com", "googleadservices.com", "googletagservices.com",
        "google-analytics.com", "googletagmanager.com", "adservice.google.com", "2mdn.net",
        "admob.com", "app-measurement.com", "urchin.com",
        // Amazon / Microsoft ads & telemetry
        "amazon-adsystem.com", "assoc-amazon.com", "adsymptotic.com", "bat.bing.com", "ads.microsoft.com",
        "clarity.ms", "appcenter.ms",
        // Measurement / audience
        "scorecardresearch.com", "quantserve.com", "quantcount.com", "comscore.com", "omtrdc.net",
        "demdex.net", "everesttech.net", "adobedtm.com", "2o7.net", "imrworldwide.com",
        "nielsen.com", "kochava.com", "adjust.com", "appsflyer.com", "branch.io", "singular.net",
        "adsrvr.org", "thetradedesk.com", "bluekai.com", "exelator.com", "mathtag.com", "turn.com",
        "rlcdn.com", "agkn.com", "krxd.net", "tapad.com", "simpli.fi", "zeotap.com", "id5-sync.com",
        "liadm.com", "pippio.com", "rkdms.com", "adsafeprotected.com", "doubleverify.com", "moatads.com",
        "integralads.com", "confiant-integrations.net", "adscore.com", "geoedge.be",
        // SSP / exchanges / native ads
        "taboola.com", "outbrain.com", "criteo.com", "criteo.net", "adnxs.com", "appnexus.com",
        "rubiconproject.com", "pubmatic.com", "openx.net", "casalemedia.com", "indexww.com",
        "bidswitch.net", "sharethrough.com", "teads.tv", "spotxchange.com", "spotx.tv", "33across.com",
        "gumgum.com", "districtm.io", "sonobi.com", "loopme.me", "adform.net", "smartadserver.com",
        "media.net", "revcontent.com", "mgid.com", "zergnet.com", "popads.net", "propellerads.com",
        "adroll.com", "hadronid.net", "lijit.com", "sovrn.com", "contextweb.com",
        "pulsepoint.com", "yieldmo.com", "emxdgt.com", "rhythmone.com", "tremorhub.com", "teads.com",
        // Analytics / session replay / A-B testing
        "hotjar.com", "hotjar.io", "fullstory.com", "mouseflow.com", "mixpanel.com", "segment.com",
        "segment.io", "amplitude.com", "heap.io", "heapanalytics.com", "newrelic.com", "nr-data.net",
        "optimizely.com", "vwo.com", "crazyegg.com", "luckyorange.com", "inspectlet.com", "bugsnag.com",
        "statcounter.com", "histats.com", "clicky.com", "getclicky.com", "mc.yandex.ru", "top.mail.ru",
        "rating.mail.ru", "top-fwz1.mail.ru", "sentry-cdn.com",
        // Social pixels & tracking
        "addthis.com", "sharethis.com", "po.st", "connect.facebook.net", "an.facebook.com", "pixel.facebook.com",
        "ads.linkedin.com", "px.ads.linkedin.com", "analytics.tiktok.com", "ads.tiktok.com",
        "static.ads-twitter.com", "analytics.twitter.com", "ads-twitter.com", "ct.pinterest.com",
        "log.pinterest.com", "analytics.pinterest.com", "alb.reddit.com", "px.quora.com",
        "ads.pinterest.com", "ads.reddit.com",
        // Push / pop-up networks
        "onesignal.com", "pushengage.com", "pushcrew.com", "subscribers.com", "izooto.com",
        "cleverpush.com", "webpushr.com", "sendpulse.com", "notix.io", "ad-maven.com",
    };

    static readonly HashSet<string> Set = new(StringComparer.OrdinalIgnoreCase);
    static readonly object Gate = new();
    static bool _withUserList;

    static Blocklist()
    {
        foreach (var d in Domains) Set.Add(d.Trim().ToLowerInvariant());
    }

    public static int Count
    {
        get { lock (Gate) return Set.Count; }
    }

    public static string UserListPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Noxium", "blocklist.txt");

    /// <summary>Re-reads the built-in list plus the user list (used after the user edits blocklist.txt).</summary>
    public static void ReloadUserList(string? dataDir = null)
    {
        lock (Gate)
        {
            Set.Clear();
            foreach (var d in Domains) Set.Add(d.Trim().ToLowerInvariant());
            _withUserList = false;
        }
        LoadUserList(dataDir);
    }

    public static void LoadUserList(string? dataDir = null)
    {
        lock (Gate)
        {
            if (_withUserList) return;
            _withUserList = true;
            try
            {
                var path = dataDir != null ? Path.Combine(dataDir, "blocklist.txt") : UserListPath;
                if (!File.Exists(path)) return;
                foreach (var raw in File.ReadAllLines(path))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith('#')) continue;
                    if (line.StartsWith("0.0.0.0 ")) line = line[8..].Trim();
                    else if (line.StartsWith("127.0.0.1 ")) line = line[10..].Trim();
                    line = line.ToLowerInvariant().TrimEnd('.');
                    if (line.Length == 0 || line.Contains(' ') || line.Contains('/')) continue;
                    if (line == "localhost" || line == "localhost.localdomain") continue;
                    Set.Add(line);
                }
            }
            catch { }
        }
    }

    public static bool IsBlocked(string host)
    {
        if (string.IsNullOrEmpty(host)) return false;
        host = host.ToLowerInvariant().TrimEnd('.');
        if (Set.Contains(host)) return true;
        int idx = host.IndexOf('.');
        while (idx > 0 && idx < host.Length - 1)
        {
            if (Set.Contains(host[(idx + 1)..])) return true;
            idx = host.IndexOf('.', idx + 1);
        }
        return false;
    }

    // ── tracking parameters ──
    static readonly HashSet<string> TrackingParams = new(StringComparer.OrdinalIgnoreCase)
    {
        "utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content", "utm_id", "utm_name",
        "utm_cid", "utm_reader", "utm_referrer", "utm_social", "utm_social-type", "utm_brand", "utm_creative_format",
        "utm_marketing_tactic", "utm_source_platform", "utm_campaign_id", "utm_adgroup", "utm_adgroupid",
        "fbclid", "gclid", "gbraid", "wbraid", "dclid", "gclsrc", "msclkid", "twclid", "ttclid",
        "li_fat_id", "mc_cid", "mc_eid", "igshid", "yclid", "_hsenc", "_hsmi", "hsctatracking",
        "vero_id", "vero_conv", "srsltid", "wickedid", "mkt_tok", "oly_enc_id", "oly_anon_id",
        "rb_clickid", "ref_src", "ref_url", "spm", "scm", "scm_id", "share_source", "share_medium",
        "share_plat", "share_session_id", "share_tag", "share_from", "trk", "trkCampaign", "irclickid",
    };

    public static bool IsTrackingParam(string key) => TrackingParams.Contains(Uri.UnescapeDataString(key));

    /// <summary>Removes known click-tracking parameters. Returns the cleaned URL, or the input if unchanged/invalid.</summary>
    public static string CleanUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return url;
        int q = url.IndexOf('?');
        if (q < 0) return url;
        string frag = "";
        int hash = url.IndexOf('#', q);
        string query;
        if (hash >= 0)
        {
            frag = url[hash..];
            query = url[(q + 1)..hash];
        }
        else query = url[(q + 1)..];
        if (query.Length == 0) return url;
        var parts = query.Split('&');
        bool removed = false;
        var kept = new List<string>(parts.Length);
        foreach (var p in parts)
        {
            if (p.Length == 0) continue;
            int eq = p.IndexOf('=');
            string key = eq >= 0 ? p[..eq] : p;
            if (TrackingParams.Contains(Uri.UnescapeDataString(key)))
            {
                removed = true;
                continue;
            }
            kept.Add(p);
        }
        if (!removed) return url;
        string basePart = url[..q];
        string newQuery = string.Join("&", kept);
        return basePart + (newQuery.Length > 0 ? "?" + newQuery : "") + frag;
    }
}
