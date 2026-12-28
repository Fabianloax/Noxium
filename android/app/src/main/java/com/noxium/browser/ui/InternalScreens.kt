package com.noxium.browser.ui

import android.graphics.Bitmap
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Bookmark
import androidx.compose.material.icons.filled.BookmarkBorder
import androidx.compose.material.icons.filled.Block
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Extension
import androidx.compose.material.icons.filled.FileDownload
import androidx.compose.material.icons.filled.History
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.RadioButton
import androidx.compose.material3.RadioButtonDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.noxium.browser.BuildConfig
import com.noxium.browser.browser.BrowserState
import com.noxium.browser.core.Format
import com.noxium.browser.core.SearchEngines
import com.noxium.browser.core.UrlResolver
import com.noxium.browser.data.DownloadRecord
import kotlinx.coroutines.delay

/** Routes a noxium:// page to its native Compose screen. */
@Composable
fun InternalScreen(section: String, state: BrowserState) {
    when (section) {
        "history" -> HistoryScreen(state)
        "bookmarks" -> BookmarksScreen(state)
        "downloads" -> DownloadsScreen(state)
        "extensions" -> ExtensionsScreen(state)
        "settings" -> SettingsScreen(state)
        "welcome" -> WelcomeScreen(state)
        else -> HistoryScreen(state)
    }
}

