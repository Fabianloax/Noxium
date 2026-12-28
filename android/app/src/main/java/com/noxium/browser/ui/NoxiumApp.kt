package com.noxium.browser.ui

import android.app.Activity
import android.widget.FrameLayout
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.automirrored.filled.ArrowForward
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.ArrowDropDown
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Star
import androidx.compose.material.icons.filled.StarBorder
import androidx.compose.material.icons.filled.WifiOff
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.SideEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import com.noxium.browser.browser.BrowserState
import com.noxium.browser.browser.Overlay
import com.noxium.browser.core.UrlResolver

/** Root composable: theme, system-bar icon tones, first-run welcome, and the browser chrome. */
@Composable
fun NoxiumApp(state: BrowserState) {
    state.revision
    NoxiumTheme(state.settings) {
        val c = LocalNox.current
        val view = LocalView.current
        SideEffect {
            val window = (view.context as? Activity)?.window
            if (window != null) {
                val controller = WindowCompat.getInsetsController(window, view)
                controller.isAppearanceLightStatusBars = !c.dark
                controller.isAppearanceLightNavigationBars = !c.dark
            }
        }
        LaunchedEffect(c.dark) {
            state.onThemeUpdated()
        }
        Box(Modifier.fillMaxSize().background(c.bg)) {
            if (state.store.shouldShowWelcome) {
                WelcomeScreen(state)
            } else {
                BrowserChrome(state)
            }
        }
    }
}

@Composable
private fun BrowserChrome(state: BrowserState) {
    val c = LocalNox.current
    val tab = state.currentTab()
    val internal = tab != null && UrlResolver.isInternal(tab.url)
    val canBack = state.overlay != Overlay.None || internal || state.canGoBackInTab()
    BackHandler(enabled = canBack) { state.handleBack() }

    Box(Modifier.fillMaxSize().background(c.bg)) {
        Column(
            Modifier
                .fillMaxSize()
                .windowInsetsPadding(WindowInsets.safeDrawing),
        ) {
            TopBar(state)
            Box(Modifier.weight(1f).fillMaxWidth().background(c.bg)) {
                when {
                    tab == null -> {}
                    tab.url.isEmpty() -> NewTabScreen(state)
                    internal -> InternalScreen(UrlResolver.internalSection(tab.url) ?: "history", state)
                    else -> WebContent(state)
                }
            }
            BottomBar(state)
        }
        when (state.overlay) {
            Overlay.None -> {}
            Overlay.Omnibox -> OmniboxOverlay(state)
            Overlay.Tabs -> TabsOverlay(state)
            Overlay.Spaces -> SpacesOverlay(state)
            Overlay.Menu -> MenuOverlay(state)
        }
    }
}

