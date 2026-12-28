package com.noxium.browser.ui

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp
import com.noxium.browser.R
import com.noxium.browser.data.Settings

/**
 * Noxium on Android uses the same design tokens as the Windows app (see
 * Noxium src\ThemeManager.cs + Assets\Web\css\base.css): white window, #EDEDED pills,
 * #E9E9E9 hairlines, #1F1F1F ink, cobalt #3551D2 accent, and a restrained neutral dark set.
 */
@Immutable
data class NoxColors(
    val dark: Boolean,
    val bg: Color,
    val sidebar: Color,
    val panel: Color,
    val fill: Color,
    val fillHover: Color,
    val panelHover: Color,
    val panelActive: Color,
    val border: Color,
    val borderStrong: Color,
    val text: Color,
    val muted: Color,
    val faint: Color,
    val accent: Color,
    val accentHover: Color,
    val accentText: Color,
    val accentSoft: Color,
    val danger: Color,
    val good: Color,
    val scrim: Color,
    val textSoft: Color,
)

data class Accent(val id: String, val label: String, val darkHex: String, val lightHex: String)

object NoxPalette {
    val accents: List<Accent> = listOf(
        Accent("cobalt", "Cobalt", "#7087FF", "#3551D2"),
        Accent("iris", "Iris", "#8B95FF", "#4E5BD8"),
        Accent("sage", "Sage", "#5FCB98", "#167C56"),
        Accent("rose", "Rose", "#F27CA5", "#C23A6C"),
        Accent("amber", "Amber", "#E5B34A", "#946400"),
        Accent("sky", "Sky", "#5DB8EC", "#0B6FA6"),
        Accent("violet", "Violet", "#AE8BF5", "#6842C9"),
    )

    fun accent(id: String?): Accent = accents.firstOrNull { it.id == id } ?: accents[0]

    // Letter-tile colours for favicons without an image (white text). Mirrors ThemeManager.TileHex.
    private val tileHex: List<String> = listOf(
        "#4C63D2", "#C25A2A", "#1B8060", "#B8446F", "#96690E", "#1C76A8",
        "#7450C2", "#4A7F3C", "#A4473A", "#3A6BA8", "#8E468C", "#0E7F7E",
    )

    /** FNV-1a hash of the lowercased seed, masked to 31 bits, exactly like Windows `StableHash`. */
    fun stableHash(seed: String): Int {
        var h = -2128831035 // 2166136261 as a signed 32-bit int
        for (c in seed) {
            h = h xor c.code
            h *= 16777619
        }
        return h and 0x7fffffff
    }

    fun tileColor(seed: String?): Color {
        val s = if (seed.isNullOrEmpty()) "?" else seed
        return parseHex(tileHex[stableHash(s.lowercase()) % tileHex.size])
    }

    fun parseHex(hex: String?): Color {
        return try {
            val h = (hex ?: "").trim().removePrefix("#")
            when (h.length) {
                6 -> Color(0xFF000000L or h.toLong(16))
                8 -> Color(h.toLong(16))
                else -> Color(0xFF3551D2)
            }
        } catch (_: Exception) {
            Color(0xFF3551D2)
        }
    }

    private fun lighten(hex: String, amount: Double): String {
        val c = parseHex(hex)
        fun ch(v: Float): Int = (v * 255f + (255f - v * 255f) * amount).toInt().coerceIn(0, 255)
        return "#%02X%02X%02X".format(ch(c.red), ch(c.green), ch(c.blue))
    }

    private fun darken(hex: String, amount: Double): String {
        val c = parseHex(hex)
        fun ch(v: Float): Int = (v * 255f * (1 - amount)).toInt().coerceIn(0, 255)
        return "#%02X%02X%02X".format(ch(c.red), ch(c.green), ch(c.blue))
    }

    fun colors(dark: Boolean, accentId: String?): NoxColors {
        val acc = accent(accentId)
        return if (dark) {
            val accent = parseHex(acc.darkHex)
            NoxColors(
                dark = true,
                bg = Color(0xFF202124),
                sidebar = Color(0xFF202124),
                panel = Color(0xFF292A2D),
                fill = Color(0xFF35363A),
                fillHover = Color(0xFF2E2F33),
                panelHover = Color(0xFF2E2F33),
                panelActive = Color(0xFF3C4043),
                border = Color(0xFF3C4043),
                borderStrong = Color(0xFF4C4F53),
                text = Color(0xFFE8EAED),
                muted = Color(0xFF9AA0A6),
                faint = Color(0xFF80868B),
                accent = accent,
                accentHover = parseHex(lighten(acc.darkHex, 0.14)),
                accentText = Color(0xFF0B1020),
                accentSoft = Color(0xFF2C3563),
                danger = Color(0xFFF28B82),
                good = Color(0xFF81C995),
                scrim = Color(0x99000000),
                textSoft = Color(0x14FFFFFF),
            )
        } else {
            val accent = parseHex(acc.lightHex)
            NoxColors(
                dark = false,
                bg = Color(0xFFFFFFFF),
                sidebar = Color(0xFFF7F7F8),
                panel = Color(0xFFFFFFFF),
                fill = Color(0xFFEDEDED),
                fillHover = Color(0xFFF3F4F6),
                panelHover = Color(0xFFF1F3F4),
                panelActive = Color(0xFFE3E5E8),
                border = Color(0xFFE9E9E9),
                borderStrong = Color(0xFFDADCE0),
                text = Color(0xFF1F1F1F),
                muted = Color(0xFF5F6368),
                faint = Color(0xFF80868B),
                accent = accent,
                accentHover = parseHex(darken(acc.lightHex, 0.12)),
                accentText = Color(0xFFFFFFFF),
                accentSoft = Color(0xFFDEE1FF),
                danger = Color(0xFFD93025),
                good = Color(0xFF188038),
                scrim = Color(0x66000000),
                textSoft = Color(0x0D000000),
            )
        }
    }
}

