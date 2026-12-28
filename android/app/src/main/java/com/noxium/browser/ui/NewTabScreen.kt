package com.noxium.browser.ui

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Bookmark
import androidx.compose.material.icons.filled.Extension
import androidx.compose.material.icons.filled.FileDownload
import androidx.compose.material.icons.filled.History
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.Settings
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
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.noxium.browser.browser.BrowserState
import com.noxium.browser.core.Format
import com.noxium.browser.core.UrlResolver
import com.noxium.browser.data.Pin
import kotlinx.coroutines.delay
import java.util.Calendar
import java.util.Locale

/**
 * The New Tab page: Noxium's clock hero (date eyebrow, greeting, big Space Grotesk clock with
 * a cobalt colon, day-progress bar) plus the current space's pins, which take the place of
 * the desktop sidebar on a phone.
 */
@Composable
fun NewTabScreen(state: BrowserState) {
    val c = LocalNox.current
    state.revision
    var now by remember { mutableStateOf(Calendar.getInstance()) }
    var addPin by remember { mutableStateOf(false) }
    var editPin by remember { mutableStateOf<Pin?>(null) }

    LaunchedEffect(Unit) {
        while (true) {
            delay(500)
            now = Calendar.getInstance()
        }
    }

    val h24 = now.get(Calendar.HOUR_OF_DAY)
    val h12 = if (h24 % 12 == 0) 12 else h24 % 12
    val mm = now.get(Calendar.MINUTE)
    val meridiem = if (h24 < 12) "AM" else "PM"
    val pct = Format.dayProgressPercent(h24, mm, now.get(Calendar.SECOND))
    val clockStyle = MaterialTheme.typography.displayLarge.copy(
        fontSize = 62.sp,
        lineHeight = 64.sp,
        fontWeight = FontWeight.W600,
        letterSpacing = (-1.5).sp,
    )

    Column(
        Modifier
            .fillMaxSize()
            .background(c.bg)
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 20.dp)
            .padding(bottom = 26.dp),
    ) {
        Spacer(Modifier.height(34.dp))
        Text(
            Format.dateLine(now).uppercase(Locale.getDefault()),
            style = MaterialTheme.typography.labelSmall,
            color = c.muted,
        )
        Spacer(Modifier.height(12.dp))
        Box(Modifier.width(22.dp).height(2.dp).clip(CircleShape).background(c.accent))
        Spacer(Modifier.height(10.dp))
        Text(
            Format.greeting(h24),
            style = MaterialTheme.typography.headlineSmall.copy(fontSize = 20.sp),
            color = c.text,
        )
        Row(verticalAlignment = Alignment.Bottom) {
            Text(String.format(Locale.US, "%02d", h12), style = clockStyle, color = c.text)
            Text(":", style = clockStyle, color = c.accent)
            Text(String.format(Locale.US, "%02d", mm), style = clockStyle, color = c.text)
            Spacer(Modifier.width(9.dp))
            Text(
                meridiem,
                style = MaterialTheme.typography.labelSmall.copy(fontSize = 12.sp, letterSpacing = 1.4.sp),
                color = c.muted,
                modifier = Modifier.padding(bottom = 14.dp),
            )
        }
        Spacer(Modifier.height(10.dp))
        Box(Modifier.fillMaxWidth().height(3.dp).clip(CircleShape).background(c.fill)) {
            Box(Modifier.fillMaxWidth(pct / 100f).height(3.dp).background(c.accent))
        }

        Spacer(Modifier.height(34.dp))
        val pins = state.activeSpace.pins
        Row(verticalAlignment = Alignment.CenterVertically) {
            Eyebrow("Pinned")
            Spacer(Modifier.weight(1f))
            if (pins.isNotEmpty()) {
                Text(
                    "Hold a pin to edit",
                    style = MaterialTheme.typography.bodySmall.copy(fontSize = 11.sp),
                    color = c.faint,
                )
            }
        }
        Spacer(Modifier.height(12.dp))
        val cells: List<Pin?> = pins + listOf<Pin?>(null)
        Column(verticalArrangement = Arrangement.spacedBy(14.dp)) {
            cells.chunked(4).forEach { row ->
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    row.forEach { pin ->
                        if (pin == null) {
                            PinAddCell(Modifier.weight(1f)) { addPin = true }
                        } else {
                            PinCell(
                                pin = pin,
                                modifier = Modifier.weight(1f),
                                onClick = { state.navigateUrl(pin.url) },
                                onLongClick = { editPin = pin },
                            )
                        }
                    }
                    repeat(4 - row.size) { Spacer(Modifier.weight(1f)) }
                }
            }
        }

        Spacer(Modifier.height(38.dp))
        Row(
            Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.Center,
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Icon(Icons.Filled.Lock, contentDescription = null, tint = c.faint, modifier = Modifier.size(13.dp))
            Spacer(Modifier.width(6.dp))
            Text(
                "History, bookmarks and downloads stay on this device.",
                style = MaterialTheme.typography.bodySmall.copy(fontSize = 11.5.sp),
                color = c.faint,
            )
        }
    }

    if (addPin) {
        PinEditorDialog(
            pin = null,
            onDismiss = { addPin = false },
            onSave = { title, url ->
                state.addPin(url, title)
                addPin = false
            },
            onDelete = null,
        )
    }
    editPin?.let { p ->
        PinEditorDialog(
            pin = p,
            onDismiss = { editPin = null },
            onSave = { title, url ->
                state.updatePin(p.id, url, title)
                editPin = null
            },
            onDelete = {
                state.removePin(p.id)
                editPin = null
            },
        )
    }
}

