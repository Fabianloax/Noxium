package com.noxium.browser.data

import java.util.UUID

internal fun newId(): String = UUID.randomUUID().toString().replace("-", "")

/** Persisted settings. Mirrors the useful subset of Noxium's Windows `Settings`. */
data class Settings(
    var theme: String = "light",          // light | dark | system
    var accent: String = "cobalt",
    var searchEngine: String = "duckduckgo",
    var restoreSession: Boolean = true,   // reopen tabs on launch
)

data class Tab(
    var id: String = newId(),
    var url: String = "",                 // "" = clock New Tab, http(s):// = web page, noxium://… = local page
    var title: String = "New Tab",
    var desktopSite: Boolean = false,
)

data class Pin(
    var id: String = newId(),
    var title: String = "",
    var url: String = "",
)

data class Space(
    var id: String = newId(),
    var name: String = "Space",
    var color: String = "#3551D2",
    var tabs: MutableList<Tab> = mutableListOf(),
    var pins: MutableList<Pin> = mutableListOf(),
    var activeTabId: String? = null,
) {
    val letter: String get() = name.trim().take(1).uppercase().ifEmpty { "?" }
}

data class HistoryEntry(
    var id: String = newId(),
    var url: String = "",
    var title: String = "",
    var visitedAt: Long = System.currentTimeMillis(),
    var spaceId: String = "",
)

data class Bookmark(
    var id: String = newId(),
    var url: String = "",
    var title: String = "",
    var addedAt: Long = System.currentTimeMillis(),
)

data class DownloadRecord(
    var id: String = newId(),
    var fileName: String = "",
    var url: String = "",
    var mime: String = "",
    var localPath: String = "",
    var sizeBytes: Long = 0,
    var receivedBytes: Long = 0,
    var state: String = "inprogress",     // inprogress | interrupted | completed | paused | failed | cancelled
    var downloadId: Long = -1,
    var startedAt: Long = System.currentTimeMillis(),
)

data class AppState(
    var settings: Settings = Settings(),
    var spaces: MutableList<Space> = mutableListOf(),
    var activeSpaceId: String = "",
    var setupComplete: Boolean = false,
)
