package com.noxium.browser.core

import java.net.URLEncoder

/**
 * Turns whatever the user typed into a logical destination, following Noxium's Windows
 * `ResolveInput` / `LooksLikeUrl` rules:
 *  - "" = a fresh New Tab (clock page)
 *  - "noxium://history" / "bookmarks" / "downloads" / "extensions" / "settings" / "welcome"
 *  - "http(s)://…" = a web page
 */
object UrlResolver {
    val internalSections = setOf("history", "bookmarks", "downloads", "extensions", "settings", "welcome")

    fun escapeQuery(query: String): String =
        URLEncoder.encode(query, "UTF-8").replace("+", "%20")

    fun isHttp(url: String?): Boolean {
        val u = url ?: return false
        return u.startsWith("http://", ignoreCase = true) || u.startsWith("https://", ignoreCase = true)
    }

    fun isInternal(url: String?): Boolean = (url ?: "").startsWith("noxium://", ignoreCase = true)

    /** Returns the internal section name for a noxium:// URL, or null. */
    fun internalSection(url: String?): String? {
        val u = url ?: return null
        if (!u.startsWith("noxium://", ignoreCase = true)) return null
        val sec = u.substring(9).trim('/').lowercase()
        return sec.ifEmpty { "newtab" }
    }

    fun hasWebScheme(q: String): Boolean =
        q.startsWith("http://", ignoreCase = true) ||
            q.startsWith("https://", ignoreCase = true) ||
            q.startsWith("file://", ignoreCase = true) ||
            q.startsWith("about:", ignoreCase = true) ||
            q.startsWith("data:", ignoreCase = true) ||
            q.startsWith("view-source:", ignoreCase = true)

    /** Mirrors `MainWindow.Chrome.cs` LooksLikeUrl: no whitespace, dotted host with a valid TLD or an IPv4-like host. */
    fun looksLikeUrl(q: String): String? {
        if (q.isEmpty() || q.any { it.isWhitespace() }) return null
        if (q.startsWith("http://", ignoreCase = true) || q.startsWith("https://", ignoreCase = true)) return q
        val lower = q.lowercase()
        if (lower.startsWith("localhost") || lower.startsWith("127.0.0.1") || lower.startsWith("192.168.") ||
            lower.startsWith("10.") || lower.startsWith("[::1]")
        ) {
            return "http://$q"
        }
        val slash = q.indexOf('/')
        var hostPart = if (slash >= 0) q.substring(0, slash) else q
        val qm = hostPart.indexOf('?')
        if (qm >= 0) hostPart = hostPart.substring(0, qm)
        val colon = hostPart.indexOf(':')
        val host = if (colon >= 0) hostPart.substring(0, colon) else hostPart
        if (host.isEmpty() || !host.contains('.')) return null
        val labels = host.split('.').filter { it.isNotEmpty() }
        if (labels.size < 2) return null
        if (labels.any { it.startsWith('-') || it.endsWith('-') }) return null
        val tld = labels.last()
        val allDigits = labels.all { label -> label.all { it.isDigit() } }
        val tldOk = tld.length >= 2 && tld.all { it.isLetter() }
        if (!allDigits && !tldOk) return null
        return "https://$q"
    }

    fun internalUrl(section: String): String {
        val sec = section.trim('/').lowercase()
        return when (sec) {
            "" -> ""
            "newtab" -> ""
            "bookmarks" -> "noxium://bookmarks"
            "downloads" -> "noxium://downloads"
            "extensions" -> "noxium://extensions"
            "settings" -> "noxium://settings"
            "setup", "welcome" -> "noxium://welcome"
            "history" -> "noxium://history"
            else -> "noxium://history"
        }
    }

    /** Resolves raw omnibox input to a logical URL ("" = New Tab, "noxium://…" = local page, else web URL). */
    fun resolve(raw: String?, searchEngineId: String?): String {
        val q = (raw ?: "").trim()
        if (q.isEmpty()) return ""
        if (q.startsWith("noxium://", ignoreCase = true)) return internalUrl(q.substring(9))
        if (hasWebScheme(q)) return q
        Bangs.resolve(q)?.let { return it }
        looksLikeUrl(q)?.let { return it }
        return SearchEngines.searchUrl(searchEngineId, q)
    }

    /** Pretty host for display: strips a leading "www." and returns "" for local pages. */
    fun prettyHost(url: String?): String {
        val u = (url ?: "").trim()
        if (u.isEmpty() || isInternal(u)) return ""
        return try {
            val parsed = java.net.URI(u)
            val host = parsed.host ?: return u
            if (host.startsWith("www.")) host.substring(4) else host
        } catch (_: Exception) {
            u
        }
    }
}