val LocalNox = staticCompositionLocalOf { NoxPalette.colors(false, "cobalt") }

// Bundled OFL fonts, identical to the desktop app's Assets\Fonts.
val Manrope = FontFamily(
    Font(R.font.manrope_400, FontWeight.W400),
    Font(R.font.manrope_500, FontWeight.W500),
    Font(R.font.manrope_600, FontWeight.W600),
    Font(R.font.manrope_700, FontWeight.W700),
)

val SpaceGrotesk = FontFamily(
    Font(R.font.spacegrotesk_400, FontWeight.W400),
    Font(R.font.spacegrotesk_500, FontWeight.W500),
    Font(R.font.spacegrotesk_600, FontWeight.W600),
    Font(R.font.spacegrotesk_700, FontWeight.W700),
)

val JetBrainsMono = FontFamily(
    Font(R.font.jetbrainsmono_500, FontWeight.W500),
    Font(R.font.jetbrainsmono_700, FontWeight.W700),
)

private val NoxTypography = Typography(
    displayLarge = TextStyle(fontFamily = SpaceGrotesk, fontWeight = FontWeight.W600, fontSize = 57.sp, lineHeight = 64.sp),
    headlineLarge = TextStyle(fontFamily = SpaceGrotesk, fontWeight = FontWeight.W600, fontSize = 28.sp, lineHeight = 34.sp, letterSpacing = (-0.4).sp),
    headlineMedium = TextStyle(fontFamily = SpaceGrotesk, fontWeight = FontWeight.W600, fontSize = 24.sp, lineHeight = 30.sp, letterSpacing = (-0.3).sp),
    headlineSmall = TextStyle(fontFamily = SpaceGrotesk, fontWeight = FontWeight.W600, fontSize = 20.sp, lineHeight = 26.sp),
    titleLarge = TextStyle(fontFamily = SpaceGrotesk, fontWeight = FontWeight.W600, fontSize = 18.sp, lineHeight = 24.sp),
    titleMedium = TextStyle(fontFamily = SpaceGrotesk, fontWeight = FontWeight.W600, fontSize = 15.sp, lineHeight = 20.sp),
    titleSmall = TextStyle(fontFamily = SpaceGrotesk, fontWeight = FontWeight.W600, fontSize = 13.sp, lineHeight = 18.sp),
    bodyLarge = TextStyle(fontFamily = Manrope, fontWeight = FontWeight.W400, fontSize = 15.sp, lineHeight = 22.sp),
    bodyMedium = TextStyle(fontFamily = Manrope, fontWeight = FontWeight.W400, fontSize = 13.5.sp, lineHeight = 20.sp),
    bodySmall = TextStyle(fontFamily = Manrope, fontWeight = FontWeight.W400, fontSize = 12.sp, lineHeight = 17.sp),
    labelLarge = TextStyle(fontFamily = Manrope, fontWeight = FontWeight.W600, fontSize = 13.sp, lineHeight = 18.sp),
    labelMedium = TextStyle(fontFamily = Manrope, fontWeight = FontWeight.W600, fontSize = 12.sp, lineHeight = 16.sp),
    labelSmall = TextStyle(fontFamily = JetBrainsMono, fontWeight = FontWeight.W500, fontSize = 10.5.sp, lineHeight = 14.sp, letterSpacing = 1.2.sp),
)

@Composable
fun NoxiumTheme(settings: Settings, content: @Composable () -> Unit) {
    val systemDark = isSystemInDarkTheme()
    val dark = when (settings.theme) {
        "dark" -> true
        "light" -> false
        else -> systemDark
    }
    val colors = NoxPalette.colors(dark, settings.accent)
    val scheme = if (dark) {
        darkColorScheme(
            primary = colors.accent,
            onPrimary = colors.accentText,
            background = colors.bg,
            onBackground = colors.text,
            surface = colors.panel,
            onSurface = colors.text,
            surfaceVariant = colors.fill,
            onSurfaceVariant = colors.muted,
            outline = colors.borderStrong,
            error = colors.danger,
        )
    } else {
        lightColorScheme(
            primary = colors.accent,
            onPrimary = colors.accentText,
            background = colors.bg,
            onBackground = colors.text,
            surface = colors.panel,
            onSurface = colors.text,
            surfaceVariant = colors.fill,
            onSurfaceVariant = colors.muted,
            outline = colors.borderStrong,
            error = colors.danger,
        )
    }
    CompositionLocalProvider(LocalNox provides colors) {
        MaterialTheme(colorScheme = scheme, typography = NoxTypography, content = content)
    }
}