@Composable
private fun InternalHeader(
    title: String,
    state: BrowserState,
    subtitle: String? = null,
    actions: @Composable RowScope.() -> Unit = {},
) {
    val c = LocalNox.current
    Column(Modifier.fillMaxWidth().background(c.bg)) {
        Row(
            Modifier.fillMaxWidth().height(54.dp).padding(start = 6.dp, end = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            NoxIconBtn(Icons.AutoMirrored.Filled.ArrowBack, "Back", onClick = { state.handleBack() }, tint = c.text)
            Spacer(Modifier.width(2.dp))
            Column(Modifier.weight(1f)) {
                Text(title, style = MaterialTheme.typography.titleLarge.copy(fontSize = 19.sp), color = c.text, maxLines = 1, overflow = TextOverflow.Ellipsis)
                if (subtitle != null) {
                    Text(subtitle, style = MaterialTheme.typography.bodySmall.copy(fontSize = 11.5.sp), color = c.muted, maxLines = 1)
                }
            }
            actions()
        }
        Hairline()
    }
}

/** Shared row for history, bookmarks and downloads. */
@Composable
private fun LibraryRow(
    seed: String?,
    label: String,
    title: String,
    subtitle: String,
    icon: Bitmap? = null,
    progress: Float? = null,
    onClick: (() -> Unit)? = null,
    onRemove: (() -> Unit)? = null,
    removeLabel: String = "Remove",
) {
    val c = LocalNox.current
    Row(
        Modifier
            .fillMaxWidth()
            .then(if (onClick != null) Modifier.clickable(onClick = onClick) else Modifier)
            .padding(start = 16.dp, end = 6.dp, top = 9.dp, bottom = 9.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        FavTile(seed, label, size = 34.dp, icon = icon)
        Spacer(Modifier.width(12.dp))
        Column(Modifier.weight(1f)) {
            Text(
                title,
                style = MaterialTheme.typography.bodyLarge.copy(fontWeight = FontWeight.W600, fontSize = 14.sp),
                color = c.text,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
            Spacer(Modifier.height(1.dp))
            Text(
                subtitle,
                style = MaterialTheme.typography.bodySmall.copy(fontSize = 12.sp),
                color = c.muted,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
            if (progress != null) {
                Spacer(Modifier.height(7.dp))
                if (progress < 0f) {
                    LinearProgressIndicator(
                        modifier = Modifier.fillMaxWidth().height(3.dp).clip(CircleShape),
                        color = c.accent,
                        trackColor = c.fill,
                    )
                } else {
                    LinearProgressIndicator(
                        progress = { progress.coerceIn(0f, 1f) },
                        modifier = Modifier.fillMaxWidth().height(3.dp).clip(CircleShape),
                        color = c.accent,
                        trackColor = c.fill,
                    )
                }
            }
        }
        if (onRemove != null) {
            NoxIconBtn(Icons.Filled.Close, removeLabel, onClick = onRemove, tint = c.faint, size = 36.dp, iconSize = 17.dp)
        }
    }
}

// ---------------------------------------------------------------- History

@Composable
private fun HistoryScreen(state: BrowserState) {
    val c = LocalNox.current
    state.revision
    val history = state.store.history
    var confirmClear by remember { mutableStateOf(false) }
    Column(Modifier.fillMaxSize().background(c.bg)) {
        InternalHeader(
            title = "History",
            state = state,
            subtitle = when {
                history.isEmpty() -> null
                history.size == 1 -> "1 page"
                else -> "${history.size} pages"
            },
        ) {
            if (history.isNotEmpty()) {
                NoxTextButton("Clear all", onClick = { confirmClear = true })
            }
        }
        if (history.isEmpty()) {
            EmptyState(
                icon = Icons.Filled.History,
                title = "No history yet",
                body = "Pages you visit will show up here, grouped by day. Nothing leaves this device.",
            )
        } else {
            // Group once per composition (not inside the lazy item builder) so scrolling back
            // never mixes up day headers.
            val groups = history.groupBy { Format.dayLabel(it.visitedAt) }
            LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = 28.dp)) {
                groups.forEach { (day, entries) ->
                    item(key = "day-$day") {
                        Eyebrow(day, modifier = Modifier.padding(start = 18.dp, end = 18.dp, top = 18.dp, bottom = 4.dp))
                    }
                    items(entries, key = { it.id }) { h ->
                        val host = UrlResolver.prettyHost(h.url)
                        LibraryRow(
                            seed = host,
                            label = firstLetter(host.ifBlank { h.title }),
                            title = h.title.ifBlank { host.ifBlank { h.url } },
                            subtitle = listOf(host, Format.relativeBadge(h.visitedAt)).filter { it.isNotBlank() }.joinToString("  ·  "),
                            onClick = { state.navigateUrl(h.url) },
                            onRemove = { state.removeHistory(h.id) },
                            removeLabel = "Remove from history",
                        )
                    }
                }
            }
        }
    }
    if (confirmClear) {
        ConfirmDialog(
            title = "Clear history?",
            body = "This removes all ${history.size} visited pages from this device. Bookmarks and downloads stay.",
            confirmLabel = "Clear history",
            onConfirm = {
                state.clearHistory()
                confirmClear = false
            },
            onDismiss = { confirmClear = false },
        )
    }
}

// ---------------------------------------------------------------- Bookmarks

@Composable
private fun BookmarksScreen(state: BrowserState) {
    val c = LocalNox.current
    state.revision
    val bookmarks = state.store.bookmarks
    Column(Modifier.fillMaxSize().background(c.bg)) {
        InternalHeader(
            title = "Bookmarks",
            state = state,
            subtitle = when {
                bookmarks.isEmpty() -> null
                bookmarks.size == 1 -> "1 page"
                else -> "${bookmarks.size} pages"
            },
        )
        if (bookmarks.isEmpty()) {
            EmptyState(
                icon = Icons.Filled.BookmarkBorder,
                title = "No bookmarks yet",
                body = "Star a page from the menu while you're on it, and it will be waiting here.",
            )
        } else {
            LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(top = 6.dp, bottom = 28.dp)) {
                items(bookmarks, key = { it.id }) { b ->
                    val host = UrlResolver.prettyHost(b.url)
                    LibraryRow(
                        seed = host,
                        label = firstLetter(host.ifBlank { b.title }),
                        title = b.title.ifBlank { host.ifBlank { b.url } },
                        subtitle = host.ifBlank { b.url },
                        onClick = { state.navigateUrl(b.url) },
                        onRemove = { state.removeBookmark(b.id) },
                        removeLabel = "Remove bookmark",
                    )
                }
            }
        }
    }
}

// ---------------------------------------------------------------- Downloads

@Composable
private fun DownloadsScreen(state: BrowserState) {
    val c = LocalNox.current
    state.revision
    val downloads = state.store.downloads
    var confirmClear by remember { mutableStateOf(false) }

    // Pull DownloadManager progress while this page is open.
    LaunchedEffect(Unit) {
        while (true) {
            state.refreshDownloads()
            delay(900)
        }
    }

    val finished = downloads.count { it.state != "inprogress" && it.state != "paused" }
    Column(Modifier.fillMaxSize().background(c.bg)) {
        InternalHeader(
            title = "Downloads",
            state = state,
            subtitle = when {
                downloads.isEmpty() -> null
                downloads.size == 1 -> "1 file"
                else -> "${downloads.size} files"
            },
        ) {
            if (finished > 0) {
                NoxTextButton("Clear finished", onClick = { confirmClear = true }, color = c.muted)
            }
        }
        if (downloads.isEmpty()) {
            EmptyState(
                icon = Icons.Filled.FileDownload,
                title = "No downloads yet",
                body = "When you download a file, its progress and location will appear here.",
            )
        } else {
            LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(top = 6.dp, bottom = 28.dp)) {
                items(downloads, key = { it.id }) { d ->
                    DownloadRow(state, d)
                }
            }
        }
    }
    if (confirmClear) {
        ConfirmDialog(
            title = "Clear finished downloads?",
            body = "This removes $finished finished ${if (finished == 1) "entry" else "entries"} from the list. Files already saved on the device are not deleted by Android.",
            confirmLabel = "Clear list",
            danger = false,
            onConfirm = {
                state.clearFinishedDownloads()
                confirmClear = false
            },
            onDismiss = { confirmClear = false },
        )
    }
}

