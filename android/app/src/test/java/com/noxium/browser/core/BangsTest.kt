package com.noxium.browser.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class BangsTest {
    @Test
    fun findsTriggersCaseInsensitively() {
        assertEquals("Google", Bangs.find("g")?.name)
        assertEquals("YouTube", Bangs.find("YT")?.name)
        assertNull(Bangs.find("nope"))
        assertTrue(Bangs.all.size >= 20)
    }

    @Test
    fun parsesTriggerAndQuery() {
        val parsed = Bangs.parse("  !W lofi beats  ")
        assertNotNull(parsed)
        assertEquals("w", parsed!!.bang.trigger)
        assertEquals("lofi beats", parsed.query)
    }

    @Test
    fun rejectsNonBangsAndUnknownTriggers() {
        assertNull(Bangs.parse("cats"))
        assertNull(Bangs.parse("!"))
        assertNull(Bangs.parse("!unknowntrigger cats"))
        assertNull(Bangs.resolve("hello world"))
    }

    @Test
    fun resolvesSearchWithEscapedQuery() {
        assertEquals(
            "https://en.wikipedia.org/w/index.php?search=lofi%20beats",
            Bangs.resolve("!w lofi beats"),
        )
        assertEquals(
            "https://www.youtube.com/results?search_query=a%20%26%20b",
            Bangs.resolve("!yt a & b"),
        )
    }

    @Test
    fun bareTriggerOpensSiteHome() {
        assertEquals("https://github.com", Bangs.resolve("!gh"))
        assertEquals("https://www.google.com", Bangs.resolve("!g"))
    }

    @Test
    fun matchingUsesPrefixAndLimit() {
        val g = Bangs.matching("g").map { it.trigger }
        assertEquals(listOf("g", "gh"), g)
        assertEquals(listOf("yt"), Bangs.matching("!y").map { it.trigger })
        assertEquals(6, Bangs.matching("").size)
        assertEquals(2, Bangs.matching("", limit = 2).size)
    }
}
