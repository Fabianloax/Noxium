package com.noxium.browser.data

import android.content.Context
import com.google.gson.Gson
import com.google.gson.GsonBuilder
import com.google.gson.reflect.TypeToken
import java.io.File

/**
 * On-device JSON persistence, ported from Noxium's Windows `src\\Store.cs`.
 *
 * Everything lives in the app's private files directory (`state.json`, `history.json`,
 * `bookmarks.json`, `downloads.json`). Nothing is uploaded or synced anywhere. Writes go to a
 * temp file and are then renamed over the real one, so a crash mid-write never leaves a
 * half-written file. A corrupt file is kept as `*.corrupt-<time>` and replaced with a clean one.
 */
class Store(context: Context) {
    private val dir: File = context.filesDir
    private val gson: Gson = GsonBuilder().serializeNulls().create()
    private val gate = Any()

    private val stateFile = File(dir, "state.json")
    private val historyFile = File(dir, "history.json")
    private val bookmarksFile = File(dir, "bookmarks.json")
    private val downloadsFile = File(dir, "downloads.json")

    /** True when this data folder had no state.json before this launch (a brand-new install). */
    val isFreshProfile: Boolean = !stateFile.exists()

    val state: AppState = loadState()
    val history: MutableList<HistoryEntry> = sanitizeHistory(loadList(historyFile))
    val bookmarks: MutableList<Bookmark> = sanitizeBookmarks(loadList(bookmarksFile))
    val downloads: MutableList<DownloadRecord> = sanitizeDownloads(loadList(downloadsFile))

    /** First-run welcome appears until the person taps "Start browsing". */
    val shouldShowWelcome: Boolean get() = !state.setupComplete

    val settings: Settings get() = state.settings

    // ───────────────────────────── loading ─────────────────────────────

    private fun keepCorrupt(file: File) {
        try {
            file.copyTo(File(dir, file.name + ".corrupt-" + System.currentTimeMillis()), overwrite = true)
        } catch (_: Exception) {
        }
    }

    private fun loadState(): AppState {
        val raw: AppState? = try {
            if (!stateFile.exists()) null else {
                val json = stateFile.readText(Charsets.UTF_8)
                if (json.isBlank()) null else gson.fromJson(json, AppState::class.java)
            }
        } catch (_: Exception) {
            keepCorrupt(stateFile)
            null
        }
        val s = raw ?: AppState()
        sanitize(s)
        return s
    }

    private inline fun <reified T> loadList(file: File): MutableList<T> {
        try {
            if (!file.exists()) return mutableListOf()
            val json = file.readText(Charsets.UTF_8)
            if (json.isBlank()) return mutableListOf()
            val type = object : TypeToken<MutableList<T>>() {}.type
            val list: MutableList<T>? = gson.fromJson(json, type)
            return list ?: mutableListOf()
        } catch (_: Exception) {
            keepCorrupt(file)
            return mutableListOf()
        }
    }

    private fun str(v: Any?): String = v as? String ?: ""

    @Suppress("SENSELESS_COMPARISON")
    private fun sanitizeHistory(list: MutableList<HistoryEntry>): MutableList<HistoryEntry> {
        list.removeAll { it == null }
        for (h in list) {
            h.id = str(h.id).ifEmpty { newId() }
            h.url = str(h.url)
            h.title = str(h.title)
            h.spaceId = str(h.spaceId)
        }
        list.removeAll { it.url.isBlank() }
        return list
    }

    @Suppress("SENSELESS_COMPARISON")
    private fun sanitizeBookmarks(list: MutableList<Bookmark>): MutableList<Bookmark> {
        list.removeAll { it == null }
        for (b in list) {
            b.id = str(b.id).ifEmpty { newId() }
            b.url = str(b.url)
            b.title = str(b.title)
        }
        list.removeAll { it.url.isBlank() }
        return list
    }

    @Suppress("SENSELESS_COMPARISON")
    private fun sanitizeDownloads(list: MutableList<DownloadRecord>): MutableList<DownloadRecord> {
        list.removeAll { it == null }
        for (d in list) {
            d.id = str(d.id).ifEmpty { newId() }
            d.fileName = str(d.fileName).ifEmpty { "download" }
            d.url = str(d.url)
            d.mime = str(d.mime)
            d.localPath = str(d.localPath)
            d.state = str(d.state).ifEmpty { "interrupted" }
            // Any download that was still running when the app last stopped can't be tracked
            // across process death; mark it interrupted instead of pretending it's live.
            if (d.state == "inprogress") d.state = "interrupted"
        }
        return list
    }

