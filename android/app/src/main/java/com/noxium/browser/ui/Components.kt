package com.noxium.browser.ui

import android.graphics.Bitmap
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Close
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.noxium.browser.core.UrlResolver
import com.noxium.browser.data.Tab

/**
 * Noxium's orb brandmark, drawn as vectors so it stays crisp at every density: a rounded
 * accent tile with three white spokes. Same geometry as the Windows app's logo.
 */
@Composable
fun NoxOrb(modifier: Modifier = Modifier, size: Dp = 28.dp) {
    val c = LocalNox.current
    Canvas(modifier.size(size)) {
        val s = this.size.minDimension / 24f
        drawRoundRect(
            brush = Brush.linearGradient(
                colors = listOf(c.accent, c.accentHover),
                start = Offset(0f, 0f),
                end = Offset(this.size.width, this.size.height),
            ),
            topLeft = Offset(0.75f * s, 0.75f * s),
            size = Size(22.5f * s, 22.5f * s),
            cornerRadius = CornerRadius(6.6f * s, 6.6f * s),
        )
        val stroke = 2.2f * s
        val spokes = Color.White
        drawLine(spokes, Offset(12f * s, 5.6f * s), Offset(12f * s, 18.4f * s), strokeWidth = stroke, cap = StrokeCap.Round)
        drawLine(spokes, Offset(6.46f * s, 8.8f * s), Offset(17.54f * s, 15.2f * s), strokeWidth = stroke, cap = StrokeCap.Round)
        drawLine(spokes, Offset(17.54f * s, 8.8f * s), Offset(6.46f * s, 15.2f * s), strokeWidth = stroke, cap = StrokeCap.Round)
    }
}

/** Round tappable icon button with a circular ripple. */
@Composable
fun NoxIconBtn(
    icon: ImageVector,
    contentDescription: String?,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    tint: Color = LocalNox.current.muted,
    size: Dp = 40.dp,
    iconSize: Dp = 21.dp,
    background: Color = Color.Transparent,
) {
    Box(
        modifier
            .size(size)
            .clip(CircleShape)
            .background(background)
            .clickable(enabled = enabled, onClick = onClick),
        contentAlignment = Alignment.Center,
    ) {
        Icon(
            imageVector = icon,
            contentDescription = contentDescription,
            tint = if (enabled) tint else tint.copy(alpha = 0.32f),
            modifier = Modifier.size(iconSize),
        )
    }
}

@Composable
fun Hairline(modifier: Modifier = Modifier, color: Color = LocalNox.current.border) {
    Box(modifier.fillMaxWidth().height(1.dp).background(color))
}

/** Small uppercase label used above groups, matching the desktop eyebrow style. */
@Composable
fun Eyebrow(text: String, modifier: Modifier = Modifier, color: Color = LocalNox.current.faint) {
    Text(
        text = text.uppercase(),
        style = MaterialTheme.typography.labelSmall,
        color = color,
        modifier = modifier,
    )
}

fun firstLetter(text: String): String =
    text.trim().firstOrNull { it.isLetterOrDigit() }?.uppercase() ?: "?"

/** Letter shown inside a favicon tile: N for New Tab, i for local pages, the domain's first letter otherwise. */
fun tabLetter(tab: Tab): String = when {
    tab.url.isEmpty() -> "N"
    UrlResolver.isInternal(tab.url) -> "i"
    else -> firstLetter(UrlResolver.prettyHost(tab.url).ifBlank { tab.title })
}

fun tabSeed(tab: Tab): String? = when {
    tab.url.isEmpty() -> null
    UrlResolver.isInternal(tab.url) -> "noxium"
    else -> UrlResolver.prettyHost(tab.url)
}

fun tabSubtitle(tab: Tab, sectionTitle: (String) -> String): String = when {
    tab.url.isEmpty() -> "New Tab"
    UrlResolver.isInternal(tab.url) -> sectionTitle(UrlResolver.internalSection(tab.url) ?: "history") + " — Noxium"
    else -> UrlResolver.prettyHost(tab.url).ifBlank { tab.url }
}

