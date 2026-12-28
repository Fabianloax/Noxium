package com.noxium.browser.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.Bookmark
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Computer
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.Extension
import androidx.compose.material.icons.filled.FileDownload
import androidx.compose.material.icons.filled.History
import androidx.compose.material.icons.filled.Language
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material.icons.filled.Share
import androidx.compose.material.icons.filled.Star
import androidx.compose.material.icons.filled.StarBorder
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.ExperimentalComposeUiApi
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.noxium.browser.BuildConfig
import com.noxium.browser.browser.BrowserState
import com.noxium.browser.browser.Overlay
import com.noxium.browser.core.Suggestion
import com.noxium.browser.core.SuggestionAction
import com.noxium.browser.core.SuggestionIcon
import com.noxium.browser.core.Suggestions
import com.noxium.browser.core.UrlResolver
import com.noxium.browser.data.Space
import com.noxium.browser.data.Tab
import kotlinx.coroutines.delay

// ─────────────────────────────────────────────────────────── Omnibox

@OptIn(ExperimentalComposeUiApi::class)
@Composable
fun OmniboxOverlay(state: BrowserState) {
    val c = LocalNox.current
    state.revision
    var query by remember { mutableStateOf(state.currentUrl) }
    val focus = remember { FocusRequester() }
    val keyboard = LocalSoftwareKeyboardController.current
    val space = state.activeSpace
    val suggestions = remember(query, state.revision, state.activeTabId, space.id) {
        Suggestions.build(
            raw = query,
            engineId = state.settings.searchEngine,
            tabs = space.tabs,
            activeTabId = state.activeTabId,
            history = state.store.history,
            bookmarks = state.store.bookmarks,
        )
    }
    val submit: (String) -> Unit = { raw ->
        keyboard?.hide()
        state.overlay = Overlay.None
        if (raw.isNotBlank()) state.navigate(raw)
    }

    LaunchedEffect(Unit) {
        delay(60)
        try {
            focus.requestFocus()
        } catch (_: Exception) {
        }
        delay(160)
        keyboard?.show()
    }

    Column(
        Modifier
            .fillMaxSize()
            .background(c.bg)
            .windowInsetsPadding(WindowInsets.safeDrawing)
            .imePadding(),
    ) {
        Row(
            Modifier.fillMaxWidth().padding(start = 12.dp, end = 6.dp, top = 8.dp, bottom = 6.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            NoxField(
                value = query,
                onValueChange = { query = it },
                placeholder = "Search or type a URL",
                modifier = Modifier.weight(1f),
                focusRequester = focus,
                keyboardOptions = KeyboardOptions(imeAction = ImeAction.Go),
                keyboardActions = KeyboardActions(onGo = { submit(query) }),
                leading = {
                    val tab = state.currentTab()
                    if (tab != null) {
                        FavTile(tabSeed(tab), tabLetter(tab), size = 24.dp)
                    } else {
                        Icon(Icons.Filled.Search, contentDescription = null, tint = c.muted, modifier = Modifier.size(18.dp))
                    }
                },
                trailing = {
                    if (query.isNotEmpty()) {
                        NoxIconBtn(
                            Icons.Filled.Close,
                            "Clear",
                            onClick = { query = "" },
                            tint = c.muted,
                            size = 28.dp,
                            iconSize = 16.dp,
                        )
                    }
                },
            )
            NoxTextButton(
                "Cancel",
                onClick = {
                    keyboard?.hide()
                    state.overlay = Overlay.None
                },
                color = c.muted,
            )
        }
        Hairline()
        if (suggestions.isEmpty()) {
            Column(Modifier.fillMaxWidth().padding(horizontal = 22.dp, vertical = 26.dp)) {
                Eyebrow("Local suggestions")
                Spacer(Modifier.height(8.dp))
                Text(
                    "Search the web, type an address, or use a bang like !g, !yt or !w. Suggestions come from tabs, history and bookmarks on this device — nothing is sent anywhere to build this list.",
                    style = MaterialTheme.typography.bodyMedium.copy(lineHeight = 20.sp),
                    color = c.muted,
                )
            }
        } else {
            LazyColumn(Modifier.fillMaxSize()) {
                items(suggestions, key = { it.action.name + "|" + it.value }) { s ->
                    SuggestionRow(
                        s = s,
                        onClick = {
                            if (s.action == SuggestionAction.SWITCH_TAB) {
                                keyboard?.hide()
                                state.selectTab(s.value)
                            } else {
                                submit(s.value)
                            }
                        },
                    )
                }
            }
        }
    }
}

@Composable
private fun SuggestionRow(s: Suggestion, onClick: () -> Unit) {
    val c = LocalNox.current
    Row(
        Modifier.fillMaxWidth().clickable(onClick = onClick).padding(horizontal = 16.dp, vertical = 9.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        SuggestionLead(s)
        Spacer(Modifier.width(12.dp))
        Column(Modifier.weight(1f)) {
            Text(
                s.title,
                style = MaterialTheme.typography.bodyLarge.copy(fontSize = 15.sp, fontWeight = FontWeight.W500),
                color = c.text,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
            if (s.subtitle.isNotBlank()) {
                Spacer(Modifier.height(1.dp))
                Text(
                    s.subtitle,
                    style = MaterialTheme.typography.bodySmall.copy(fontSize = 12.sp),
                    color = c.muted,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
            }
        }
        if (s.badge.isNotBlank()) {
            Spacer(Modifier.width(8.dp))
            Eyebrow(s.badge, color = c.faint)
        }
    }
}

@Composable
private fun SuggestionLead(s: Suggestion) {
    val c = LocalNox.current
    if (s.tileSeed != null) {
        FavTile(s.tileSeed, firstLetter(s.title.ifBlank { s.subtitle }), size = 34.dp)
        return
    }
    val (icon, soft) = when (s.icon) {
        SuggestionIcon.SEARCH -> Icons.Filled.Search to true
        SuggestionIcon.BANG -> Icons.Filled.Language to true
        SuggestionIcon.GLOBE -> Icons.Filled.Language to false
        SuggestionIcon.HISTORY -> Icons.Filled.History to false
        SuggestionIcon.BOOKMARK -> Icons.Filled.Star to false
        SuggestionIcon.TAB -> Icons.Filled.Language to false
        SuggestionIcon.PAGE -> Icons.Filled.Search to true
    }
    Box(
        Modifier
            .size(34.dp)
            .clip(RoundedCornerShape(10.dp))
            .background(if (soft) c.accentSoft else c.fill),
        contentAlignment = Alignment.Center,
    ) {
        if (s.icon == SuggestionIcon.PAGE) {
            NoxOrb(size = 21.dp)
        } else {
            Icon(icon, contentDescription = null, tint = if (soft) c.accent else c.muted, modifier = Modifier.size(18.dp))
        }
    }
}

// ─────────────────────────────────────────────────────────── Tabs

@Composable
fun TabsOverlay(state: BrowserState) {
    val c = LocalNox.current
    state.revision
    val space = state.activeSpace
    Column(
        Modifier
            .fillMaxSize()
            .background(c.bg)
            .windowInsetsPadding(WindowInsets.safeDrawing),
    ) {
        Row(
            Modifier.fillMaxWidth().height(56.dp).padding(start = 18.dp, end = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text("Tabs", style = MaterialTheme.typography.headlineSmall, color = c.text)
            Spacer(Modifier.width(10.dp))
            Eyebrow("${space.tabs.size} open", color = c.faint)
            Spacer(Modifier.weight(1f))
            NoxIconBtn(Icons.Filled.Close, "Close tabs", onClick = { state.overlay = Overlay.None }, tint = c.text)
        }
        LazyRow(
            contentPadding = PaddingValues(horizontal = 16.dp),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            items(state.store.state.spaces, key = { it.id }) { sp ->
                SpaceChip(sp = sp, active = sp.id == space.id, onClick = { state.selectSpace(sp.id) })
            }
            item(key = "manage-spaces") {
                val shape = RoundedCornerShape(11.dp)
                Row(
                    Modifier
                        .height(36.dp)
                        .clip(shape)
                        .background(c.panel)
                        .border(1.dp, c.border, shape)
                        .clickable { state.overlay = Overlay.Spaces }
                        .padding(horizontal = 12.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Icon(Icons.Filled.Edit, contentDescription = null, tint = c.muted, modifier = Modifier.size(14.dp))
                    Spacer(Modifier.width(6.dp))
                    Text(
                        "Spaces",
                        style = MaterialTheme.typography.labelLarge.copy(fontSize = 12.5.sp),
                        color = c.muted,
                    )
                }
            }
        }
        Spacer(Modifier.height(12.dp))
        Hairline()
        LazyColumn(
            Modifier.weight(1f).fillMaxWidth(),
            contentPadding = PaddingValues(horizontal = 16.dp, vertical = 14.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            items(space.tabs, key = { it.id }) { t ->
                TabCard(
                    state = state,
                    t = t,
                    active = t.id == state.activeTabId,
                    onClick = { state.selectTab(t.id) },
                    onClose = { state.closeTab(t.id) },
                )
            }
        }
        Box(
            Modifier.fillMaxWidth().padding(horizontal = 16.dp).padding(top = 4.dp, bottom = 14.dp),
        ) {
            NoxButton(
                text = "New tab",
                onClick = { state.newTab() },
                modifier = Modifier.fillMaxWidth(),
                icon = Icons.Filled.Add,
                filled = false,
            )
        }
    }
}

@Composable
private fun SpaceChip(sp: Space, active: Boolean, onClick: () -> Unit) {
    val c = LocalNox.current
    val col = NoxPalette.parseHex(sp.color)
    val shape = RoundedCornerShape(11.dp)
    Row(
        Modifier
            .height(36.dp)
            .clip(shape)
            .background(if (active) c.accentSoft else c.sidebar)
            .border(1.dp, if (active) c.accent else c.border, shape)
            .clickable(onClick = onClick)
            .padding(start = 5.dp, end = 11.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(
            Modifier.size(24.dp).clip(RoundedCornerShape(8.dp)).background(col),
            contentAlignment = Alignment.Center,
        ) {
            Text(
                sp.letter,
                color = Color.White,
                fontFamily = SpaceGrotesk,
                fontWeight = FontWeight.W600,
                fontSize = 12.sp,
            )
        }
        Spacer(Modifier.width(7.dp))
        Text(
            sp.name,
            style = MaterialTheme.typography.labelLarge.copy(fontSize = 12.5.sp),
            color = if (active) c.accent else c.text,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
        )
        Spacer(Modifier.width(6.dp))
        Text(
            sp.tabs.size.toString(),
            style = MaterialTheme.typography.labelSmall,
            color = if (active) c.accent else c.faint,
        )
    }
}

@Composable
private fun TabCard(state: BrowserState, t: Tab, active: Boolean, onClick: () -> Unit, onClose: () -> Unit) {
    val c = LocalNox.current
    val shape = RoundedCornerShape(16.dp)
    Row(
        Modifier
            .fillMaxWidth()
            .clip(shape)
            .background(c.panel)
            .border(if (active) 1.5.dp else 1.dp, if (active) c.accent else c.border, shape)
            .clickable(onClick = onClick)
            .padding(start = 12.dp, end = 4.dp, top = 10.dp, bottom = 10.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        FavTile(tabSeed(t), tabLetter(t), size = 34.dp, icon = state.iconFor(t.id))
        Spacer(Modifier.width(12.dp))
        Column(Modifier.weight(1f)) {
            Text(
                t.title.ifBlank { state.titleFor(t.url) },
                style = MaterialTheme.typography.bodyLarge.copy(fontSize = 14.sp, fontWeight = FontWeight.W600),
                color = c.text,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
            Spacer(Modifier.height(1.dp))
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(
                    tabSubtitle(t) { state.sectionTitle(it) },
                    style = MaterialTheme.typography.bodySmall.copy(fontSize = 12.sp),
                    color = c.muted,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f, fill = false),
                )
                if (active) {
                    Spacer(Modifier.width(8.dp))
                    Text(
                        "CURRENT",
                        style = MaterialTheme.typography.labelSmall.copy(fontSize = 9.sp),
                        color = c.accent,
                    )
                }
            }
        }
        NoxIconBtn(Icons.Filled.Close, "Close tab", onClick = onClose, tint = c.faint, size = 36.dp, iconSize = 17.dp)
    }
}

// ─────────────────────────────────────────────────────────── Spaces

@Composable
fun SpacesOverlay(state: BrowserState) {
    val c = LocalNox.current
    state.revision
    var editorSpace by remember { mutableStateOf<Space?>(null) }
    var creating by remember { mutableStateOf(false) }
    Column(
        Modifier
            .fillMaxSize()
            .background(c.bg)
            .windowInsetsPadding(WindowInsets.safeDrawing),
    ) {
        Row(
            Modifier.fillMaxWidth().height(56.dp).padding(start = 18.dp, end = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text("Spaces", style = MaterialTheme.typography.headlineSmall, color = c.text)
            Spacer(Modifier.width(10.dp))
            Eyebrow("${state.store.state.spaces.size} total", color = c.faint)
            Spacer(Modifier.weight(1f))
            NoxIconBtn(Icons.Filled.Close, "Close spaces", onClick = { state.overlay = Overlay.None }, tint = c.text)
        }
        Hairline()
        LazyColumn(
            Modifier.weight(1f).fillMaxWidth(),
            contentPadding = PaddingValues(horizontal = 16.dp, vertical = 14.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            items(state.store.state.spaces, key = { it.id }) { sp ->
                SpaceCard(
                    sp = sp,
                    active = sp.id == state.activeSpaceId,
                    tabCount = sp.tabs.size,
                    pinCount = sp.pins.size,
                    onClick = { state.selectSpace(sp.id) },
                    onEdit = { editorSpace = sp },
                )
            }
        }
        Box(
            Modifier.fillMaxWidth().padding(horizontal = 16.dp).padding(top = 4.dp, bottom = 14.dp),
        ) {
            NoxButton(
                text = "New space",
                onClick = { creating = true },
                modifier = Modifier.fillMaxWidth(),
                icon = Icons.Filled.Add,
                filled = false,
            )
        }
    }
    editorSpace?.let { sp ->
        SpaceEditorDialog(
            space = sp,
            isNew = false,
            canDelete = state.store.state.spaces.size > 1,
            onDismiss = { editorSpace = null },
            onSave = { name, color ->
                state.updateSpace(sp.id, name, color)
                editorSpace = null
            },
            onDelete = {
                state.deleteSpace(sp.id)
                editorSpace = null
            },
        )
    }
    if (creating) {
        SpaceEditorDialog(
            space = null,
            isNew = true,
            canDelete = false,
            onDismiss = { creating = false },
            onSave = { name, color ->
                creating = false
                state.addSpace(name, color)
            },
            onDelete = {},
        )
    }
}

@Composable
private fun SpaceCard(sp: Space, active: Boolean, tabCount: Int, pinCount: Int, onClick: () -> Unit, onEdit: () -> Unit) {
    val c = LocalNox.current
    val shape = RoundedCornerShape(18.dp)
    Row(
        Modifier
            .fillMaxWidth()
            .clip(shape)
            .background(c.panel)
            .border(if (active) 1.5.dp else 1.dp, if (active) c.accent else c.border, shape)
            .clickable(onClick = onClick)
            .padding(start = 12.dp, end = 6.dp, top = 12.dp, bottom = 12.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(
            Modifier.size(40.dp).clip(RoundedCornerShape(13.dp)).background(NoxPalette.parseHex(sp.color)),
            contentAlignment = Alignment.Center,
        ) {
            Text(
                sp.letter,
                color = Color.White,
                fontFamily = SpaceGrotesk,
                fontWeight = FontWeight.W600,
                fontSize = 18.sp,
            )
        }
        Spacer(Modifier.width(12.dp))
        Column(Modifier.weight(1f)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(
                    sp.name,
                    style = MaterialTheme.typography.titleMedium.copy(fontSize = 16.sp),
                    color = c.text,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f, fill = false),
                )
                if (active) {
                    Spacer(Modifier.width(8.dp))
                    Text(
                        "ACTIVE",
                        style = MaterialTheme.typography.labelSmall.copy(fontSize = 9.sp),
                        color = c.accent,
                    )
                }
            }
            Spacer(Modifier.height(2.dp))
            Text(
                "$tabCount ${if (tabCount == 1) "tab" else "tabs"}  ·  $pinCount ${if (pinCount == 1) "pin" else "pins"}",
                style = MaterialTheme.typography.bodySmall.copy(fontSize = 12.sp),
                color = c.muted,
            )
        }
        NoxIconBtn(Icons.Filled.Edit, "Edit ${sp.name}", onClick = onEdit, tint = c.muted, size = 38.dp, iconSize = 18.dp)
    }
}

private val SPACE_COLORS = listOf(
    "#3551D2", "#4E5BD8", "#6842C9", "#C23A6C", "#D93025", "#C25A2A",
    "#946400", "#4A7F3C", "#167C56", "#0E7F7E", "#0B6FA6", "#5F6368",
)

@Composable
fun SpaceEditorDialog(
    space: Space?,
    isNew: Boolean,
    canDelete: Boolean,
    onDismiss: () -> Unit,
    onSave: (String, String) -> Unit,
    onDelete: () -> Unit,
) {
    val c = LocalNox.current
    var name by remember { mutableStateOf(space?.name ?: "") }
    var color by remember { mutableStateOf(space?.color ?: SPACE_COLORS[0]) }
    val palette = remember(space) {
        if (space != null && SPACE_COLORS.none { it.equals(space.color, ignoreCase = true) }) {
            listOf(space.color) + SPACE_COLORS.take(11)
        } else {
            SPACE_COLORS
        }
    }

    NoxDialog(onDismiss = onDismiss) {
        Text(
            if (isNew) "New space" else "Edit space",
            style = MaterialTheme.typography.headlineSmall,
            color = c.text,
        )
        Spacer(Modifier.height(4.dp))
        Text(
            "Each space keeps its own tabs, pins and colour.",
            style = MaterialTheme.typography.bodySmall.copy(fontSize = 12.5.sp),
            color = c.muted,
        )
        Spacer(Modifier.height(16.dp))
        Eyebrow("Name")
        Spacer(Modifier.height(7.dp))
        NoxField(
            value = name,
            onValueChange = { name = it.take(28) },
            placeholder = if (isNew) "e.g. Work" else "Space name",
        )
        Spacer(Modifier.height(16.dp))
        Eyebrow("Colour")
        Spacer(Modifier.height(10.dp))
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            palette.chunked(6).forEach { row ->
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    row.forEach { hex ->
                        val selected = color.equals(hex, ignoreCase = true)
                        Box(
                            Modifier
                                .size(36.dp)
                                .clip(CircleShape)
                                .background(NoxPalette.parseHex(hex))
                                .then(if (selected) Modifier.border(2.5.dp, c.text, CircleShape) else Modifier)
                                .clickable { color = hex },
                            contentAlignment = Alignment.Center,
                        ) {
                            if (selected) {
                                Icon(
                                    Icons.Filled.Check,
                                    contentDescription = "Selected colour",
                                    tint = Color.White,
                                    modifier = Modifier.size(18.dp),
                                )
                            }
                        }
                    }
                }
            }
        }
        Spacer(Modifier.height(20.dp))
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            if (!isNew && canDelete) {
                NoxTextButton("Delete", onClick = onDelete, color = c.danger)
            }
            Spacer(Modifier.weight(1f))
            NoxTextButton("Cancel", onClick = onDismiss, color = c.muted)
            Spacer(Modifier.width(6.dp))
            NoxButton(
                text = if (isNew) "Create" else "Save",
                onClick = { onSave(name, color) },
                enabled = name.isNotBlank(),
            )
        }
    }
}

// ─────────────────────────────────────────────────────────── Menu

@Composable
fun MenuOverlay(state: BrowserState) {
    val c = LocalNox.current
    state.revision
    val tab = state.currentTab()
    val space = state.activeSpace
    val spaceColor = NoxPalette.parseHex(space.color)
    val dismiss = { state.overlay = Overlay.None }
    val scrimSource = remember { MutableInteractionSource() }
    val sheetSource = remember { MutableInteractionSource() }

    Box(
        Modifier
            .fillMaxSize()
            .background(c.scrim)
            .clickable(interactionSource = scrimSource, indication = null, onClick = dismiss),
    ) {
        Column(
            Modifier
                .align(Alignment.BottomCenter)
                .fillMaxWidth()
                .fillMaxHeight(0.9f)
                .clip(RoundedCornerShape(topStart = 24.dp, topEnd = 24.dp))
                .background(c.panel)
                .clickable(interactionSource = sheetSource, indication = null) {}
                .windowInsetsPadding(WindowInsets.navigationBars),
        ) {
            Box(Modifier.fillMaxWidth().padding(top = 10.dp, bottom = 2.dp), contentAlignment = Alignment.Center) {
                Box(Modifier.width(38.dp).height(4.dp).clip(CircleShape).background(c.borderStrong))
            }
            Column(
                Modifier
                    .weight(1f)
                    .verticalScroll(rememberScrollState())
                    .padding(horizontal = 18.dp),
            ) {
                Row(
                    Modifier.fillMaxWidth().padding(top = 8.dp, bottom = 14.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    NoxOrb(size = 26.dp)
                    Spacer(Modifier.width(9.dp))
                    Text("Noxium", style = MaterialTheme.typography.titleLarge, color = c.text)
                    Spacer(Modifier.weight(1f))
                    Eyebrow("v${BuildConfig.VERSION_NAME}", color = c.faint)
                }

                Eyebrow("Browse")
                Spacer(Modifier.height(7.dp))
                MenuGroup {
                    MenuRow(Icons.Filled.Add, "New tab") { state.newTab() }
                    MenuRow(Icons.Filled.History, "History") { state.openInternal("history") }
                    MenuRow(Icons.Filled.Bookmark, "Bookmarks") { state.openInternal("bookmarks") }
                    MenuRow(Icons.Filled.FileDownload, "Downloads") { state.openInternal("downloads") }
                    MenuRow(Icons.Filled.Extension, "Extensions") { state.openInternal("extensions") }
                }

                if (tab != null && UrlResolver.isHttp(tab.url)) {
                    Spacer(Modifier.height(16.dp))
                    Eyebrow("This page")
                    Spacer(Modifier.height(7.dp))
                    MenuGroup {
                        MenuRow(
                            icon = if (state.isBookmarked) Icons.Filled.Star else Icons.Filled.StarBorder,
                            label = if (state.isBookmarked) "Remove bookmark" else "Bookmark this page",
                            tint = if (state.isBookmarked) c.accent else null,
                        ) { state.toggleBookmark() }
                        MenuRow(Icons.Filled.Share, "Share page") {
                            dismiss()
                            state.shareCurrent()
                        }
                        MenuRow(
                            icon = Icons.Filled.Computer,
                            label = "Desktop site",
                            trailingText = if (tab.desktopSite) "On" else "Off",
                            trailingTint = if (tab.desktopSite) c.accent else c.muted,
                        ) { state.toggleDesktopSite() }
                        MenuRow(Icons.Filled.Refresh, "Reload") {
                            dismiss()
                            state.reload()
                        }
                    }
                }

                Spacer(Modifier.height(16.dp))
                Eyebrow("Space & settings")
                Spacer(Modifier.height(7.dp))
                MenuGroup {
                    Row(
                        Modifier.fillMaxWidth().clickable { state.overlay = Overlay.Spaces }.padding(horizontal = 14.dp, vertical = 11.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Box(
                            Modifier.size(22.dp).clip(RoundedCornerShape(7.dp)).background(spaceColor),
                            contentAlignment = Alignment.Center,
                        ) {
                            Text(
                                space.letter,
                                color = Color.White,
                                fontFamily = SpaceGrotesk,
                                fontWeight = FontWeight.W600,
                                fontSize = 11.sp,
                            )
                        }
                        Spacer(Modifier.width(12.dp))
                        Text(
                            "Spaces",
                            style = MaterialTheme.typography.bodyLarge.copy(fontSize = 14.5.sp, fontWeight = FontWeight.W500),
                            color = c.text,
                            modifier = Modifier.weight(1f),
                        )
                        Text(
                            space.name,
                            style = MaterialTheme.typography.labelMedium.copy(fontSize = 12.sp),
                            color = c.muted,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis,
                            modifier = Modifier.widthIn(max = 130.dp),
                        )
                    }
                    MenuRow(Icons.Filled.Settings, "Settings") { state.openInternal("settings") }
                }

                Spacer(Modifier.height(18.dp))
                Text(
                    "Everything stays on this device. Pages render with Android System WebView; extensions are supported in the Noxium Windows app only.",
                    style = MaterialTheme.typography.bodySmall.copy(fontSize = 11.5.sp, lineHeight = 16.sp),
                    color = c.faint,
                )
                Spacer(Modifier.height(18.dp))
            }
        }
    }
}

@Composable
private fun MenuGroup(content: @Composable ColumnScope.() -> Unit) {
    val c = LocalNox.current
    val shape = RoundedCornerShape(18.dp)
    Column(
        Modifier
            .fillMaxWidth()
            .clip(shape)
            .background(c.sidebar)
            .border(1.dp, c.border, shape),
        content = content,
    )
}

@Composable
private fun MenuRow(
    icon: ImageVector,
    label: String,
    tint: Color? = null,
    trailingText: String? = null,
    trailingTint: Color? = null,
    onClick: () -> Unit,
) {
    val c = LocalNox.current
    Row(
        Modifier.fillMaxWidth().clickable(onClick = onClick).padding(horizontal = 14.dp, vertical = 12.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(icon, contentDescription = null, tint = tint ?: c.muted, modifier = Modifier.size(20.dp))
        Spacer(Modifier.width(13.dp))
        Text(
            label,
            style = MaterialTheme.typography.bodyLarge.copy(fontSize = 14.5.sp, fontWeight = FontWeight.W500),
            color = c.text,
            modifier = Modifier.weight(1f),
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
        )
        if (trailingText != null) {
            Text(
                trailingText,
                style = MaterialTheme.typography.labelMedium.copy(fontSize = 12.sp),
                color = trailingTint ?: c.muted,
            )
        }
    }
}