private fun internalIcon(url: String): ImageVector? = when (UrlResolver.internalSection(url)) {
    "history" -> Icons.Filled.History
    "bookmarks" -> Icons.Filled.Bookmark
    "downloads" -> Icons.Filled.FileDownload
    "extensions" -> Icons.Filled.Extension
    "settings" -> Icons.Filled.Settings
    else -> null
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun PinCell(pin: Pin, modifier: Modifier, onClick: () -> Unit, onLongClick: () -> Unit) {
    val c = LocalNox.current
    val shape = RoundedCornerShape(17.dp)
    val internal = UrlResolver.isInternal(pin.url)
    val host = UrlResolver.prettyHost(pin.url)
    val label = pin.title.ifBlank { host.ifBlank { pin.url } }
    Column(modifier, horizontalAlignment = Alignment.CenterHorizontally) {
        Box(
            Modifier
                .size(56.dp)
                .clip(shape)
                .background(if (internal) c.accentSoft else NoxPalette.tileColor(host.ifBlank { pin.title }))
                .combinedClickable(onClick = onClick, onLongClick = onLongClick),
            contentAlignment = Alignment.Center,
        ) {
            val icon = if (internal) internalIcon(pin.url) else null
            if (internal) {
                if (icon != null) {
                    Icon(icon, contentDescription = null, tint = c.accent, modifier = Modifier.size(24.dp))
                } else {
                    NoxOrb(size = 28.dp)
                }
            } else {
                Text(
                    pin.title.trim().firstOrNull { it.isLetterOrDigit() }?.uppercase()
                        ?: host.firstOrNull { it.isLetterOrDigit() }?.uppercase()
                        ?: "?",
                    color = Color.White,
                    fontFamily = SpaceGrotesk,
                    fontWeight = FontWeight.W600,
                    fontSize = 22.sp,
                )
            }
        }
        Spacer(Modifier.height(7.dp))
        Text(
            label,
            style = MaterialTheme.typography.bodySmall.copy(fontSize = 11.5.sp),
            color = c.muted,
            maxLines = 1,
            overflow = TextOverflow.Ellipsis,
            textAlign = TextAlign.Center,
        )
    }
}

@Composable
private fun PinAddCell(modifier: Modifier, onClick: () -> Unit) {
    val c = LocalNox.current
    Column(modifier, horizontalAlignment = Alignment.CenterHorizontally) {
        Box(
            Modifier
                .size(56.dp)
                .clip(RoundedCornerShape(17.dp))
                .background(c.fill)
                .border(1.dp, c.border, RoundedCornerShape(17.dp))
                .clickable(onClick = onClick),
            contentAlignment = Alignment.Center,
        ) {
            Icon(Icons.Filled.Add, contentDescription = "Add pin", tint = c.muted, modifier = Modifier.size(23.dp))
        }
        Spacer(Modifier.height(7.dp))
        Text(
            "Add pin",
            style = MaterialTheme.typography.bodySmall.copy(fontSize = 11.5.sp),
            color = c.faint,
            maxLines = 1,
        )
    }
}

/** Add / edit dialog for a New Tab pin. Bare section names (history, settings…) become noxium:// pages. */
@Composable
fun PinEditorDialog(
    pin: Pin?,
    onDismiss: () -> Unit,
    onSave: (title: String, url: String) -> Unit,
    onDelete: (() -> Unit)?,
) {
    val c = LocalNox.current
    var title by remember { mutableStateOf(pin?.title ?: "") }
    var url by remember { mutableStateOf(pin?.url ?: "") }

    val raw = url.trim()
    val section = raw.lowercase(Locale.US)
    val effective = if (section in UrlResolver.internalSections) UrlResolver.internalUrl(section) else raw
    val resolved = UrlResolver.resolve(effective, null)
    val valid = effective.isNotEmpty() && (UrlResolver.isHttp(resolved) || UrlResolver.isInternal(resolved))

    NoxDialog(onDismiss = onDismiss) {
        Text(
            if (pin == null) "Add pin" else "Edit pin",
            style = MaterialTheme.typography.headlineSmall,
            color = c.text,
        )
        Spacer(Modifier.height(4.dp))
        Text(
            "Pins sit on this space's New Tab and open in the current tab.",
            style = MaterialTheme.typography.bodySmall.copy(fontSize = 12.5.sp),
            color = c.muted,
        )
        Spacer(Modifier.height(16.dp))
        Eyebrow("Address")
        Spacer(Modifier.height(7.dp))
        NoxField(
            value = url,
            onValueChange = { url = it.take(400) },
            placeholder = "example.com or noxium://history",
        )
        Spacer(Modifier.height(14.dp))
        Eyebrow("Label (optional)")
        Spacer(Modifier.height(7.dp))
        NoxField(
            value = title,
            onValueChange = { title = it.take(24) },
            placeholder = "Shown under the tile",
        )
        if (raw.isNotEmpty() && !valid) {
            Spacer(Modifier.height(9.dp))
            Text(
                "Enter a web address, or a Noxium page like noxium://history.",
                style = MaterialTheme.typography.bodySmall.copy(fontSize = 12.sp),
                color = c.danger,
            )
        }
        Spacer(Modifier.height(20.dp))
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            if (onDelete != null) {
                NoxTextButton("Remove", onClick = onDelete, color = c.danger)
            }
            Spacer(Modifier.weight(1f))
            NoxTextButton("Cancel", onClick = onDismiss, color = c.muted)
            Spacer(Modifier.width(6.dp))
            NoxButton(
                text = if (pin == null) "Add pin" else "Save",
                onClick = { onSave(title, effective) },
                enabled = valid,
            )
        }
    }
}