@Composable
private fun TopBar(state: BrowserState) {
    val c = LocalNox.current
    val space = state.activeSpace
    val col = NoxPalette.parseHex(space.color)
    val chipShape = RoundedCornerShape(12.dp)
    Row(
        Modifier.fillMaxWidth().height(48.dp).padding(start = 8.dp, end = 4.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Row(
            Modifier
                .height(36.dp)
                .clip(chipShape)
                .background(c.sidebar)
                .border(1.dp, c.border, chipShape)
                .clickable { state.overlay = Overlay.Spaces }
                .padding(start = 5.dp, end = 6.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Box(
                Modifier.size(24.dp).clip(RoundedCornerShape(8.dp)).background(col),
                contentAlignment = Alignment.Center,
            ) {
                Text(
                    space.letter,
                    color = Color.White,
                    fontFamily = SpaceGrotesk,
                    fontWeight = FontWeight.W600,
                    fontSize = 12.sp,
                )
            }
            Spacer(Modifier.width(8.dp))
            Text(
                space.name,
                style = MaterialTheme.typography.titleMedium.copy(fontSize = 14.5.sp),
                color = c.text,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
                modifier = Modifier.widthIn(max = 150.dp),
            )
            Icon(
                Icons.Filled.ArrowDropDown,
                contentDescription = "Switch space",
                tint = c.muted,
                modifier = Modifier.size(20.dp),
            )
        }
        Spacer(Modifier.weight(1f))
        NoxIconBtn(
            Icons.Filled.MoreVert,
            "Menu",
            onClick = { state.overlay = Overlay.Menu },
            tint = c.text,
        )
        NoxIconBtn(
            Icons.Filled.Add,
            "New tab",
            onClick = { state.newTab() },
            tint = c.text,
        )
    }
}

@Composable
private fun BottomBar(state: BrowserState) {
    val c = LocalNox.current
    val tab = state.currentTab()
    val internal = tab != null && UrlResolver.isInternal(tab.url)
    val pillShape = RoundedCornerShape(20.dp)
    Column(Modifier.fillMaxWidth().background(c.bg)) {
        Hairline()
        Row(
            Modifier.fillMaxWidth().height(56.dp).padding(horizontal = 4.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            NoxIconBtn(
                Icons.AutoMirrored.Filled.ArrowBack,
                "Back",
                onClick = { state.onBackPressed() },
                enabled = state.canGoBackInTab(),
                tint = c.text,
                size = 38.dp,
                iconSize = 21.dp,
            )
            NoxIconBtn(
                Icons.AutoMirrored.Filled.ArrowForward,
                "Forward",
                onClick = { state.goForward() },
                enabled = state.canGoForward,
                tint = c.text,
                size = 38.dp,
                iconSize = 21.dp,
            )
            Row(
                Modifier
                    .weight(1f)
                    .height(40.dp)
                    .clip(pillShape)
                    .background(c.fill)
                    .clickable { state.overlay = Overlay.Omnibox }
                    .padding(start = 8.dp, end = 2.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                if (tab != null) FavTile(tabSeed(tab), tabLetter(tab), size = 24.dp)
                Spacer(Modifier.width(8.dp))
                val label = when {
                    tab == null || tab.url.isEmpty() -> "Search or type a URL"
                    internal -> state.sectionTitle(UrlResolver.internalSection(tab.url) ?: "")
                    else -> UrlResolver.prettyHost(tab.url).ifBlank { tab.url }
                }
                Text(
                    label,
                    style = MaterialTheme.typography.labelLarge.copy(fontSize = 13.5.sp, fontWeight = FontWeight.W600),
                    color = if (tab == null || tab.url.isEmpty()) c.muted else c.text,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f),
                )
                if (tab != null && UrlResolver.isHttp(tab.url)) {
                    if (state.loading) {
                        NoxIconBtn(
                            Icons.Filled.Close,
                            "Stop loading",
                            onClick = { state.stopLoading() },
                            tint = c.muted,
                            size = 30.dp,
                            iconSize = 16.dp,
                        )
                    } else {
                        NoxIconBtn(
                            if (state.isBookmarked) Icons.Filled.Star else Icons.Filled.StarBorder,
                            if (state.isBookmarked) "Remove bookmark" else "Bookmark",
                            onClick = { state.toggleBookmark() },
                            tint = if (state.isBookmarked) c.accent else c.muted,
                            size = 30.dp,
                            iconSize = 18.dp,
                        )
                    }
                }
            }
            Spacer(Modifier.width(4.dp))
            val count = state.activeSpace.tabs.size
            Box(
                Modifier
                    .size(40.dp)
                    .clip(CircleShape)
                    .clickable(onClickLabel = "Show tabs") { state.overlay = Overlay.Tabs },
                contentAlignment = Alignment.Center,
            ) {
                Box(
                    Modifier.size(22.dp).border(1.8.dp, c.text, RoundedCornerShape(6.dp)),
                    contentAlignment = Alignment.Center,
                ) {
                    Text(
                        count.toString(),
                        color = c.text,
                        fontFamily = SpaceGrotesk,
                        fontWeight = FontWeight.W700,
                        fontSize = 10.5.sp,
                    )
                }
            }
        }
    }
}

@Composable
private fun WebContent(state: BrowserState) {
    val c = LocalNox.current
    val ctx = LocalContext.current
    val host = remember { FrameLayout(ctx) }
    DisposableEffect(host) {
        host.setBackgroundColor(state.webBackground())
        state.attachHost(host)
        onDispose { state.onHostDisposed(host) }
    }

    Box(Modifier.fillMaxSize().background(if (c.dark) Color(0xFF202124) else Color(0xFFFFFFFF))) {
        AndroidView(
            factory = { host },
            modifier = Modifier.fillMaxSize(),
            update = { it.setBackgroundColor(state.webBackground()) },
        )
        if (state.loading) {
            LinearProgressIndicator(
                progress = { state.progress.coerceIn(0, 100) / 100f },
                modifier = Modifier.fillMaxWidth().height(2.5.dp).align(Alignment.TopCenter),
                color = c.accent,
                trackColor = Color.Transparent,
            )
        }
        val err = state.pageError
        if (err != null) {
            Box(Modifier.fillMaxSize().background(c.bg), contentAlignment = Alignment.Center) {
                Column(
                    Modifier.fillMaxWidth().padding(horizontal = 30.dp),
                    horizontalAlignment = Alignment.CenterHorizontally,
                ) {
                    Box(
                        Modifier.size(62.dp).clip(RoundedCornerShape(19.dp)).background(c.fill),
                        contentAlignment = Alignment.Center,
                    ) {
                        Icon(Icons.Filled.WifiOff, contentDescription = null, tint = c.muted, modifier = Modifier.size(27.dp))
                    }
                    Spacer(Modifier.height(18.dp))
                    Text(
                        "This page couldn't load",
                        style = MaterialTheme.typography.titleLarge,
                        color = c.text,
                        textAlign = TextAlign.Center,
                    )
                    Spacer(Modifier.height(6.dp))
                    val hostName = UrlResolver.prettyHost(err.url).ifBlank { err.url }
                    Text(
                        "${err.description}\n$hostName",
                        style = MaterialTheme.typography.bodyMedium,
                        color = c.muted,
                        textAlign = TextAlign.Center,
                    )
                    Spacer(Modifier.height(20.dp))
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        NoxButton("Try again", onClick = { state.reload() }, icon = Icons.Filled.Refresh)
                        NoxButton("New tab", onClick = { state.navigateUrl("") }, filled = false)
                    }
                }
            }
        }
    }
}
