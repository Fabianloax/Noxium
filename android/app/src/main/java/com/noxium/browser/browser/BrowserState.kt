package com.noxium.browser.browser

import android.annotation.SuppressLint
import android.app.Activity
import android.app.DownloadManager
import android.content.ActivityNotFoundException
import android.content.Intent
import android.content.res.Configuration
import android.graphics.Bitmap
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.os.Handler
import android.os.Looper
import android.view.ViewGroup
import android.webkit.CookieManager
import android.webkit.RenderProcessGoneDetail
import android.webkit.URLUtil
import android.webkit.ValueCallback
import android.webkit.WebChromeClient
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.FrameLayout
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.result.ActivityResultLauncher
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.FileProvider
import com.noxium.browser.core.Format
import com.noxium.browser.core.UrlResolver
import com.noxium.browser.data.DownloadRecord
import com.noxium.browser.data.Pin
import com.noxium.browser.data.Settings
import com.noxium.browser.data.Space
import com.noxium.browser.data.Store
import com.noxium.browser.data.Tab
import java.io.File

/** Full-screen layers that can sit on top of the browser chrome. */
sealed interface Overlay {
    data object None : Overlay
    data object Omnibox : Overlay
    data object Tabs : Overlay
    data object Spaces : Overlay
    data object Menu : Overlay
}

/** A main-frame load failure, shown as Noxium's own quiet card instead of the raw WebView error. */
data class PageError(val url: String, val code: Int, val description: String)

/**
 * Single state holder for the Android browser: persisted model (Store) + the WebView pool +
 * Compose-observable hot state. Created by MainActivity (it survives configuration changes
 * because the Activity declares configChanges).
 *
 * Tabs only get a WebView when they are first shown, so a restored session with many tabs stays
 * light: the active tab loads at launch, every other tab loads the moment you switch to it.
 */
class BrowserState(private val activity: ComponentActivity) {
    val store = Store(activity)
    val settings: Settings get() = store.settings

    // ───────────────────────── Compose-observable state ─────────────────────────

    /** Bumped whenever the persisted model (tabs, spaces, pins, settings, lists) changes. */
    var revision by mutableIntStateOf(0)
        private set

    var activeSpaceId by mutableStateOf("")
        private set
    var activeTabId by mutableStateOf("")
        private set

    var overlay by mutableStateOf<Overlay>(Overlay.None)

    var currentUrl by mutableStateOf("")
        private set
    var currentTitle by mutableStateOf("New Tab")
        private set
    var loading by mutableStateOf(false)
        private set
    var progress by mutableIntStateOf(100)
        private set
    var canGoBack by mutableStateOf(false)
        private set
    var canGoForward by mutableStateOf(false)
        private set
    var pageError by mutableStateOf<PageError?>(null)
        private set
    var isBookmarked by mutableStateOf(false)
        private set

    // ───────────────────────── runtime plumbing ─────────────────────────

    private class Runtime(val wv: WebView) {
        var loadedUrl: String? = null
        var loading: Boolean = false
        var progress: Int = 100
        var error: PageError? = null

        /** True while the tab shows a local page; the hidden WebView's callbacks are ignored. */
        var suspended: Boolean = false
    }

    private val main = Handler(Looper.getMainLooper())
    private val runtimes = HashMap<String, Runtime>()
    private val webViews = HashMap<String, WebView>()
    private val internalReturn = HashMap<String, String>()
    private val icons = HashMap<String, Bitmap>()
    private var host: FrameLayout? = null

    private val saveHistoryRunnable = Runnable { store.saveHistory() }

    private val mobileUa: String by lazy { WebSettings.getDefaultUserAgent(activity) }
    private val desktopUa: String by lazy {
        val major = Regex("Chrome/(\\d+)").find(mobileUa)?.groupValues?.getOrNull(1) ?: "131"
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/$major.0.0.0 Safari/537.36"
    }