/** Rounded square tile: a real favicon when the site provided one, otherwise a stable colour with a letter. */
@Composable
fun FavTile(
    seed: String?,
    label: String,
    size: Dp = 32.dp,
    icon: Bitmap? = null,
    modifier: Modifier = Modifier,
) {
    Box(
        modifier
            .size(size)
            .clip(RoundedCornerShape(size * 0.29f))
            .background(NoxPalette.tileColor(seed ?: label)),
        contentAlignment = Alignment.Center,
    ) {
        if (icon != null) {
            Image(
                bitmap = icon.asImageBitmap(),
                contentDescription = null,
                modifier = Modifier.size(size * 0.64f),
                contentScale = ContentScale.Fit,
            )
        } else {
            Text(
                text = label.trim().take(1).uppercase().ifEmpty { "?" },
                color = Color.White,
                fontFamily = SpaceGrotesk,
                fontWeight = FontWeight.W600,
                fontSize = (size.value * 0.44f).sp,
            )
        }
    }
}

/** Filled accent button (or a quiet tonal one with filled = false). Pass fillMaxWidth() for full-width CTAs. */
@Composable
fun NoxButton(
    text: String,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    enabled: Boolean = true,
    icon: ImageVector? = null,
    filled: Boolean = true,
    color: Color? = null,
    contentColor: Color? = null,
) {
    val c = LocalNox.current
    val bg = if (filled) (color ?: c.accent) else c.fill
    val fg = contentColor ?: if (filled) c.accentText else c.text
    Row(
        modifier
            .height(46.dp)
            .clip(RoundedCornerShape(13.dp))
            .background(if (enabled) bg else bg.copy(alpha = 0.45f))
            .clickable(enabled = enabled, onClick = onClick)
            .padding(horizontal = 18.dp),
        horizontalArrangement = Arrangement.Center,
        verticalAlignment = Alignment.CenterVertically,
    ) {
        if (icon != null) {
            Icon(icon, contentDescription = null, tint = fg, modifier = Modifier.size(18.dp))
            Spacer(Modifier.width(7.dp))
        }
        Text(
            text = text,
            color = fg,
            style = MaterialTheme.typography.labelLarge.copy(fontSize = 14.sp),
            maxLines = 1,
        )
    }
}

/** Quiet text button for headers and dialogs. */
@Composable
fun NoxTextButton(
    text: String,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    color: Color = LocalNox.current.accent,
    enabled: Boolean = true,
) {
    Box(
        modifier
            .clip(RoundedCornerShape(10.dp))
            .clickable(enabled = enabled, onClick = onClick)
            .padding(horizontal = 10.dp, vertical = 8.dp),
    ) {
        Text(
            text = text,
            color = if (enabled) color else color.copy(alpha = 0.4f),
            style = MaterialTheme.typography.labelLarge,
            maxLines = 1,
        )
    }
}

