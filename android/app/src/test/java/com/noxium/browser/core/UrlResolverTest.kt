package com.noxium.browser.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class UrlResolverTest {
    @Test
    fun emptyInputIsANewTab() {
        assertEquals("", UrlResolver.resolve("", "duckduckgo"))
        assertEquals("", UrlResolver.resolve("   ", "duckduckgo"))
        assertEquals("", UrlResolver.resolve(null, "duckduckgo"))
        assertEquals("", UrlResolver.internalUrl("newtab"))
    }

    @Test
    fun internalPagesResolveAndNormalise() {
        assertEquals("noxium://history", UrlResolver.resolve("noxium://History", "duckduckgo"))
        assertEquals("noxium://settings", UrlResolver.resolve("NOXIUM://settings/", "duckduckgo"))
        assertEquals("noxium://welcome", UrlResolver.resolve("noxium://setup", "duckduckgo"))
        assertTrue(UrlResolver.isInternal("noxium://bookmarks"))
        assertEquals("bookmarks", UrlResolver.internalSection("noxium://bookmarks"))
        assertNull(UrlResolver.internalSection("https://example.com"))
        assertFalse(UrlResolver.isHttp("noxium://history"))
    }

    @Test
    fun webSchemesPassThrough() {
        assertEquals("HTTP://Example.com", UrlResolver.resolve("HTTP://Example.com", "duckduckgo"))
        assertEquals("https://example.com/a", UrlResolver.resolve("https://example.com/a", "duckduckgo"))
        assertTrue(UrlResolver.hasWebScheme("about:blank"))
        assertFalse(UrlResolver.hasWebScheme("example.com"))
        assertTrue(UrlResolver.isHttp("https://example.com"))
        assertFalse(UrlResolver.isHttp("ftp://example.com"))
    }

    @Test
    fun looksLikeUrlHandlesHostsPortsAndPaths() {
        assertEquals("https://example.com", UrlResolver.looksLikeUrl("example.com"))
        assertEquals("https://example.com/path?x=1", UrlResolver.looksLikeUrl("example.com/path?x=1"))
        assertEquals("https://sub-domain.example.co.uk", UrlResolver.looksLikeUrl("sub-domain.example.co.uk"))
        assertEquals("http://192.168.1.20", UrlResolver.looksLikeUrl("192.168.1.20"))
        assertEquals("http://localhost:3000", UrlResolver.looksLikeUrl("localhost:3000"))
        assertEquals("http://127.0.0.1:8080/x", UrlResolver.looksLikeUrl("127.0.0.1:8080/x"))
    }

    @Test
    fun looksLikeUrlRejectsSearchPhrasesAndBadHosts() {
        assertNull(UrlResolver.looksLikeUrl("hello world"))
        assertNull(UrlResolver.looksLikeUrl("cats"))
        assertNull(UrlResolver.looksLikeUrl(""))
        assertNull(UrlResolver.looksLikeUrl("-bad.com"))
        assertNull(UrlResolver.looksLikeUrl("example.123"))
        assertNull(UrlResolver.looksLikeUrl("what?.com"))
    }

    @Test
    fun plainWordsBecomeSearchesWithTheChosenEngine() {
        val ddg = UrlResolver.resolve("lofi beats", "duckduckgo")
        assertTrue(ddg.startsWith("https://duckduckgo.com/?q="))
        assertTrue(ddg.endsWith("lofi%20beats"))

        val google = UrlResolver.resolve("cats", "google")
        assertEquals("https://www.google.com/search?q=cats", google)

        val unknownEngine = UrlResolver.resolve("cats", "not-an-engine")
        assertEquals("https://duckduckgo.com/?q=cats", unknownEngine)
    }

    @Test
    fun bangsWinOverSearchAndUrls() {
        assertEquals("https://github.com/search?q=noxium", UrlResolver.resolve("!gh noxium", "duckduckgo"))
        assertEquals("https://www.google.com", UrlResolver.resolve("!g", "duckduckgo"))
        assertEquals("https://example.com", UrlResolver.resolve("example.com", "duckduckgo"))
    }

    @Test
    fun escapeQueryUsesPercentEncoding() {
        assertEquals("a%20b%26c%3Dd", UrlResolver.escapeQuery("a b&c=d"))
        assertEquals("caf%C3%A9", UrlResolver.escapeQuery("café"))
    }

    @Test
    fun prettyHostStripsWwwAndHidesLocalPages() {
        assertEquals("example.com", UrlResolver.prettyHost("https://www.example.com/some/path"))
        assertEquals("docs.github.com", UrlResolver.prettyHost("https://docs.github.com/en"))
        assertEquals("", UrlResolver.prettyHost("noxium://history"))
        assertEquals("", UrlResolver.prettyHost(""))
        assertEquals("", UrlResolver.prettyHost(null))
    }
}