    private var filePathCallback: ValueCallback<Array<Uri>>? = null
    private val chooserLauncher: ActivityResultLauncher<Intent> =
        activity.registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { result ->
            val cb = filePathCallback
            filePathCallback = null
            if (result.resultCode == Activity.RESULT_OK) {
                cb?.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(result.resultCode, result.data))
            } else {
                cb?.onReceiveValue(null)
            }
        }

    init {
        val sp = store.activeSpace()
        store.state.activeSpaceId = sp.id
        activeSpaceId = sp.id

        // Session restore off: start every space with one clean New Tab instead of old tabs.
        if (!settings.restoreSession) {
            for (s in store.state.spaces) {
                val t = Tab()
                s.tabs.clear()
                s.tabs.add(t)
                s.activeTabId = t.id
            }
            store.saveState()
        }

        val tab = activeTabOf(sp)
        activeTabId = tab.id
        syncFromTab(tab)
    }

    // ───────────────────────── model helpers ─────────────────────────

    val activeSpace: Space get() = store.activeSpace()

    fun currentTab(): Tab? {
        val sp = store.activeSpace()
        return sp.tabs.firstOrNull { it.id == activeTabId } ?: sp.tabs.firstOrNull()
    }

    private fun activeTabOf(sp: Space): Tab {
        val found = sp.tabs.firstOrNull { it.id == sp.activeTabId }
        if (found != null) return found
        val first = sp.tabs.firstOrNull() ?: Tab().also { sp.tabs.add(it) }
        sp.activeTabId = first.id
        return first
    }

    private fun findTab(id: String): Tab? {
        for (sp in store.state.spaces) for (t in sp.tabs) if (t.id == id) return t
        return null
    }

    private fun findSpaceOfTab(id: String): Space? =
        store.state.spaces.firstOrNull { sp -> sp.tabs.any { it.id == id } }

    fun iconFor(tabId: String): Bitmap? = icons[tabId]

    fun sectionTitle(section: String): String = when (section) {
        "history" -> "History"
        "bookmarks" -> "Bookmarks"
        "downloads" -> "Downloads"
        "extensions" -> "Extensions"
        "settings" -> "Settings"
        "welcome" -> "Welcome"
        else -> "Noxium"
    }

    fun titleFor(url: String): String = when {
        url.isEmpty() -> "New Tab"
        UrlResolver.isInternal(url) -> (UrlResolver.internalSection(url) ?: "history").let { sectionTitle(it) + " — Noxium" }
        else -> UrlResolver.prettyHost(url).ifBlank { url }
    }

    private fun bump() {
        revision++
    }

    private fun persist() {
        store.saveState()
    }

    // ───────────────────────── theme helpers ─────────────────────────

    fun resolveDark(): Boolean = when (settings.theme) {
        "dark" -> true
        "light" -> false
        else -> (activity.resources.configuration.uiMode and Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES
    }

    fun webBackground(): Int = if (resolveDark()) 0xFF202124.toInt() else 0xFFFFFFFF.toInt()

    /** Call after the theme changes so existing WebViews paint their flash-of-load colour to match. */
    fun onThemeUpdated() {
        val bg = webBackground()
        for (wv in webViews.values) wv.setBackgroundColor(bg)
        bump()
    }

    // ───────────────────────── spaces & tabs ─────────────────────────

    fun selectSpace(id: String) {
        val sp = store.space(id) ?: return
        store.state.activeSpaceId = sp.id
        activeSpaceId = sp.id
        val tab = activeTabOf(sp)
        activeTabId = tab.id
        overlay = Overlay.None
        persist()
        syncFromTab(tab)
        bindActiveWebView()
        bump()
    }

    fun selectTab(tabId: String) {
        val sp = store.activeSpace()
        if (sp.tabs.none { it.id == tabId }) return
        sp.activeTabId = tabId
        activeTabId = tabId
        overlay = Overlay.None
        persist()
        val tab = activeTabOf(sp)
        syncFromTab(tab)
        bindActiveWebView()
        bump()
    }

    fun newTab(raw: String = "", select: Boolean = true, spaceId: String? = null): Tab {
        val sp = if (spaceId != null) store.space(spaceId) ?: store.activeSpace() else store.activeSpace()
        val resolved = if (raw.isBlank()) "" else UrlResolver.resolve(raw, settings.searchEngine)
        val tab = Tab(url = resolved, title = titleFor(resolved))
        sp.tabs.add(tab)
        if (select) {
            sp.activeTabId = tab.id
            if (sp.id == store.state.activeSpaceId) {
                activeTabId = tab.id
                overlay = Overlay.None
                syncFromTab(tab)
                bindActiveWebView()
            }
        }
        persist()
        bump()
        return tab
    }

    fun closeTab(tabId: String) {
        val sp = store.activeSpace()
        val idx = sp.tabs.indexOfFirst { it.id == tabId }
        if (idx < 0) return
        val wasActive = tabId == activeTabId
        destroyWebView(tabId)
        icons.remove(tabId)
        internalReturn.remove(tabId)
        sp.tabs.removeAt(idx)
        if (sp.tabs.isEmpty()) {
            val t = Tab()
            sp.tabs.add(t)
            sp.activeTabId = t.id
        } else if (sp.activeTabId == tabId) {
            sp.activeTabId = sp.tabs[idx.coerceAtMost(sp.tabs.size - 1)].id
        }
        if (wasActive) {
            val next = activeTabOf(sp)
            activeTabId = next.id
            syncFromTab(next)
            bindActiveWebView()
        }
        persist()
        bump()
    }

    fun addSpace(name: String, color: String) {
        val sp = Space(name = name.trim().ifEmpty { "Space" }, color = color)
        val tab = Tab()
        sp.tabs.add(tab)
        sp.activeTabId = tab.id
        store.addSpace(sp)
        persist()
        selectSpace(sp.id)
    }

    fun updateSpace(id: String, name: String, color: String) {
        val sp = store.space(id) ?: return
        sp.name = name.trim().ifEmpty { sp.name }
        sp.color = color
        persist()
        bump()
    }

    fun deleteSpace(id: String) {
        if (store.state.spaces.size <= 1) return
        val sp = store.space(id) ?: return
        for (t in sp.tabs) {
            destroyWebView(t.id)
            icons.remove(t.id)
        }
        store.removeSpace(id)
        val active = store.activeSpace()
        store.state.activeSpaceId = active.id
        activeSpaceId = active.id
        val tab = activeTabOf(active)
        activeTabId = tab.id
        overlay = Overlay.None
        persist()
        syncFromTab(tab)
        bindActiveWebView()
        bump()
    }

    // ───────────────────────── navigation ─────────────────────────

    fun navigate(raw: String, tabId: String? = null) {
        navigateUrl(UrlResolver.resolve(raw, settings.searchEngine), tabId)
    }

    fun navigateUrl(url: String, tabId: String? = null) {
        val sp = store.activeSpace()
        val tab = if (tabId != null) sp.tabs.firstOrNull { it.id == tabId } else activeTabOf(sp)
        if (tab == null) return

        // New tab (the clock page)
        if (url.isEmpty()) {
            internalReturn.remove(tab.id)
            tab.url = ""
            tab.title = "New Tab"
            destroyWebView(tab.id)
            if (tab.id == activeTabId) {
                overlay = Overlay.None
                syncFromTab(tab)
                bindActiveWebView()
            }
            persist()
            bump()
            return
        }

        // Local Noxium pages render natively in Compose; any web page in this tab is remembered
        // so Back can return to it, and the hidden WebView stops reporting into the model.
        if (UrlResolver.isInternal(url)) {
            val prev = tab.url
            if (UrlResolver.isHttp(prev)) internalReturn[tab.id] = prev
            if (prev.isEmpty()) internalReturn.remove(tab.id)
            runtimes[tab.id]?.let {
                it.suspended = true
                it.loading = false
                it.progress = 100
                it.error = null
            }
            val sec = UrlResolver.internalSection(url) ?: "history"
            tab.url = UrlResolver.internalUrl(sec)
            tab.title = titleFor(tab.url)
            if (tab.id == activeTabId) {
                overlay = Overlay.None
                syncFromTab(tab)
                bindActiveWebView()
            }
            persist()
            bump()
            return
        }

        // Web pages
        if (UrlResolver.isHttp(url)) {
            internalReturn.remove(tab.id)
            tab.url = url
            if (tab.title.isBlank() || tab.title == "New Tab") tab.title = UrlResolver.prettyHost(url).ifBlank { url }
            if (tab.id == activeTabId) {
                overlay = Overlay.None
                val rt = ensureRuntime(tab)
                rt.suspended = false
                val alreadyThere = rt.loadedUrl == url && rt.wv.url == url
                rt.error = null
                currentUrl = url
                currentTitle = tab.title
                isBookmarked = store.isBookmarked(url)
                if (alreadyThere) {
                    rt.loading = false
                    rt.progress = 100
                    bindActiveWebView()
                    pushRuntime(tab.id)
                } else {
                    rt.loading = true
                    rt.progress = 5
                    rt.loadedUrl = url
                    bindActiveWebView()
                    pushRuntime(tab.id)
                    rt.wv.loadUrl(url)
                }
            } else {
                val rt = runtimes[tab.id]
                if (rt != null) {
                    rt.suspended = false
                    if (rt.loadedUrl != url || rt.wv.url != url) {
                        rt.error = null
                        rt.loading = true
                        rt.progress = 5
                        rt.loadedUrl = url
                        rt.wv.loadUrl(url)
                    }
                }
            }
            persist()
            bump()
            return
        }

        // mailto:, tel:, intent:, custom app schemes → hand off to the system.
        internalReturn.remove(tab.id)
        openExternal(url)
    }

    fun openInternal(section: String) {
        navigateUrl("noxium://${section.trim('/')}")
    }

    /** Back handling, in order: close overlay → leave local page → WebView history. */
    fun handleBack(): Boolean {
        if (overlay != Overlay.None) {
            overlay = Overlay.None
            return true
        }
        val tab = currentTab() ?: return false
        if (UrlResolver.isInternal(tab.url)) {
            val prev = internalReturn.remove(tab.id)
            navigateUrl(prev ?: "")
            return true
        }
        val rt = runtimes[tab.id]
        if (rt != null && rt.wv.canGoBack()) {
            rt.wv.goBack()
            return true
        }
        return false
    }

    /** Whether the bottom-bar Back arrow should be enabled. */
    fun canGoBackInTab(): Boolean {
        val tab = currentTab() ?: return false
        if (UrlResolver.isInternal(tab.url)) return true
        return canGoBack
    }

    fun onBackPressed() {
        val tab = currentTab() ?: return
        if (UrlResolver.isInternal(tab.url)) {
            val prev = internalReturn.remove(tab.id)
            navigateUrl(prev ?: "")
            return
        }
        val rt = runtimes[tab.id] ?: return
        if (rt.wv.canGoBack()) rt.wv.goBack()
    }

    fun goForward() {
        val tab = currentTab() ?: return
        val rt = runtimes[tab.id] ?: return
        if (rt.wv.canGoForward()) rt.wv.goForward()
    }

    fun reload() {
        val tab = currentTab() ?: return
        if (!UrlResolver.isHttp(tab.url)) return
        val rt = runtimes[tab.id]
        if (rt != null) {
            rt.error = null
            rt.loading = true
            rt.progress = 5
            if (rt.loadedUrl == tab.url) rt.wv.reload() else {
                rt.loadedUrl = tab.url
                rt.wv.loadUrl(tab.url)
            }
            pushRuntime(tab.id)
        } else {
            bindActiveWebView()
        }
    }

    fun stopLoading() {
        val tab = currentTab() ?: return
        val rt = runtimes[tab.id] ?: return
        if (rt.loading) {
            rt.wv.stopLoading()
            rt.loading = false
            pushRuntime(tab.id)
        }
    }

    fun toggleDesktopSite() {
        val tab = currentTab() ?: return
        if (!UrlResolver.isHttp(tab.url)) return
        tab.desktopSite = !tab.desktopSite
        val rt = runtimes[tab.id]
        if (rt != null) {
            rt.wv.settings.userAgentString = if (tab.desktopSite) desktopUa else mobileUa
            rt.wv.reload()
        }
        toast(if (tab.desktopSite) "Desktop site on" else "Desktop site off")
        persist()
        bump()
    }

    fun shareCurrent() {
        val tab = currentTab() ?: return
        if (!UrlResolver.isHttp(tab.url)) return
        try {
            val send = Intent(Intent.ACTION_SEND).apply {
                type = "text/plain"
                putExtra(Intent.EXTRA_SUBJECT, tab.title)
                putExtra(Intent.EXTRA_TEXT, tab.url)
            }
            activity.startActivity(Intent.createChooser(send, "Share page"))
        } catch (_: Exception) {
            toast("Nothing to share with")
        }
    }

    // ───────────────────────── WebView host & pool ─────────────────────────

    fun attachHost(view: FrameLayout) {
        host = view
        bindActiveWebView()
    }

    fun onHostDisposed(view: FrameLayout) {
        if (host === view) {
            host = null
            while (view.childCount > 0) view.removeViewAt(0)
        }
    }

    /** Puts the active tab's WebView in the host, or empties the host for New Tab / local pages. */
    fun bindActiveWebView() {
        val h = host ?: return
        val tab = currentTab() ?: return
        var i = h.childCount - 1
        while (i >= 0) {
            if (h.getChildAt(i) is WebView) h.removeViewAt(i)
            i--
        }
        if (!UrlResolver.isHttp(tab.url)) return
        val rt = ensureRuntime(tab)
        if (rt.wv.parent !== h) {
            (rt.wv.parent as? ViewGroup)?.removeView(rt.wv)
            h.addView(rt.wv, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        }
        if (rt.loadedUrl == null) {
            rt.loadedUrl = tab.url
            rt.loading = true
            rt.progress = 5
            rt.wv.loadUrl(tab.url)
        }
        pushRuntime(tab.id)
    }

    private fun ensureRuntime(tab: Tab): Runtime {
        runtimes[tab.id]?.let { return it }
        val wv = WebView(activity)
        configureWebView(wv, tab)
        wv.setBackgroundColor(webBackground())
        wv.webViewClient = NoxClient(tab.id)
        wv.webChromeClient = NoxChrome(tab.id)
        wv.setDownloadListener { url, userAgent, contentDisposition, mimetype, contentLength ->
            startDownload(url, userAgent, contentDisposition, mimetype, contentLength)
        }
        val rt = Runtime(wv)
        rt.suspended = false
        runtimes[tab.id] = rt
        webViews[tab.id] = wv
        return rt
    }

    private fun destroyWebView(tabId: String) {
        runtimes.remove(tabId)
        val wv = webViews.remove(tabId) ?: return
        (wv.parent as? ViewGroup)?.removeView(wv)
        try {
            wv.stopLoading()
            wv.destroy()
        } catch (_: Exception) {
        }
    }

    @SuppressLint("SetJavaScriptEnabled")
    private fun configureWebView(wv: WebView, tab: Tab) {
        val s = wv.settings
        s.javaScriptEnabled = true
        s.domStorageEnabled = true
        @Suppress("DEPRECATION") s.databaseEnabled = true
        s.loadWithOverviewMode = true
        @Suppress("DEPRECATION") s.useWideViewPort = true
        s.setSupportZoom(true)
        s.builtInZoomControls = true
        s.displayZoomControls = false
        @Suppress("DEPRECATION") s.allowFileAccess = false
        @Suppress("DEPRECATION") s.allowContentAccess = false
        s.javaScriptCanOpenWindowsAutomatically = false
        s.setSupportMultipleWindows(false)
        s.mediaPlaybackRequiresUserGesture = true
        s.mixedContentMode = WebSettings.MIXED_CONTENT_NEVER_ALLOW
        s.cacheMode = WebSettings.LOAD_DEFAULT
        s.safeBrowsingEnabled = true
        if (Build.VERSION.SDK_INT >= 33) {
            s.setAlgorithmicDarkeningAllowed(false)
        } else {
            @Suppress("DEPRECATION") s.forceDark = WebSettings.FORCE_DARK_OFF
        }
        s.userAgentString = if (tab.desktopSite) desktopUa else mobileUa
        CookieManager.getInstance().apply {
            setAcceptCookie(true)
            setAcceptThirdPartyCookies(wv, true)
        }
    }

    private fun pushRuntime(tabId: String) {
        if (tabId != activeTabId) return
        val rt = runtimes[tabId]
        if (rt == null) {
            loading = false
            progress = 100
            pageError = null
            canGoBack = false
            canGoForward = false
            return
        }
        loading = rt.loading
        progress = rt.progress
        pageError = rt.error
        canGoBack = rt.wv.canGoBack()
        canGoForward = rt.wv.canGoForward()
    }

    private fun syncFromTab(tab: Tab) {
        currentUrl = tab.url
        currentTitle = tab.title.ifBlank { titleFor(tab.url) }
        isBookmarked = store.isBookmarked(tab.url)
        val rt = runtimes[tab.id]
        if (rt != null && UrlResolver.isHttp(tab.url)) {
            loading = rt.loading
            progress = rt.progress
            pageError = rt.error
            canGoBack = rt.wv.canGoBack()
            canGoForward = rt.wv.canGoForward()
        } else {
            loading = false
            progress = 100
            pageError = null
            canGoBack = false
            canGoForward = false
        }
    }

    private fun toast(text: String) {
        try {
            Toast.makeText(activity, text, Toast.LENGTH_SHORT).show()
        } catch (_: Exception) {
        }
    }

    // ───────────────────────── WebView callbacks ─────────────────────────

    private inner class NoxClient(private val tabId: String) : WebViewClient() {
        override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean {
            val u = request.url?.toString() ?: return true
            if (!request.isForMainFrame) return false
            if (UrlResolver.isHttp(u) || u.startsWith("about:", ignoreCase = true)) return false
            if (u.startsWith("javascript:", ignoreCase = true)) return true
            openExternal(u)
            return true
        }

        override fun onPageStarted(view: WebView, url: String?, favicon: Bitmap?) {
            val u = url ?: return
            if (!UrlResolver.isHttp(u) || u == "about:blank") return
            val rt = runtimes[tabId] ?: return
            if (rt.suspended) return
            val tab = findTab(tabId) ?: return
            rt.loadedUrl = u
            rt.loading = true
            rt.error = null
            rt.progress = 5
            tab.url = u
            if (tab.title.isBlank() || tab.title == "New Tab") tab.title = UrlResolver.prettyHost(u).ifBlank { u }
            if (tabId == activeTabId) {
                currentUrl = tab.url
                currentTitle = tab.title
                isBookmarked = store.isBookmarked(u)
                pushRuntime(tabId)
            }
            bump()
        }

        override fun onPageFinished(view: WebView, url: String?) {
            val u = url ?: return
            if (!UrlResolver.isHttp(u)) return
            val rt = runtimes[tabId] ?: return
            if (rt.suspended) return
            val tab = findTab(tabId) ?: return
            rt.loading = false
            rt.progress = 100
            rt.loadedUrl = u
            tab.url = u
            val vt = view.title?.trim().orEmpty()
            if (vt.isNotEmpty()) tab.title = vt
            store.addHistory(u, tab.title, findSpaceOfTab(tabId)?.id ?: activeSpaceId)
            main.removeCallbacks(saveHistoryRunnable)
            main.postDelayed(saveHistoryRunnable, 1200)
            if (tabId == activeTabId) {
                currentUrl = tab.url
                currentTitle = tab.title
                isBookmarked = store.isBookmarked(tab.url)
                pushRuntime(tabId)
            }
            bump()
        }

        override fun doUpdateVisitedHistory(view: WebView, url: String?, isReload: Boolean) {
            val u = url ?: return
            if (!UrlResolver.isHttp(u)) return
            val rt = runtimes[tabId] ?: return
            if (rt.suspended) return
            val tab = findTab(tabId) ?: return
            rt.loadedUrl = u
            tab.url = u
            if (tabId == activeTabId) {
                currentUrl = u
                isBookmarked = store.isBookmarked(u)
            }
            bump()
        }

        override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
            if (!request.isForMainFrame) return
            val rt = runtimes[tabId] ?: return
            if (rt.suspended) return
            rt.loading = false
            rt.progress = 100
            rt.error = PageError(
                url = request.url?.toString() ?: "",
                code = error.errorCode,
                description = error.description?.toString().orEmpty().ifBlank { "This page couldn't be loaded." },
            )
            if (tabId == activeTabId) pushRuntime(tabId)
        }

        override fun onReceivedHttpError(view: WebView, request: WebResourceRequest, errorResponse: WebResourceResponse) {
            // 4xx/5xx responses are real pages served by the site; let the WebView render them.
        }

        override fun onRenderProcessGone(view: WebView, detail: RenderProcessGoneDetail): Boolean {
            // The renderer crashed or was killed for memory. Drop this WebView and rebuild it for
            // the active tab instead of letting the system kill the whole browser.
            val tab = findTab(tabId)
            val wasActive = tabId == activeTabId
            destroyWebView(tabId)
            if (wasActive && tab != null && UrlResolver.isHttp(tab.url)) {
                main.post {
                    if (tabId == activeTabId && UrlResolver.isHttp(tab.url)) bindActiveWebView()
                }
            }
            return true
        }
    }

    private inner class NoxChrome(private val tabId: String) : WebChromeClient() {
        override fun onProgressChanged(view: WebView, newProgress: Int) {
            val rt = runtimes[tabId] ?: return
            if (rt.suspended) return
            rt.progress = newProgress.coerceIn(0, 100)
            if (rt.progress >= 100) rt.loading = false
            if (tabId == activeTabId) {
                progress = rt.progress
                loading = rt.loading
            }
        }

        override fun onReceivedTitle(view: WebView, title: String?) {
            val t = title?.trim().orEmpty()
            if (t.isEmpty()) return
            val rt = runtimes[tabId] ?: return
            if (rt.suspended) return
            val tab = findTab(tabId) ?: return
            tab.title = t
            store.updateLatestTitle(tab.url, t)
            if (tabId == activeTabId) currentTitle = t
            bump()
        }

        override fun onReceivedIcon(view: WebView, icon: Bitmap?) {
            if (icon == null) return
            val rt = runtimes[tabId] ?: return
            if (rt.suspended) return
            icons[tabId] = icon
            bump()
        }

        override fun onShowFileChooser(
            webView: WebView,
            filePathCallback: ValueCallback<Array<Uri>>,
            fileChooserParams: FileChooserParams,
        ): Boolean {
            this@BrowserState.filePathCallback?.onReceiveValue(null)
            this@BrowserState.filePathCallback = filePathCallback
            return try {
                val intent = fileChooserParams.createIntent()
                chooserLauncher.launch(Intent.createChooser(intent, "Choose a file"))
                true
            } catch (_: Exception) {
                this@BrowserState.filePathCallback = null
                filePathCallback.onReceiveValue(null)
                false
            }
        }
    }

    // ───────────────────────── external intents ─────────────────────────

    private fun openExternal(url: String) {
        try {
            val intent = if (url.startsWith("intent:", ignoreCase = true)) {
                val parsed = Intent.parseUri(url, Intent.URI_INTENT_SCHEME)
                // Never let a web page fire an explicit internal component through an intent: URI.
                if (parsed.component != null) return
                parsed.addCategory(Intent.CATEGORY_BROWSABLE)
                parsed.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                parsed
            } else {
                Intent(Intent.ACTION_VIEW, Uri.parse(url)).apply {
                    addCategory(Intent.CATEGORY_BROWSABLE)
                    addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                }
            }
            activity.startActivity(intent)
        } catch (_: ActivityNotFoundException) {
            toast("No app on this device can open that link.")
        } catch (_: Exception) {
            toast("That link can't be opened.")
        }
    }

    fun handleLaunchIntent(intent: Intent?) {
        if (intent == null || intent.action != Intent.ACTION_VIEW) return
        val data = intent.data?.toString() ?: return
        if (!UrlResolver.isHttp(data)) return
        val tab = currentTab()
        if (tab != null && tab.url.isEmpty()) navigateUrl(data) else newTab(data)
    }

    // ───────────────────────── bookmarks & pins ─────────────────────────

    fun toggleBookmark() {
        val tab = currentTab() ?: return
        if (!UrlResolver.isHttp(tab.url)) return
        val on = store.toggleBookmark(tab.url, tab.title)
        store.saveBookmarks()
        isBookmarked = on
        toast(if (on) "Bookmarked" else "Bookmark removed")
        bump()
    }

    fun addPin(rawUrl: String, title: String) {
        val url = UrlResolver.resolve(rawUrl, settings.searchEngine)
        if (url.isBlank() || !(UrlResolver.isHttp(url) || UrlResolver.isInternal(url))) return
        val label = title.trim().ifEmpty {
            if (UrlResolver.isInternal(url)) sectionTitle(UrlResolver.internalSection(url) ?: "") else UrlResolver.prettyHost(url)
        }.ifEmpty { url }
        activeSpace.pins.add(Pin(title = label, url = url))
        persist()
        bump()
    }

    fun updatePin(id: String, rawUrl: String, title: String) {
        val pin = activeSpace.pins.firstOrNull { it.id == id } ?: return
        val url = UrlResolver.resolve(rawUrl, settings.searchEngine)
        if (url.isBlank() || !(UrlResolver.isHttp(url) || UrlResolver.isInternal(url))) return
        pin.url = url
        pin.title = title.trim().ifEmpty {
            if (UrlResolver.isInternal(url)) sectionTitle(UrlResolver.internalSection(url) ?: "") else UrlResolver.prettyHost(url)
        }.ifEmpty { url }
        persist()
        bump()
    }

    fun removePin(id: String) {
        activeSpace.pins.removeAll { it.id == id }
        persist()
        bump()
    }

    fun clearFinishedDownloads() {
        store.clearFinishedDownloads()
        store.saveDownloads()
        bump()
    }

    // ───────────────────────── library actions ─────────────────────────

    fun clearHistory() {
        store.clearHistory()
        store.saveHistory()
        bump()
    }

    fun removeHistory(id: String) {
        store.removeHistory(id)
        store.saveHistory()
        bump()
    }

    fun removeBookmark(id: String) {
        store.removeBookmark(id)
        store.saveBookmarks()
        bump()
    }

    // ───────────────────────── settings ─────────────────────────

    fun setTheme(value: String) {
        settings.theme = value
        persist()
        bump()
    }

    fun setAccent(value: String) {
        settings.accent = value
        persist()
        bump()
    }

    fun setSearchEngine(value: String) {
        settings.searchEngine = value
        persist()
        bump()
    }

    fun setRestoreSession(value: Boolean) {
        settings.restoreSession = value
        persist()
        bump()
    }

    fun completeSetup() {
        store.state.setupComplete = true
        persist()
        bump()
    }

    // ───────────────────────── downloads ─────────────────────────

    private val downloadManager: DownloadManager? get() = activity.getSystemService(DownloadManager::class.java)

    private fun startDownload(url: String, userAgent: String, contentDisposition: String, mimetype: String, contentLength: Long) {
        if (!UrlResolver.isHttp(url)) {
            toast("This kind of download isn't supported yet.")
            return
        }
        try {
            val fileName = Format.sanitizeFileName(URLUtil.guessFileName(url, contentDisposition, mimetype))
            val req = DownloadManager.Request(Uri.parse(url))
            if (mimetype.isNotBlank()) req.setMimeType(mimetype)
            if (userAgent.isNotBlank()) req.addRequestHeader("User-Agent", userAgent)
            CookieManager.getInstance().getCookie(url)?.let { req.addRequestHeader("Cookie", it) }
            req.setTitle(fileName)
            req.setDescription("Noxium download")
            req.setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED)
            req.setDestinationInExternalFilesDir(activity, Environment.DIRECTORY_DOWNLOADS, fileName)
            req.setAllowedOverMetered(true)
            req.setAllowedOverRoaming(true)
            val dm = downloadManager ?: throw IllegalStateException("no DownloadManager")
            val id = dm.enqueue(req)
            val base = activity.getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS)
            val localPath = if (base != null) File(base, fileName).absolutePath else ""
            store.addDownload(
                DownloadRecord(
                    fileName = fileName,
                    url = url,
                    mime = mimetype,
                    localPath = localPath,
                    sizeBytes = contentLength.coerceAtLeast(0),
                    receivedBytes = 0,
                    state = "inprogress",
                    downloadId = id,
                )
            )
            store.saveDownloads()
            toast("Downloading $fileName")
            bump()
        } catch (_: Exception) {
            toast("Couldn't start the download.")
        }
    }

    /** Pulls DownloadManager progress into the local download records. Safe to call often. */
    fun refreshDownloads(): Boolean {
        val dm = downloadManager ?: return false
        val pending = store.downloads.filter { it.downloadId >= 0 && (it.state == "inprogress" || it.state == "paused") }
        if (pending.isEmpty()) return false
        return try {
            var changed = false
            val ids = pending.map { it.downloadId }.toLongArray()
            dm.query(DownloadManager.Query().setFilterById(*ids))?.use { c ->
                val idCol = c.getColumnIndex(DownloadManager.COLUMN_ID)
                val statusCol = c.getColumnIndex(DownloadManager.COLUMN_STATUS)
                val recCol = c.getColumnIndex(DownloadManager.COLUMN_BYTES_DOWNLOADED_SO_FAR)
                val totCol = c.getColumnIndex(DownloadManager.COLUMN_TOTAL_SIZE_BYTES)
                val localCol = c.getColumnIndex(DownloadManager.COLUMN_LOCAL_URI)
                while (c.moveToNext()) {
                    val rec = pending.firstOrNull { it.downloadId == c.getLong(idCol) } ?: continue
                    val status = c.getInt(statusCol)
                    val received = if (recCol >= 0) c.getLong(recCol) else rec.receivedBytes
                    val total = if (totCol >= 0) c.getLong(totCol) else -1
                    val newState = when (status) {
                        DownloadManager.STATUS_SUCCESSFUL -> "completed"
                        DownloadManager.STATUS_FAILED -> "failed"
                        DownloadManager.STATUS_PAUSED -> "paused"
                        else -> "inprogress"
                    }
                    val newReceived = if (newState == "completed") (if (total > 0) total else maxOf(received, rec.sizeBytes)) else received.coerceAtLeast(0)
                    var path = rec.localPath
                    if (localCol >= 0) {
                        val uriStr = c.getString(localCol).orEmpty()
                        if (uriStr.startsWith("file:")) Uri.parse(uriStr).path?.let { path = it }
                    }
                    if (rec.state != newState || rec.receivedBytes != newReceived ||
                        (total > 0 && rec.sizeBytes != total) || (path.isNotBlank() && rec.localPath != path)
                    ) {
                        rec.state = newState
                        rec.receivedBytes = newReceived
                        if (total > 0) rec.sizeBytes = total
                        if (path.isNotBlank()) rec.localPath = path
                        changed = true
                    }
                }
            }
            if (changed) {
                store.saveDownloads()
                bump()
            }
            changed
        } catch (_: Exception) {
            false
        }
    }

    fun openDownload(rec: DownloadRecord) {
        try {
            val file = File(rec.localPath)
            if (rec.localPath.isBlank() || !file.exists()) {
                toast("That file is no longer on this device.")
                return
            }
            val uri = FileProvider.getUriForFile(activity, activity.packageName + ".files", file)
            val mime = rec.mime.ifBlank { activity.contentResolver.getType(uri) ?: "*/*" }
            val intent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, mime)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            activity.startActivity(intent)
        } catch (_: ActivityNotFoundException) {
            toast("No app on this device can open this file.")
        } catch (_: Exception) {
            toast("That file can't be opened.")
        }
    }

    fun removeDownload(rec: DownloadRecord) {
        if ((rec.state == "inprogress" || rec.state == "paused") && rec.downloadId >= 0) {
            try {
                downloadManager?.remove(rec.downloadId)
            } catch (_: Exception) {
            }
        }
        store.removeDownload(rec.id)
        store.saveDownloads()
        bump()
    }

    // ───────────────────────── lifecycle ─────────────────────────

    fun onResume() {
        for (wv in webViews.values) {
            try {
                wv.onResume()
            } catch (_: Exception) {
            }
        }
        refreshDownloads()
    }

    fun onPause() {
        for (wv in webViews.values) {
            try {
                wv.onPause()
            } catch (_: Exception) {
            }
        }
        try {
            CookieManager.getInstance().flush()
        } catch (_: Exception) {
        }
        saveNow()
    }

    fun saveNow() {
        main.removeCallbacks(saveHistoryRunnable)
        persist()
        store.saveHistory()
        store.saveBookmarks()
        store.saveDownloads()
    }

    fun destroy() {
        main.removeCallbacksAndMessages(null)
        saveNow()
        for (id in webViews.keys.toList()) destroyWebView(id)
        host = null
        filePathCallback?.onReceiveValue(null)
        filePathCallback = null
    }
}
