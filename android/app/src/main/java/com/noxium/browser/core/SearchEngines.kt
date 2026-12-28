package com.noxium.browser.core

/** Search engine table, ported from Noxium's Windows `src\Models.cs`. */
data class SearchEngine(val id: String, val name: String, val urlTemplate: String)

object SearchEngines {
    val all: List<SearchEngine> = listOf(
        SearchEngine("duckduckgo", "DuckDuckGo", "https://duckduckgo.com/?q={q}"),
        SearchEngine("google", "Google", "https://www.google.com/search?q={q}"),
        SearchEngine("bing", "Bing", "https://www.bing.com/search?q={q}"),
        SearchEngine("brave", "Brave Search", "https://search.brave.com/search?q={q}"),
        SearchEngine("startpage", "Startpage", "https://www.startpage.com/sp/search?query={q}"),
        SearchEngine("ecosia", "Ecosia", "https://www.ecosia.org/search?q={q}"),
    )

    fun get(id: String?): SearchEngine = all.firstOrNull { it.id == id } ?: all[0]

    fun searchUrl(id: String?, query: String): String =
        get(id).urlTemplate.replace("{q}", UrlResolver.escapeQuery(query))
}
