package com.noxium.browser.core

import java.text.DateFormat
import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale

/** Small formatting helpers shared by the clock new-tab, library pages and the omnibox. */
object Format {
    /** Matches Noxium's `DownloadItem.FormatBytes`: B, KB with one decimal, MB with one decimal, GB with two. */
    fun formatBytes(bytes: Long): String {
        if (bytes < 0) return "0 B"
        if (bytes < 1024) return "$bytes B"
        val kb = bytes / 1024.0
        if (kb < 1024) return "${oneDecimal(kb)} KB"
        val mb = kb / 1024.0
        if (mb < 1024) return "${oneDecimal(mb)} MB"
        return "${twoDecimals(mb / 1024.0)} GB"
    }

    private fun oneDecimal(v: Double): String {
        val r = Math.round(v * 10.0) / 10.0
        return if (r == Math.floor(r)) r.toLong().toString() else String.format(Locale.US, "%.1f", r)
    }

    private fun twoDecimals(v: Double): String {
        val r = Math.round(v * 100.0) / 100.0
        return if (r == Math.floor(r)) r.toLong().toString() else String.format(Locale.US, "%.2f", r).trimEnd('0').trimEnd('.')
    }

    /** The New Tab day bar: share of the day elapsed, clamped to 0.6–100 % exactly like newtab.js. */
    fun dayProgressPercent(hour24: Int, minute: Int, second: Int): Float {
        val mins = hour24 * 60f + minute + second / 60f
        return (mins / 1440f * 100f).coerceIn(0.6f, 100f)
    }

    fun greeting(hour24: Int): String = when {
        hour24 in 5..11 -> "Good morning"
        hour24 in 12..16 -> "Good afternoon"
        hour24 in 17..21 -> "Good evening"
        else -> "Good night"
    }

    fun dateLine(now: Calendar = Calendar.getInstance(), locale: Locale = Locale.getDefault()): String =
        SimpleDateFormat("EEEE, MMMM d", locale).format(now.time)

    fun clockTime(millis: Long, locale: Locale = Locale.getDefault()): String =
        DateFormat.getTimeInstance(DateFormat.SHORT, locale).format(Date(millis))

    fun sameDay(a: Calendar, b: Calendar): Boolean =
        a.get(Calendar.YEAR) == b.get(Calendar.YEAR) &&
            a.get(Calendar.DAY_OF_YEAR) == b.get(Calendar.DAY_OF_YEAR)

    /** Library rows, ported from `fmtWhen` in common.js: just now / N min ago / time today / Yesterday / date. */
    fun whenLabel(millis: Long, nowMillis: Long = System.currentTimeMillis(), locale: Locale = Locale.getDefault()): String {
        val diff = (nowMillis - millis) / 1000
        if (diff < 60) return "just now"
        if (diff < 3600) return "${diff / 60} min ago"
        val d = Calendar.getInstance().apply { timeInMillis = millis }
        val now = Calendar.getInstance().apply { timeInMillis = nowMillis }
        if (sameDay(d, now)) return DateFormat.getTimeInstance(DateFormat.SHORT, locale).format(Date(millis))
        val yest = (now.clone() as Calendar).apply { add(Calendar.DAY_OF_YEAR, -1) }
        if (sameDay(d, yest)) return "Yesterday"
        val pattern = if (d.get(Calendar.YEAR) == now.get(Calendar.YEAR)) "MMM d" else "MMM d, yyyy"
        return SimpleDateFormat(pattern, locale).format(Date(millis))
    }

    /** Day group headers for history, ported from `dayLabel` in common.js. */
    fun dayLabel(millis: Long, nowMillis: Long = System.currentTimeMillis(), locale: Locale = Locale.getDefault()): String {
        val d = Calendar.getInstance().apply { timeInMillis = millis }
        val now = Calendar.getInstance().apply { timeInMillis = nowMillis }
        if (sameDay(d, now)) return "Today"
        val yest = (now.clone() as Calendar).apply { add(Calendar.DAY_OF_YEAR, -1) }
        if (sameDay(d, yest)) return "Yesterday"
        val pattern = if (d.get(Calendar.YEAR) == now.get(Calendar.YEAR)) "EEEE, MMMM d" else "EEEE, MMMM d, yyyy"
        return SimpleDateFormat(pattern, locale).format(Date(millis))
    }

    /** Omnibox history badge: "just now", "5m", "2h", "Yesterday", or a short date. */
    fun relativeBadge(millis: Long, nowMillis: Long = System.currentTimeMillis(), locale: Locale = Locale.getDefault()): String {
        val diff = nowMillis - millis
        if (diff < 60_000) return "now"
        if (diff < 3_600_000) return "${diff / 60_000}m"
        if (diff < 86_400_000) return "${diff / 3_600_000}h"
        if (diff < 172_800_000) return "Yesterday"
        return SimpleDateFormat("MMM d", locale).format(Date(millis))
    }

    /** Makes a DownloadManager-safe file name: no path separators, reserved characters or control chars. */
    fun sanitizeFileName(name: String): String {
        val bad = setOf('/', '\\', ':', '*', '?', '"', '<', '>', '|')
        val cleaned = buildString {
            for (ch in name.trim()) append(if (ch.code < 0x20 || ch in bad) '_' else ch)
        }.trim().trimEnd('.', ' ').take(120)
        return cleaned.ifEmpty { "download" }
    }

    /** File size text for a download row. */
    fun downloadStatus(state: String, received: Long, total: Long): String = when (state) {
        "completed" -> formatBytes(if (received == 0L) total else received)
        "inprogress" -> if (total > 0) "${formatBytes(received)} of ${formatBytes(total)}" else formatBytes(received)
        "paused" -> "Paused"
        "failed" -> "Failed"
        "cancelled" -> "Cancelled"
        else -> formatBytes(received)
    }
}