@Composable
private fun DownloadRow(state: BrowserState, d: DownloadRecord) {
    val c = LocalNox.current
    val subtitle: String
    var progress: Float? = null
    when (d.state) {
        "completed" -> subtitle = Format.formatBytes(if (d.receivedBytes > 0) d.receivedBytes else d.sizeBytes)
        "inprogress" -> {
            subtitle = if (d.sizeBytes > 0) "${Format.formatBytes(d.receivedBytes)} of ${Format.formatBytes(d.sizeBytes)}" else "Downloading…"
            progress = if (d.sizeBytes > 0) d.receivedBytes.toFloat() / d.sizeBytes.toFloat() else -1f
        }
        "paused" -> {
            subtitle = "Paused"
            progress = if (d.sizeBytes > 0) d.receivedBytes.toFloat() / d.sizeBytes.toFloat() else -1f
        }
        "failed" -> {
            subtitle = "Download failed"
            progress = null
        }
        "interrupted" -> subtitle = "Interrupted — the app stopped before it finished"
        "cancelled" -> subtitle = "Cancelled"
        else -> subtitle = Format.downloadStatus(d.state, d.receivedBytes, d.sizeBytes)
    }
    LibraryRow(
        seed = d.fileName,
        label = firstLetter(d.fileName),
        title = d.fileName,
        subtitle = subtitle,
        progress = progress,
        onClick = if (d.state == "completed") ({ state.openDownload(d) }) else null,
        onRemove = { state.removeDownload(d) },
        removeLabel = "Remove download",
    )
}

// ---------------------------------------------------------------- Extensions

