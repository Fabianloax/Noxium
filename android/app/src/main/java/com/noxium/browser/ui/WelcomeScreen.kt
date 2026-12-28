package com.noxium.browser.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Bookmark
import androidx.compose.material.icons.filled.Computer
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.Search
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.noxium.browser.browser.BrowserState

/** First-run welcome, the Android counterpart of Noxium's desktop setup page. */
@Composable
fun WelcomeScreen(state: BrowserState) {
    val c = LocalNox.current
    Column(
        Modifier
            .fillMaxSize()
            .background(c.bg)
            .windowInsetsPadding(WindowInsets.safeDrawing)
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 24.dp)
            .padding(bottom = 22.dp),
    ) {
        Spacer(Modifier.height(14.dp))
        Row(verticalAlignment = Alignment.CenterVertically) {
            NoxOrb(size = 30.dp)
            Spacer(Modifier.width(9.dp))
            Text(
                "Noxium",
                style = MaterialTheme.typography.titleLarge.copy(fontSize = 20.sp),
                color = c.text,
            )
            Spacer(Modifier.weight(1f))
            Row(
                Modifier
                    .clip(CircleShape)
                    .background(c.sidebar)
                    .border(1.dp, c.border, CircleShape)
                    .padding(horizontal = 10.dp, vertical = 5.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Box(Modifier.size(6.dp).clip(CircleShape).background(c.good))
                Spacer(Modifier.width(6.dp))
                Text(
                    "On this device only",
                    style = MaterialTheme.typography.labelMedium.copy(fontSize = 11.sp),
                    color = c.muted,
                )
            }
        }

        Spacer(Modifier.height(34.dp))
        NoxOrb(size = 76.dp)
        Spacer(Modifier.height(22.dp))
        Eyebrow("First run  ·  Noxium")
        Spacer(Modifier.height(8.dp))
        Text(
            "A quieter place to browse.",
            style = MaterialTheme.typography.headlineLarge.copy(fontSize = 30.sp, lineHeight = 36.sp),
            color = c.text,
        )
        Spacer(Modifier.height(12.dp))
        Text(
            "Noxium keeps the chrome light, the page first, and your data on this phone. No account, no sync — everything stays in this app's private storage.",
            style = MaterialTheme.typography.bodyLarge.copy(fontSize = 14.5.sp, lineHeight = 22.sp),
            color = c.muted,
        )

        Spacer(Modifier.height(26.dp))
        Column(verticalArrangement = Arrangement.spacedBy(11.dp)) {
            WelcomePoint(Icons.Filled.Search, "Light by design", "One quiet bar. Nothing between you and the page.")
            WelcomePoint(Icons.Filled.Lock, "Private by default", "No account, no cloud sync. History and bookmarks never leave this device.")
            WelcomePoint(Icons.Filled.Bookmark, "Your library stays yours", "Spaces, pins, tabs, history, bookmarks and downloads live here locally.")
            WelcomePoint(Icons.Filled.Computer, "Same Noxium, made for Android", "The Windows app's palette, fonts and local-only model, rebuilt natively in Compose.")
        }

        Spacer(Modifier.height(24.dp))
        NoxButton(
            text = "Start browsing",
            onClick = { state.completeSetup() },
            modifier = Modifier.fillMaxWidth(),
        )
        Spacer(Modifier.height(14.dp))
        Text(
            "Extensions run in Noxium for Windows. Android System WebView has no extension support, so they are not available on this device — the in-app Extensions page says so plainly.",
            style = MaterialTheme.typography.bodySmall.copy(fontSize = 11.5.sp, lineHeight = 16.sp),
            color = c.faint,
        )
        Spacer(Modifier.height(10.dp))
        Text(
            "Free and local. No account, no telemetry, no credit card.",
            style = MaterialTheme.typography.bodySmall.copy(fontSize = 11.5.sp),
            color = c.faint,
            textAlign = TextAlign.Center,
            modifier = Modifier.fillMaxWidth(),
        )
    }
}

@Composable
private fun WelcomePoint(icon: ImageVector, title: String, body: String) {
    val c = LocalNox.current
    val shape = RoundedCornerShape(18.dp)
    Row(
        Modifier
            .fillMaxWidth()
            .clip(shape)
            .background(c.sidebar)
            .border(1.dp, c.border, shape)
            .padding(13.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(
            Modifier.size(38.dp).clip(RoundedCornerShape(12.dp)).background(c.accentSoft),
            contentAlignment = Alignment.Center,
        ) {
            Icon(icon, contentDescription = null, tint = c.accent, modifier = Modifier.size(19.dp))
        }
        Spacer(Modifier.width(12.dp))
        Column(Modifier.weight(1f)) {
            Text(
                title,
                style = MaterialTheme.typography.titleMedium.copy(fontSize = 14.5.sp, fontWeight = FontWeight.W600),
                color = c.text,
            )
            Spacer(Modifier.height(2.dp))
            Text(
                body,
                style = MaterialTheme.typography.bodyMedium.copy(fontSize = 12.5.sp, lineHeight = 18.sp),
                color = c.muted,
            )
        }
    }
}
