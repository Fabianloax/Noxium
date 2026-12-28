package com.noxium.browser.core

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.util.Calendar
import java.util.Locale

class FormatTest {
    @Test
    fun formatBytesMatchesDesktopUnits() {
        assertEquals("0 B", Format.formatBytes(0))
        assertEquals("0 B", Format.formatBytes(-5))
        assertEquals("512 B", Format.formatBytes(512))
        assertEquals("1023 B", Format.formatBytes(1023))
        assertEquals("1 KB", Format.formatBytes(1024))
        assertEquals("1.5 KB", Format.formatBytes(1536))
        assertEquals("1 MB", Format.formatBytes(1048576))
        assertEquals("488.3 KB", Format.formatBytes(500_000))
        assertEquals("5 GB", Format.formatBytes(5L * 1024 * 1024 * 1024))
        assertEquals("1.5 GB", Format.formatBytes(1610612736))
    }

    @Test
    fun dayProgressIsClampedAndHalfAtNoon() {
        assertEquals(0.6f, Format.dayProgressPercent(0, 0, 0), 0.0001f)
        assertEquals(50f, Format.dayProgressPercent(12, 0, 0), 0.0001f)
        assertEquals(25f, Format.dayProgressPercent(6, 0, 0), 0.0001f)
        val late = Format.dayProgressPercent(23, 59, 59)
        assertTrue(late > 99.9f && late <= 100f)
    }

    @Test
    fun greetingFollowsTheClock() {
        assertEquals("Good night", Format.greeting(3))
        assertEquals("Good morning", Format.greeting(5))
        assertEquals("Good morning", Format.greeting(11))
        assertEquals("Good afternoon", Format.greeting(12))
        assertEquals("Good afternoon", Format.greeting(16))
        assertEquals("Good evening", Format.greeting(17))
        assertEquals("Good evening", Format.greeting(21))
        assertEquals("Good night", Format.greeting(22))
        assertEquals("Good night", Format.greeting(0))
    }

    @Test
    fun sanitizeFileNameRemovesUnsafeCharacters() {
        assertEquals("invoice_2026_.pdf", Format.sanitizeFileName("invoice:2026?.pdf"))
        assertEquals("a_b_c.txt", Format.sanitizeFileName("a/b\\c.txt"))
        assertEquals("download", Format.sanitizeFileName(""))
        assertEquals("download", Format.sanitizeFileName("   "))
        assertEquals("download", Format.sanitizeFileName("..."))
        assertEquals("a_b", Format.sanitizeFileName("a\u0001b"))
        assertEquals("name", Format.sanitizeFileName("name . . "))
        assertEquals(120, Format.sanitizeFileName("x".repeat(400)).length)
        assertEquals("normal-file_v2.tar.gz", Format.sanitizeFileName("normal-file_v2.tar.gz"))
    }

    @Test
    fun relativeBadgeCoversTheCommonRanges() {
        val now = millisAt(2026, Calendar.DECEMBER, 22, 12, 0)
        assertEquals("now", Format.relativeBadge(now - 30_000, now, Locale.US))
        assertEquals("5m", Format.relativeBadge(now - 5 * 60_000, now, Locale.US))
        assertEquals("2h", Format.relativeBadge(now - 2 * 3_600_000, now, Locale.US))
        assertEquals("Yesterday", Format.relativeBadge(now - 30 * 3_600_000, now, Locale.US))
        assertEquals("Dec 17", Format.relativeBadge(now - 5 * 86_400_000L, now, Locale.US))
    }

    @Test
    fun whenLabelAndDayLabelUseCalendarDays() {
        val now = millisAt(2026, Calendar.DECEMBER, 22, 12, 0)
        val earlierToday = millisAt(2026, Calendar.DECEMBER, 22, 9, 15)
        val yesterday = millisAt(2026, Calendar.DECEMBER, 21, 20, 0)
        val older = millisAt(2026, Calendar.DECEMBER, 10, 8, 0)

        assertEquals("just now", Format.whenLabel(now - 10_000, now, Locale.US))
        assertEquals("5 min ago", Format.whenLabel(now - 5 * 60_000, now, Locale.US))
        assertEquals("Yesterday", Format.whenLabel(yesterday, now, Locale.US))
        assertEquals("Dec 10", Format.whenLabel(older, now, Locale.US))

        assertEquals("Today", Format.dayLabel(earlierToday, now, Locale.US))
        assertEquals("Yesterday", Format.dayLabel(yesterday, now, Locale.US))
        assertEquals("Thursday, December 10", Format.dayLabel(older, now, Locale.US))
    }

    @Test
    fun dateLineAndDownloadStatus() {
        val now = Calendar.getInstance(Locale.US).apply {
            set(2026, Calendar.DECEMBER, 22, 9, 0, 0)
            set(Calendar.MILLISECOND, 0)
        }
        assertEquals("Tuesday, December 22", Format.dateLine(now, Locale.US))
        assertEquals("2 MB of 10 MB", Format.downloadStatus("inprogress", 2_097_152, 10_485_760))
        assertEquals("3 MB", Format.downloadStatus("inprogress", 3 * 1048576L, -1))
        assertEquals("4 MB", Format.downloadStatus("completed", 0, 4 * 1048576L))
        assertEquals("Paused", Format.downloadStatus("paused", 1, 2))
        assertEquals("Failed", Format.downloadStatus("failed", 0, 0))
    }

    private fun millisAt(year: Int, month: Int, day: Int, hour: Int, minute: Int): Long =
        Calendar.getInstance(Locale.US).apply {
            set(year, month, day, hour, minute, 0)
            set(Calendar.MILLISECOND, 0)
        }.timeInMillis
}
