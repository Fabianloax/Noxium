package com.noxium.browser.core

import com.noxium.browser.data.Bookmark
import com.noxium.browser.data.HistoryEntry
import com.noxium.browser.data.Tab

enum class SuggestionIcon { SEARCH, GLOBE, HISTORY, BOOKMARK, TAB, BANG, PAGE }

enum class SuggestionAction { NAVIGATE, SWITCH_TAB }

/** One row in the omnibox suggestion list. Pure data so it can be unit-tested on the JVM. */
data class Suggestion(
    val title: String,
    val subtitle: String,
    val badge: String,
    val icon: SuggestionIcon,
    val action: SuggestionAction,
    val value: String,
    val tileSeed: String? = null,
)

/**
 * Local-only omnibox suggestions, ported from Noxium's Windows `BuildSuggestions`
 * (src\MainWindow.Chrome.cs): other open tabs, recent history when empty; local !bangs; Noxium
 * pages; addresses; searches with the chosen engine and a ".com" guess; then matching tabs,
 * history and bookmarks. No network requests are made to build this list.
 */
object Suggestions {
    fun build(
        raw: String,
        engineId: String?,
        tabs: List<Tab>,
        activeTabId: String?,
        history: List<HistoryEntry>,
        bookmarks: List<Bookmark>,
        now: Long = System.currentTimeMillis(),
    ): List<Suggestion> {
        val q = raw.trim()
        val list = ArrayList<Suggestion>()
        val seen = HashSet<String>()

        fun add(s: Suggestion) {
            if (s.value.isEmpty() || list.size >= 10) return
            if (seen.add(s.action.name + "|" + s.value)) list.add(s)
        }

        val eng = SearchEngines.get(engineId)

        if (q.isEmpty()) {
            tabs.filter { it.id != activeTabId && it.url.isNotEmpty() }.take(4).forEach { t ->
                add(
                    Suggestion(
                        title = t.title.ifBlank { UrlResolver.prettyHost(t.url).ifBlank { "Tab" } },
                        subtitle = "Switch to tab",
                        badge = "TAB",
                        icon = SuggestionIcon.TAB,
                        action = SuggestionAction.SWITCH_TAB,
                        value = t.id,
                        tileSeed = UrlResolver.prettyHost(t.url),
                    )
                )
            }
            history.take(6).forEach { h ->
                val host = UrlResolver.prettyHost(h.url)
                add(
                    Suggestion(
                        title = h.title.ifBlank { host },
                        subtitle = h.url,
                        badge = Format.relativeBadge(h.visitedAt, now).uppercase(),
                        icon = SuggestionIcon.HISTORY,
                        action = SuggestionAction.NAVIGATE,
                        value = h.url,
                        tileSeed = host,
                    )
                )
            }
            return list
        }

        if (q[0] == '!') {
            // Local !bangs: offered straight from the built-in table, no remote lookup.
            val sp = q.indexOfFirst { it == ' ' || it == '\t' }
            val trigger = if (sp < 0) q.substring(1) else q.substring(1, sp)
            val rest = if (sp < 0) "" else q.substring(sp + 1).trim()
            val matches = Bangs.matching(trigger)
            val exact = matches.firstOrNull { it.trigger.equals(trigger, ignoreCase = true) }
            if (exact != null && rest.isNotEmpty()) {
                add(
                    Suggestion(
                        title = rest,
                        subtitle = "Search ${exact.name} with !${exact.trigger}",
                        badge = "BANG",
                        icon = SuggestionIcon.SEARCH,
                        action = SuggestionAction.NAVIGATE,
                        value = q,
                    )
                )
            }
            matches.forEach { b ->
                val isExact = b == exact
                add(
                    Suggestion(
                        title = if (isExact) (if (rest.isNotEmpty()) rest else b.name) else "!" + b.trigger,
                        subtitle = if (isExact) {
                            "!${b.trigger} — " + (if (rest.isNotEmpty()) "search ${b.name}" else "open ${b.name}")
                        } else {
                            "${b.name} — !${b.trigger}"
                        },
                        badge = "BANG",
                        icon = SuggestionIcon.BANG,
                        action = SuggestionAction.NAVIGATE,
                        value = if (rest.isNotEmpty() && isExact) q else "!" + b.trigger,
                    )
                )
            }
            if (list.isNotEmpty()) return list
        }

        if (q.startsWith("noxium://", ignoreCase = true)) {
            val resolved = UrlResolver.resolve(q, engineId)
            add(
                Suggestion(
                    title = if (resolved.isEmpty()) "New tab" else resolved,
                    subtitle = "Noxium page",
                    badge = "OPEN",
                    icon = SuggestionIcon.PAGE,
                    action = SuggestionAction.NAVIGATE,
                    value = q,
                )
            )
        } else {
            val direct = UrlResolver.looksLikeUrl(q)
            if (direct != null) {
                add(
                    Suggestion(
                        title = q,
                        subtitle = "Open address",
                        badge = "OPEN",
                        icon = SuggestionIcon.GLOBE,
                        action = SuggestionAction.NAVIGATE,
                        value = direct,
                        tileSeed = UrlResolver.prettyHost(direct),
                    )
                )
            } else {
                add(
                    Suggestion(
                        title = q,
                        subtitle = "Search with ${eng.name}",
                        badge = "SEARCH",
                        icon = SuggestionIcon.SEARCH,
                        action = SuggestionAction.NAVIGATE,
                        value = q,
                    )
                )
                if (q.none { it.isWhitespace() } && q.length >= 3 && q.all { it.isLetterOrDigit() || it == '-' }) {
                    val guessed = if (q.contains('.')) q else "$q.com"
                    add(
                        Suggestion(
                            title = guessed,
                            subtitle = "Go to site",
                            badge = "OPEN",
                            icon = SuggestionIcon.GLOBE,
                            action = SuggestionAction.NAVIGATE,
                            value = "https://$guessed",
                            tileSeed = guessed,
                        )
                    )
                }
            }
        }

        // Matching open tabs, history and bookmarks from this device.
        tabs.filter { it.id != activeTabId && it.url.isNotEmpty() }.forEach { t ->
            if (t.title.contains(q, ignoreCase = true) || t.url.contains(q, ignoreCase = true)) {
                add(
                    Suggestion(
                        title = t.title.ifBlank { UrlResolver.prettyHost(t.url) },
                        subtitle = t.url,
                        badge = "TAB",
                        icon = SuggestionIcon.TAB,
                        action = SuggestionAction.SWITCH_TAB,
                        value = t.id,
                        tileSeed = UrlResolver.prettyHost(t.url),
                    )
                )
            }
        }
        history.forEach { h ->
            if (h.title.contains(q, ignoreCase = true) || h.url.contains(q, ignoreCase = true)) {
                val host = UrlResolver.prettyHost(h.url)
                add(
                    Suggestion(
                        title = h.title.ifBlank { host },
                        subtitle = h.url,
                        badge = Format.relativeBadge(h.visitedAt, now).uppercase(),
                        icon = SuggestionIcon.HISTORY,
                        action = SuggestionAction.NAVIGATE,
                        value = h.url,
                        tileSeed = host,
                    )
                )
            }
        }
        bookmarks.forEach { b ->
            if (b.title.contains(q, ignoreCase = true) || b.url.contains(q, ignoreCase = true)) {
                val host = UrlResolver.prettyHost(b.url)
                add(
                    Suggestion(
                        title = b.title.ifBlank { host },
                        subtitle = b.url,
                        badge = "BOOKMARK",
                        icon = SuggestionIcon.BOOKMARK,
                        action = SuggestionAction.NAVIGATE,
                        value = b.url,
                        tileSeed = host,
                    )
                )
            }
        }
        return list
    }
}
