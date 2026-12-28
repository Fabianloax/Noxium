package com.noxium.browser.core

import com.noxium.browser.data.Bookmark
import com.noxium.browser.data.HistoryEntry
import com.noxium.browser.data.Tab
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class SuggestionsTest {
    private val now = 1_800_000_000_000L
    private val active = Tab(id = "a", url = "https://active.example", title = "Active tab")
    private val other = Tab(id = "b", url = "https://github.com", title = "GitHub")

    private fun build(
        raw: String,
        engine: String = "duckduckgo",
        tabs: List<Tab> = listOf(active, other),
        history: List<HistoryEntry> = emptyList(),
        bookmarks: List<Bookmark> = emptyList(),
    ) = Suggestions.build(raw, engine, tabs, "a", history, bookmarks, now)

    @Test
    fun emptyQueryListsOtherOpenTabsFirst() {
        val list = build("")
        assertEquals(1, list.size)
        val s = list[0]
        assertEquals(SuggestionAction.SWITCH_TAB, s.action)
        assertEquals("b", s.value)
        assertEquals("GitHub", s.title)
        assertEquals("Switch to tab", s.subtitle)
        assertEquals("TAB", s.badge)
        assertEquals("TAB", s.icon.name)
    }

    @Test
    fun emptyQueryFallsBackToRecentHistory() {
        val history = listOf(
            HistoryEntry(url = "https://example.com/a", title = "Example A", visitedAt = now - 5 * 60_000),
            HistoryEntry(url = "https://example.org/b", title = "", visitedAt = now - 3 * 3_600_000),
        )
        val list = build("", tabs = emptyList(), history = history)
        assertEquals(2, list.size)
        assertEquals("Example A", list[0].title)
        assertEquals("5M", list[0].badge)
        assertEquals("https://example.com/a", list[0].value)
        assertEquals("example.org", list[1].title)
        assertEquals("3H", list[1].badge)
    }

    @Test
    fun plainQueryOffersSearchAndComGuess() {
        val list = build("cats")
        assertEquals(2, list.size)
        assertEquals("cats", list[0].title)
        assertEquals("Search with DuckDuckGo", list[0].subtitle)
        assertEquals("SEARCH", list[0].badge)
        assertEquals("cats", list[0].value)
        assertEquals(SuggestionIcon.SEARCH, list[0].icon)

        assertEquals("cats.com", list[1].title)
        assertEquals("Go to site", list[1].subtitle)
        assertEquals("OPEN", list[1].badge)
        assertEquals("https://cats.com", list[1].value)
        assertEquals("cats.com", list[1].tileSeed)
    }

    @Test
    fun engineChoiceAppearsInTheSearchRow() {
        val list = build("quiet browser", engine = "google")
        assertEquals(1, list.size)
        assertEquals("Search with Google", list[0].subtitle)
    }

    @Test
    fun addressQueriesOpenDirectlyWithoutGuess() {
        val list = build("example.com")
        assertEquals(1, list.size)
        assertEquals("example.com", list[0].title)
        assertEquals("Open address", list[0].subtitle)
        assertEquals("https://example.com", list[0].value)
        assertEquals("example.com", list[0].tileSeed)
    }

    @Test
    fun bangsAreOfferedLocally() {
        val exact = build("!yt lofi")
        assertEquals(1, exact.size)
        assertEquals("lofi", exact[0].title)
        assertEquals("Search YouTube with !yt", exact[0].subtitle)
        assertEquals("!yt lofi", exact[0].value)

        val partial = build("!g")
        assertEquals(2, partial.size)
        assertEquals("Google", partial[0].title)
        assertEquals("!g", partial[0].value)
        assertEquals("!gh", partial[1].title)
        assertEquals("GitHub — !gh", partial[1].subtitle)
    }

    @Test
    fun noxiumPagesAreSuggested() {
        val list = build("noxium://settings")
        assertEquals(1, list.size)
        assertEquals("noxium://settings", list[0].title)
        assertEquals("Noxium page", list[0].subtitle)
        assertEquals("OPEN", list[0].badge)
        assertEquals(SuggestionIcon.PAGE, list[0].icon)
    }

    @Test
    fun matchesTabsHistoryAndBookmarksFromThisDevice() {
        val history = listOf(HistoryEntry(url = "https://docs.github.com", title = "GitHub Docs", visitedAt = now - 30_000))
        val bookmarks = listOf(Bookmark(url = "https://github.com/explore", title = "GitHub Explore"))
        val list = build("git", history = history, bookmarks = bookmarks)
        assertTrue(list.any { it.action == SuggestionAction.SWITCH_TAB && it.value == "b" })
        assertTrue(list.any { it.action == SuggestionAction.NAVIGATE && it.value == "https://docs.github.com" && it.badge == "NOW" })
        assertTrue(list.any { it.action == SuggestionAction.NAVIGATE && it.value == "https://github.com/explore" && it.badge == "BOOKMARK" })
        // Search and .com guess still lead.
        assertEquals("SEARCH", list[0].badge)
        assertEquals("https://git.com", list[1].value)
    }

    @Test
    fun listIsCappedAtTenAndDeduplicated() {
        val history = (0 until 20).map {
            HistoryEntry(url = "https://site$it.example/zzz", title = "zzz page $it", visitedAt = now - it * 60_000L)
        }
        val list = build("zzz", tabs = emptyList(), history = history)
        assertEquals(10, list.size)
        assertEquals(10, list.map { it.action.name + it.value }.toSet().size)
    }

    @Test
    fun tablessQueryHasNoTabsButStillSearches() {
        val list = build("hello world", tabs = emptyList(), history = emptyList(), bookmarks = emptyList())
        assertEquals(1, list.size)
        assertEquals("SEARCH", list[0].badge)
    }
}