    @Suppress("SENSELESS_COMPARISON")
    private fun sanitize(s: AppState) {
        if (s.settings == null) s.settings = Settings()
        val st = s.settings
        st.theme = str(st.theme).ifEmpty { "light" }
        st.accent = str(st.accent).ifEmpty { "cobalt" }
        st.searchEngine = str(st.searchEngine).ifEmpty { "duckduckgo" }
        if (s.spaces == null) s.spaces = mutableListOf()
        s.activeSpaceId = str(s.activeSpaceId)
        s.spaces.removeAll { it == null }
        for (sp in s.spaces) {
            sp.name = str(sp.name).ifEmpty { "Space" }
            sp.color = str(sp.color).ifEmpty { "#3551D2" }
            sp.id = str(sp.id).ifEmpty { newId() }
            if (sp.tabs == null) sp.tabs = mutableListOf()
            if (sp.pins == null) sp.pins = mutableListOf()
            sp.tabs.removeAll { it == null }
            sp.pins.removeAll { it == null }
            for (t in sp.tabs) {
                t.url = str(t.url)
                t.title = str(t.title).ifBlank { "New Tab" }
            }
            for (p in sp.pins) {
                p.title = str(p.title)
                p.url = str(p.url)
            }
            if (sp.tabs.isEmpty()) {
                val tab = Tab()
                sp.tabs.add(tab)
            }
            if (sp.activeTabId == null || sp.tabs.none { it.id == sp.activeTabId }) {
                sp.activeTabId = sp.tabs.first().id
            }
        }
        if (s.spaces.isEmpty()) ensureDefaultSpace(s)
        if (s.spaces.none { it.id == s.activeSpaceId }) s.activeSpaceId = s.spaces.first().id
    }

    /** Never let a failed save crash the browser. Mirrors the desktop Store's quiet catch. */
    private fun save(file: File, text: String) {
        synchronized(gate) {
            try {
                dir.mkdirs()
                val tmp = File(dir, file.name + ".tmp")
                tmp.writeText(text, Charsets.UTF_8)
                if (!tmp.renameTo(file)) {
                    file.delete()
                    if (!tmp.renameTo(file)) {
                        file.writeText(text, Charsets.UTF_8)
                        tmp.delete()
                    }
                }
            } catch (_: Exception) {
                // A failed save must never take the browser down.
            }
        }
    }

    // ───────────────────────────── spaces ─────────────────────────────

    private fun ensureDefaultSpace(s: AppState) {
        val sp = Space(name = "Personal", color = "#3551D2")
        val tab = Tab()
        sp.tabs.add(tab)
        sp.activeTabId = tab.id
        s.spaces.add(sp)
        s.activeSpaceId = sp.id
    }

    fun activeSpace(): Space {
        val id = state.activeSpaceId
        return state.spaces.firstOrNull { it.id == id } ?: state.spaces.first().also { state.activeSpaceId = it.id }
    }

    fun space(id: String): Space? = state.spaces.firstOrNull { it.id == id }

    fun addSpace(sp: Space) {
        state.spaces.add(sp)
    }

    fun removeSpace(id: String) {
        if (state.spaces.size <= 1) return
        state.spaces.removeAll { it.id == id }
        if (state.activeSpaceId == id) state.activeSpaceId = state.spaces.first().id
    }

    // ───────────────────────────── saving ─────────────────────────────

    fun saveState() {
        for (sp in state.spaces) {
            if (sp.tabs.none { it.id == sp.activeTabId }) sp.activeTabId = sp.tabs.firstOrNull()?.id
        }
        save(stateFile, gson.toJson(state))
    }

    fun saveHistory() {
        if (history.size > 4000) history.subList(0, history.size - 4000).clear()
        save(historyFile, gson.toJson(history))
    }

    fun saveBookmarks() = save(bookmarksFile, gson.toJson(bookmarks))
    fun saveDownloads() = save(downloadsFile, gson.toJson(downloads))

    // ───────────────────────────── history ─────────────────────────────

    /**
     * Adds a visited page. Mirrors desktop `Store.AddHistory`: only http(s) pages, and a repeat
     * of the same URL inside 45 s updates the existing row instead of making a duplicate.
     */
    fun addHistory(url: String, title: String, spaceId: String) {
        if (url.isBlank() || !url.startsWith("http", ignoreCase = true)) return
        val now = System.currentTimeMillis()
        val last = history.firstOrNull { it.url == url }
        if (last != null && kotlin.math.abs(now - last.visitedAt) < 45_000) {
            last.visitedAt = now
            if (title.isNotBlank()) last.title = title
            return
        }
        history.add(0, HistoryEntry(url = url, title = title, visitedAt = now, spaceId = spaceId))
    }

    fun updateLatestTitle(url: String, title: String) {
        if (url.isBlank() || title.isBlank()) return
        val last = history.firstOrNull { it.url == url } ?: return
        if (last.title != title) last.title = title
    }

    fun removeHistory(id: String) {
        history.removeAll { it.id == id }
    }

    fun clearHistory() {
        history.clear()
    }

    // ───────────────────────────── bookmarks ─────────────────────────────

    fun isBookmarked(url: String): Boolean = bookmarks.any { it.url == url }

    /** Returns true if the URL is bookmarked after the toggle. New bookmarks go to the top. */
    fun toggleBookmark(url: String, title: String): Boolean {
        if (url.isBlank() || !url.startsWith("http", ignoreCase = true)) return false
        val existing = bookmarks.firstOrNull { it.url == url }
        if (existing != null) {
            bookmarks.remove(existing)
            return false
        }
        bookmarks.add(0, Bookmark(url = url, title = title.ifBlank { url }))
        return true
    }

    fun removeBookmark(id: String) {
        bookmarks.removeAll { it.id == id }
    }

    // ───────────────────────────── downloads ─────────────────────────────

    fun addDownload(rec: DownloadRecord) {
        downloads.add(0, rec)
    }

    fun removeDownload(id: String) {
        downloads.removeAll { it.id == id }
    }

    fun clearFinishedDownloads() {
        downloads.removeAll { it.state != "inprogress" }
    }
}