@Composable
private fun ExtensionsScreen(state: BrowserState) {
    val c = LocalNox.current
    val shape = RoundedCornerShape(20.dp)
    Column(Modifier.fillMaxSize().background(c.bg)) {
        InternalHeader(title = "Extensions", state = state)
        Column(
            Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 18.dp, vertical = 18.dp),
        ) {
            Column(
                Modifier.fillMaxWidth().clip(shape).background(c.sidebar).border(1.dp, c.border, shape).padding(18.dp),
            ) {
                Box(Modifier.size(48.dp).clip(RoundedCornerShape(15.dp)).background(c.accentSoft), contentAlignment = Alignment.Center) {
                    Icon(Icons.Filled.Extension, contentDescription = null, tint = c.accent, modifier = Modifier.size(23.dp))
                }
                Spacer(Modifier.height(16.dp))
                Text("Extensions live on the desktop", style = MaterialTheme.typography.headlineSmall, color = c.text)
                Spacer(Modifier.height(8.dp))
                Text(
                    "Noxium for Android renders pages with Android System WebView — the same engine as Chrome on Android — and that engine has no browser-extension API. So this app can't install or run Chrome extensions, and it won't pretend to.",
                    style = MaterialTheme.typography.bodyMedium.copy(lineHeight = 20.sp),
                    color = c.muted,
                )
                Spacer(Modifier.height(16.dp))
                HorizontalDivider(color = c.border)
                Spacer(Modifier.height(16.dp))
                FactRow("On Windows", "Noxium loads real Chrome extensions per space, from the Chrome Web Store or an unpacked folder.")
                Spacer(Modifier.height(12.dp))
                FactRow("On Android", "Everything else carries over: spaces, tabs, pins, local history, bookmarks, downloads and the same quiet design.")
                Spacer(Modifier.height(12.dp))
                FactRow("Always local", "No account, no sync, no telemetry. Your data stays in this app's private storage.")
            }
            Spacer(Modifier.height(26.dp))
            Eyebrow("Installed on this device")
            Spacer(Modifier.height(10.dp))
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Filled.Block, contentDescription = null, tint = c.faint, modifier = Modifier.size(17.dp))
                Spacer(Modifier.width(8.dp))
                Text("No extensions yet — and none can be added on Android.", style = MaterialTheme.typography.bodyMedium.copy(fontSize = 13.sp), color = c.muted)
            }
        }
    }
}

@Composable
private fun FactRow(label: String, body: String) {
    val c = LocalNox.current
    Column {
        Text(label, style = MaterialTheme.typography.labelLarge.copy(fontSize = 12.5.sp), color = c.text)
        Spacer(Modifier.height(2.dp))
        Text(body, style = MaterialTheme.typography.bodyMedium.copy(fontSize = 13.sp, lineHeight = 19.sp), color = c.muted)
    }
}

// ---------------------------------------------------------------- Settings

