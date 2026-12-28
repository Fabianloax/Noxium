package com.noxium.browser

import android.content.Intent
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import com.noxium.browser.browser.BrowserState
import com.noxium.browser.ui.NoxiumApp

/**
 * The single Activity behind Noxium for Android. It hosts the Compose UI and owns one
 * [BrowserState] (tabs, spaces, WebViews, persisted library) for its whole lifetime.
 *
 * Declared with configChanges for orientation/screen size/uiMode in the manifest so rotation,
 * split-screen resizes and system dark-mode flips don't recreate the Activity (and therefore
 * never tear down the WebView pool); on a real process restart the state is rebuilt from disk.
 */
class MainActivity : ComponentActivity() {
    private lateinit var state: BrowserState

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        val browser = BrowserState(this)
        state = browser
        browser.handleLaunchIntent(intent)
        setContent { NoxiumApp(browser) }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        if (::state.isInitialized) state.handleLaunchIntent(intent)
    }

    override fun onResume() {
        super.onResume()
        if (::state.isInitialized) state.onResume()
    }

    override fun onPause() {
        if (::state.isInitialized) state.onPause()
        super.onPause()
    }

    override fun onDestroy() {
        if (::state.isInitialized) state.destroy()
        super.onDestroy()
    }
}