/** Pill-shaped text field used by the omnibox and the editors. */
@Composable
fun NoxField(
    value: String,
    onValueChange: (String) -> Unit,
    placeholder: String,
    modifier: Modifier = Modifier,
    focusRequester: FocusRequester? = null,
    keyboardOptions: KeyboardOptions = KeyboardOptions.Default,
    keyboardActions: KeyboardActions = KeyboardActions.Default,
    leading: (@Composable () -> Unit)? = null,
    trailing: (@Composable () -> Unit)? = null,
    textStyle: TextStyle = MaterialTheme.typography.bodyLarge.copy(fontSize = 15.sp),
) {
    val c = LocalNox.current
    Row(
        modifier
            .height(48.dp)
            .clip(RoundedCornerShape(14.dp))
            .background(c.fill)
            .padding(horizontal = 12.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        if (leading != null) {
            leading()
            Spacer(Modifier.width(8.dp))
        }
        Box(Modifier.weight(1f), contentAlignment = Alignment.CenterStart) {
            if (value.isEmpty()) {
                Text(placeholder, color = c.faint, style = textStyle, maxLines = 1)
            }
            BasicTextField(
                value = value,
                onValueChange = onValueChange,
                singleLine = true,
                textStyle = textStyle.copy(color = c.text),
                cursorBrush = SolidColor(c.accent),
                keyboardOptions = keyboardOptions,
                keyboardActions = keyboardActions,
                modifier = Modifier
                    .fillMaxWidth()
                    .then(if (focusRequester != null) Modifier.focusRequester(focusRequester) else Modifier),
            )
        }
        if (trailing != null) {
            Spacer(Modifier.width(8.dp))
            trailing()
        }
    }
}

@Composable
fun NoxToggle(checked: Boolean, onCheckedChange: (Boolean) -> Unit, modifier: Modifier = Modifier) {
    val c = LocalNox.current
    Switch(
        checked = checked,
        onCheckedChange = onCheckedChange,
        modifier = modifier,
        colors = SwitchDefaults.colors(
            checkedThumbColor = c.accentText,
            checkedTrackColor = c.accent,
            checkedBorderColor = c.accent,
            uncheckedThumbColor = c.muted,
            uncheckedTrackColor = c.fill,
            uncheckedBorderColor = c.borderStrong,
        ),
    )
}

/** Centred dialog card with the same surface, hairline and radius as the rest of the app. */
@Composable
fun NoxDialog(onDismiss: () -> Unit, content: @Composable ColumnScope.() -> Unit) {
    val c = LocalNox.current
    Dialog(
        onDismissRequest = onDismiss,
        properties = DialogProperties(usePlatformDefaultWidth = false),
    ) {
        Box(Modifier.fillMaxWidth().padding(horizontal = 22.dp), contentAlignment = Alignment.Center) {
            Column(
                Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(22.dp))
                    .background(c.panel)
                    .border(1.dp, c.border, RoundedCornerShape(22.dp))
                    .padding(20.dp),
                content = content,
            )
        }
    }
}

/** Quiet empty state used by the library pages. */
@Composable
fun EmptyState(icon: ImageVector, title: String, body: String, modifier: Modifier = Modifier) {
    val c = LocalNox.current
    Column(
        modifier.fillMaxWidth().padding(horizontal = 34.dp, vertical = 56.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Box(
            Modifier.size(58.dp).clip(RoundedCornerShape(18.dp)).background(c.fill),
            contentAlignment = Alignment.Center,
        ) {
            Icon(icon, contentDescription = null, tint = c.muted, modifier = Modifier.size(25.dp))
        }
        Spacer(Modifier.height(18.dp))
        Text(title, style = MaterialTheme.typography.titleLarge, color = c.text, textAlign = TextAlign.Center)
        Spacer(Modifier.height(6.dp))
        Text(body, style = MaterialTheme.typography.bodyMedium, color = c.muted, textAlign = TextAlign.Center)
    }
}

/** Confirmation dialog used before clearing history / downloads. */
@Composable
fun ConfirmDialog(
    title: String,
    body: String,
    confirmLabel: String,
    onConfirm: () -> Unit,
    onDismiss: () -> Unit,
    danger: Boolean = true,
) {
    val c = LocalNox.current
    NoxDialog(onDismiss = onDismiss) {
        Text(title, style = MaterialTheme.typography.titleLarge, color = c.text)
        Spacer(Modifier.height(8.dp))
        Text(body, style = MaterialTheme.typography.bodyMedium, color = c.muted)
        Spacer(Modifier.height(18.dp))
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.End) {
            NoxTextButton("Cancel", onClick = onDismiss, color = c.muted)
            Spacer(Modifier.width(8.dp))
            NoxButton(
                text = confirmLabel,
                onClick = onConfirm,
                color = if (danger) c.danger else null,
                contentColor = if (danger) Color.White else null,
            )
        }
    }
}