@Composable
private fun SettingsScreen(state: BrowserState) {
    val c = LocalNox.current
    state.revision
    val settings = state.settings
    val cardShape = RoundedCornerShape(20.dp)

    Column(Modifier.fillMaxSize().background(c.bg)) {
        InternalHeader(title = "Settings", state = state)
        Column(
            Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 18.dp).padding(bottom = 34.dp),
        ) {
            Spacer(Modifier.height(18.dp))
            Eyebrow("Appearance")
            Spacer(Modifier.height(8.dp))
            Column(Modifier.fillMaxWidth().clip(cardShape).background(c.panel).border(1.dp, c.border, cardShape).padding(16.dp)) {
                Text("Theme", style = MaterialTheme.typography.titleMedium, color = c.text)
                Spacer(Modifier.height(2.dp))
                Text("System follows your device's light or dark setting.", style = MaterialTheme.typography.bodySmall.copy(fontSize = 12.sp), color = c.muted)
                Spacer(Modifier.height(12.dp))
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    listOf("system" to "System", "light" to "Light", "dark" to "Dark").forEach { (value, label) ->
                        val selected = settings.theme == value
                        Box(
                            Modifier
                                .weight(1f)
                                .height(38.dp)
                                .clip(RoundedCornerShape(11.dp))
                                .background(if (selected) c.accent else c.fill)
                                .clickable { state.setTheme(value) },
                            contentAlignment = Alignment.Center,
                        ) {
                            Text(
                                label,
                                color = if (selected) c.accentText else c.text,
                                style = MaterialTheme.typography.labelLarge.copy(fontSize = 13.sp),
                            )
                        }
                    }
                }
                Spacer(Modifier.height(16.dp))
                HorizontalDivider(color = c.border)
                Spacer(Modifier.height(14.dp))
                Text("Accent", style = MaterialTheme.typography.titleMedium, color = c.text)
                Spacer(Modifier.height(10.dp))
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(9.dp)) {
                    NoxPalette.accents.forEach { a ->
                        val selected = settings.accent == a.id
                        val fill = NoxPalette.parseHex(if (c.dark) a.darkHex else a.lightHex)
                        Box(
                            Modifier
                                .size(31.dp)
                                .clip(CircleShape)
                                .background(fill)
                                .clickable { state.setAccent(a.id) },
                            contentAlignment = Alignment.Center,
                        ) {
                            if (selected) {
                                Icon(
                                    Icons.Filled.Check,
                                    contentDescription = "${a.label} accent selected",
                                    tint = if (c.dark) Color(0xFF0B1020) else Color.White,
                                    modifier = Modifier.size(16.dp),
                                )
                            }
                        }
                    }
                }
            }

            Spacer(Modifier.height(22.dp))
            Eyebrow("Search")
            Spacer(Modifier.height(8.dp))
            Column(Modifier.fillMaxWidth().clip(cardShape).background(c.panel).border(1.dp, c.border, cardShape)) {
                SearchEngines.all.forEach { engine ->
                    val selected = settings.searchEngine == engine.id
                    Row(
                        Modifier.fillMaxWidth().clickable { state.setSearchEngine(engine.id) }.padding(start = 16.dp, end = 8.dp, top = 3.dp, bottom = 3.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Text(
                            engine.name,
                            style = MaterialTheme.typography.bodyLarge.copy(
                                fontSize = 14.sp,
                                fontWeight = if (selected) FontWeight.W600 else FontWeight.W400,
                            ),
                            color = c.text,
                            modifier = Modifier.weight(1f),
                        )
                        RadioButton(
                            selected = selected,
                            onClick = { state.setSearchEngine(engine.id) },
                            colors = RadioButtonDefaults.colors(selectedColor = c.accent, unselectedColor = c.faint),
                        )
                    }
                }
            }

            Spacer(Modifier.height(22.dp))
            Eyebrow("Browsing")
            Spacer(Modifier.height(8.dp))
            Row(
                Modifier.fillMaxWidth().clip(cardShape).background(c.panel).border(1.dp, c.border, cardShape).padding(start = 16.dp, end = 12.dp, top = 12.dp, bottom = 12.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Column(Modifier.weight(1f)) {
                    Text("Reopen tabs on launch", style = MaterialTheme.typography.titleMedium, color = c.text)
                    Spacer(Modifier.height(2.dp))
                    Text("Off starts every space with a fresh New Tab.", style = MaterialTheme.typography.bodySmall.copy(fontSize = 12.sp), color = c.muted)
                }
                Spacer(Modifier.width(12.dp))
                NoxToggle(checked = settings.restoreSession, onCheckedChange = { state.setRestoreSession(it) })
            }

            Spacer(Modifier.height(22.dp))
            Eyebrow("About")
            Spacer(Modifier.height(8.dp))
            Column(Modifier.fillMaxWidth().clip(cardShape).background(c.panel).border(1.dp, c.border, cardShape).padding(16.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    NoxOrb(size = 40.dp)
                    Spacer(Modifier.width(12.dp))
                    Column {
                        Text("Noxium for Android", style = MaterialTheme.typography.titleMedium.copy(fontSize = 16.sp), color = c.text)
                        Text("Version ${BuildConfig.VERSION_NAME}", style = MaterialTheme.typography.bodySmall.copy(fontSize = 12.sp), color = c.muted)
                    }
                }
                Spacer(Modifier.height(14.dp))
                Text(
                    "A light, quiet browser built on Android System WebView, carrying the same design tokens, fonts and local-only data model as Noxium for Windows.",
                    style = MaterialTheme.typography.bodyMedium.copy(fontSize = 13.sp, lineHeight = 19.sp),
                    color = c.muted,
                )
                Spacer(Modifier.height(8.dp))
                Text(
                    "No account. No telemetry. Settings, history, bookmarks and downloads stay in this app's private storage.",
                    style = MaterialTheme.typography.bodyMedium.copy(fontSize = 13.sp, lineHeight = 19.sp),
                    color = c.muted,
                )
            }
        }
    }
}
