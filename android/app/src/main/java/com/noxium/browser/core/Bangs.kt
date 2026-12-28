package com.noxium.browser.core

/** A local, offline !bang shortcut. Ported 1:1 from Noxium's Windows `src\Bangs.cs`. */
data class Bang(val trigger: String, val name: String, val searchUrl: String, val homeUrl: String)

/**
 * Local, offline !bang shortcuts resolved before any network call: "!g cats" goes straight to
 * Google, "!w cats" to Wikipedia, "!yt cats" to YouTube, and so on. No remote lookup, no tracking.
 */
object Bangs {
    val all: List<Bang> = listOf(
        Bang("g", "Google", "https://www.google.com/search?q={q}", "https://www.google.com"),
        Bang("ddg", "DuckDuckGo", "https://duckduckgo.com/?q={q}", "https://duckduckgo.com"),
        Bang("b", "Bing", "https://www.bing.com/search?q={q}", "https://www.bing.com"),
        Bang("brave", "Brave Search", "https://search.brave.com/search?q={q}", "https://search.brave.com"),
        Bang("sp", "Startpage", "https://www.startpage.com/sp/search?query={q}", "https://www.startpage.com"),
        Bang("e", "Ecosia", "https://www.ecosia.org/search?q={q}", "https://www.ecosia.org"),
        Bang("yt", "YouTube", "https://www.youtube.com/results?search_query={q}", "https://www.youtube.com"),
        Bang("w", "Wikipedia", "https://en.wikipedia.org/w/index.php?search={q}", "https://en.wikipedia.org"),
        Bang("gh", "GitHub", "https://github.com/search?q={q}", "https://github.com"),
        Bang("so", "Stack Overflow", "https://stackoverflow.com/search?q={q}", "https://stackoverflow.com"),
        Bang("mdn", "MDN", "https://developer.mozilla.org/en-US/search?q={q}", "https://developer.mozilla.org"),
        Bang("npm", "npm", "https://www.npmjs.com/search?q={q}", "https://www.npmjs.com"),
        Bang("nuget", "NuGet", "https://www.nuget.org/packages?q={q}", "https://www.nuget.org"),
        Bang("pypi", "PyPI", "https://pypi.org/search/?q={q}", "https://pypi.org"),
        Bang("imdb", "IMDb", "https://www.imdb.com/find/?q={q}", "https://www.imdb.com"),
        Bang("a", "Amazon", "https://www.amazon.com/s?k={q}", "https://www.amazon.com"),
        Bang("r", "Reddit", "https://www.reddit.com/search/?q={q}", "https://www.reddit.com"),
        Bang("maps", "Google Maps", "https://www.google.com/maps/search/{q}", "https://maps.google.com"),
        Bang("img", "Google Images", "https://www.google.com/search?tbm=isch&q={q}", "https://images.google.com"),
        Bang("tr", "Google Translate", "https://translate.google.com/?text={q}", "https://translate.google.com"),
        Bang("wa", "Wolfram Alpha", "https://www.wolframalpha.com/input?i={q}", "https://www.wolframalpha.com"),
        Bang("arch", "Arch Wiki", "https://wiki.archlinux.org/index.php?search={q}", "https://wiki.archlinux.org"),
    )

    fun find(trigger: String): Bang? =
        all.firstOrNull { it.trigger.equals(trigger, ignoreCase = true) }

    data class Parsed(val bang: Bang, val query: String)

    /** Splits "!trigger query" into its parts. Returns null when the input is not a known bang. */
    fun parse(input: String?): Parsed? {
        val t = (input ?: "").trim()
        if (t.length < 2 || t[0] != '!') return null
        val sp = t.indexOfFirst { it == ' ' || it == '\t' }
        val trigger = if (sp < 0) t.substring(1) else t.substring(1, sp)
        val found = find(trigger) ?: return null
        val query = if (sp < 0) "" else t.substring(sp + 1).trim()
        return Parsed(found, query)
    }

    /** Resolves a known bang to the URL it should open (site home when no query is given). */
    fun resolve(input: String?): String? {
        val parsed = parse(input) ?: return null
        return if (parsed.query.isEmpty()) parsed.bang.homeUrl
        else parsed.bang.searchUrl.replace("{q}", UrlResolver.escapeQuery(parsed.query))
    }

    /** Triggers starting with the typed prefix (or the first few when the prefix is empty). */
    fun matching(prefix: String?, limit: Int = 6): List<Bang> {
        var p = (prefix ?: "").trim()
        if (p.startsWith("!")) p = p.substring(1)
        if (p.isEmpty()) return all.take(limit)
        return all.filter { it.trigger.startsWith(p, ignoreCase = true) }.take(limit)
    }
}
