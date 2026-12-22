/* Noxium setup tab — first-run welcome and bookmarks import.
   Talks to the host with window.NX.post({type:"setup", action}); the host answers with
   setup / setupFile / setupDone. No paths are trusted from this page. */
(function () {
  "use strict";
  const NX = window.NX;
  const $ = function (s) { return document.querySelector(s); };

  const state = {
    mode: "setup",
    sources: [],
    fileSource: null,
    selectedId: null,
    busy: false,
    done: false,
  };

  const els = {
    sources: $("#sources"),
    emptyNote: $("#emptyNote"),
    status: $("#status"),
    statusText: $("#statusText"),
    statusIco: $("#statusIco"),
    skipBtn: $("#skipBtn"),
    browseBtn: $("#browseBtn"),
    primaryBtn: $("#primaryBtn"),
    primaryLabel: $("#primaryLabel"),
    cardBody: $("#cardBody"),
    donePanel: $("#donePanel"),
    doneKicker: $("#doneKicker"),
    doneTitle: $("#doneTitle"),
    doneText: $("#doneText"),
    doneStats: $("#doneStats"),
    statAdded: $("#statAdded"),
    statSkipped: $("#statSkipped"),
    doneBtn: $("#doneBtn"),
    heroEyebrow: $("#heroEyebrow"),
    heroTitle: $("#heroTitle"),
    heroText: $("#heroText"),
    cardKicker: $("#cardKicker"),
    cardTitle: $("#cardTitle"),
    cardText: $("#cardText"),
  };

  // Decorative icons that live in markup
  document.querySelectorAll("[data-icon]").forEach(function (el) {
    el.innerHTML = NX.icon(el.getAttribute("data-icon"), 16);
  });

  function post(msg) { NX.post(msg); }

  function setMode(mode) {
    state.mode = mode === "import" ? "import" : "setup";
    const imp = state.mode === "import";
    document.body.dataset.mode = state.mode;
    if (imp) {
      els.heroEyebrow.textContent = "Bookmarks  ·  Noxium";
      els.heroTitle.textContent = "Bring your bookmarks across.";
      els.heroText.textContent = "Choose a browser on this PC or a bookmarks file. Noxium copies the links into your library — your other browsers are only read, never changed.";
      els.cardKicker.textContent = "Import  ·  Bookmarks";
      els.cardTitle.textContent = "Where should we look?";
      els.cardText.textContent = "Pick a browser profile found on this PC, or choose a bookmarks file. Existing bookmarks are kept; duplicates are skipped.";
      els.skipBtn.textContent = "Cancel";
      els.doneKicker.textContent = "Import complete";
      els.doneTitle.textContent = "Bookmarks imported.";
      els.doneBtn.textContent = "Done";
    } else {
      els.heroEyebrow.textContent = "First run  ·  Noxium";
      els.heroTitle.textContent = "A quieter place to browse.";
      els.heroText.textContent = "Noxium keeps the window light, the page first, and your data on this PC. Bring over bookmarks from another browser, or start with a clean slate.";
      els.cardKicker.textContent = "Step 01  ·  Bookmarks";
      els.cardTitle.textContent = "Start with your bookmarks";
      els.cardText.textContent = "Pick a browser profile found on this PC, or choose a bookmarks file. Your other browsers are only read — never changed.";
      els.skipBtn.textContent = "Skip for now";
      els.doneKicker.textContent = "You're ready";
      els.doneTitle.textContent = "You're all set.";
      els.doneBtn.textContent = "Start browsing";
    }
  }

  function sourceLabel(src) {
    return (src && src.label) || "Bookmarks";
  }

  function countLabel(n) {
    const v = Math.max(0, Number(n) || 0);
    return v.toLocaleString() + (v === 1 ? " bookmark" : " bookmarks");
  }

  function showStatus(kind, text, ico) {
    if (!text) { els.status.hidden = true; return; }
    els.status.hidden = false;
    els.status.className = "status" + (kind ? " " + kind : "");
    els.statusText.textContent = text;
    els.statusIco.innerHTML = NX.icon(ico || (kind === "error" ? "alert" : kind === "good" ? "check" : "sparkles"), 14);
  }

  function makeRow(id, title, sub, glyph, opts) {
    opts = opts || {};
    const label = document.createElement("label");
    label.className = "source" + (opts.none ? " none" : "");
    label.setAttribute("data-id", id);

    const input = document.createElement("input");
    input.type = "radio";
    input.name = "bm-source";
    input.value = id;
    input.checked = state.selectedId === id;
    input.addEventListener("change", function () {
      if (!input.checked) return;
      state.selectedId = id;
      updateActions();
    });

    const ind = document.createElement("span");
    ind.className = "source-ind";
    ind.setAttribute("aria-hidden", "true");

    const gl = document.createElement("span");
    gl.className = "source-glyph";
    gl.setAttribute("aria-hidden", "true");
    gl.innerHTML = NX.icon(glyph || "globe", 15);

    const body = document.createElement("span");
    body.className = "source-body";
    const t = document.createElement("span");
    t.className = "source-title";
    t.textContent = title;
    body.appendChild(t);
    if (sub) {
      const s = document.createElement("span");
      s.className = "source-sub";
      s.textContent = sub;
      body.appendChild(s);
    }

    label.appendChild(input);
    label.appendChild(ind);
    label.appendChild(gl);
    label.appendChild(body);

    if (opts.count != null) {
      const c = document.createElement("span");
      c.className = "source-count";
      c.textContent = Number(opts.count).toLocaleString();
      c.title = countLabel(opts.count);
      label.appendChild(c);
    }
    return label;
  }

  function renderSources() {
    els.sources.innerHTML = "";
    const order = state.sources.slice();
    if (state.fileSource) {
      // Keep the chosen file right under the detected browsers.
      order.push(state.fileSource);
    }

    order.forEach(function (src) {
      const isFile = src.id === "file";
      const sub = isFile ? "Chosen from this PC" : "Browser profile on this PC";
      els.sources.appendChild(makeRow(src.id, sourceLabel(src), sub, isFile ? "file" : "globe", { count: src.count || 0 }));
    });

    // The "don't import" row is always last and never shows a count badge.
    const noneTitle = state.mode === "import" ? "Don't import anything" : "Start fresh";
    const noneSub = state.mode === "import" ? "Close this page without importing." : "Skip the import and go straight to a new tab.";
    els.sources.appendChild(makeRow("none", noneTitle, noneSub, "sparkles", { none: true }));

    els.emptyNote.hidden = order.length > 0;
    syncChecked();
    updateActions();
  }

  function syncChecked() {
    els.sources.querySelectorAll("input[name='bm-source']").forEach(function (inp) {
      inp.checked = inp.value === state.selectedId;
    });
  }

  function hasImportSelection() {
    return !!state.selectedId && state.selectedId !== "none";
  }

  function updateActions() {
    const on = hasImportSelection();
    els.skipBtn.disabled = state.busy;
    els.browseBtn.disabled = state.busy;
    els.primaryBtn.classList.toggle("busy", state.busy);
    els.primaryBtn.disabled = state.busy || (state.mode === "import" && !on);
    if (state.mode === "import") {
      els.primaryLabel.textContent = state.busy ? "Importing…" : "Import";
    } else {
      els.primaryLabel.textContent = state.busy ? "Importing…" : (on ? "Import and start browsing" : "Start browsing");
    }
    els.browseBtn.querySelector("span:last-child").textContent = state.busy && state.awaitingFile ? "Waiting…" : "Choose file…";
  }

  function init(payload) {
    const mode = payload && payload.mode === "import" ? "import" : "setup";
    state.done = false;
    state.busy = false;
    state.awaitingFile = false;
    state.mode = mode;
    setMode(mode);
    state.sources = Array.isArray(payload && payload.sources) ? payload.sources.slice() : [];
    state.fileSource = null;
    state.selectedId = state.sources.length ? state.sources[0].id : "none";
    els.cardBody.hidden = false;
    els.donePanel.hidden = true;
    showStatus("", "");
    renderSources();
  }

  function showDone(payload) {
    state.busy = false;
    state.awaitingFile = false;
    state.done = true;
    els.cardBody.hidden = true;
    els.donePanel.hidden = false;
    els.doneText.textContent = payload.message || "Bookmarks are ready in your library.";
    const added = Number(payload.added) || 0;
    const skipped = Number(payload.skipped) || 0;
    if (added > 0 || skipped > 0) {
      els.doneStats.hidden = false;
      els.statAdded.textContent = added.toLocaleString();
      els.statSkipped.textContent = skipped.toLocaleString();
      els.statAdded.parentElement.hidden = skipped <= 0 && added <= 0;
    } else {
      els.doneStats.hidden = true;
    }
    updateActions();
    try { els.doneBtn.focus({ preventScroll: true }); } catch (e) { }
  }

  // ── interactions ─────────────────────────────────────────────
  els.primaryBtn.addEventListener("click", function () {
    if (state.busy) return;
    if (state.mode === "setup" && !hasImportSelection()) {
      state.busy = true;
      updateActions();
      post({ type: "setup", action: "finish" });
      return;
    }
    if (!hasImportSelection()) return;
    state.busy = true;
    state.awaitingFile = false;
    updateActions();
    showStatus("", "Importing bookmarks…");
    post({ type: "setup", action: "import", sourceId: state.selectedId });
  });

  els.browseBtn.addEventListener("click", function () {
    if (state.busy) return;
    state.busy = true;
    state.awaitingFile = true;
    updateActions();
    showStatus("", "Choose a bookmarks file…");
    post({ type: "setup", action: "pickFile" });
  });

  els.skipBtn.addEventListener("click", function () {
    if (state.busy) return;
    post({ type: "setup", action: "finish" });
  });

  els.doneBtn.addEventListener("click", function () {
    post({ type: "setup", action: "finish" });
  });

  // Enter inside the radio group triggers the primary action naturally when a button has focus;
  // keep Space/Enter on rows native so screen readers and keyboards behave.
  document.addEventListener("keydown", function (e) {
    if (e.key === "Escape" && state.mode === "import" && !state.busy && !state.done) {
      post({ type: "setup", action: "finish" });
    }
  });

  // ── host messages ────────────────────────────────────────────
  NX.onMessage(function (msg) {
    if (!msg || typeof msg !== "object") return;
    if (msg.type === "theme") { NX.applyTheme(msg); return; }
    if (msg.type === "setup") { init(msg); return; }
    if (msg.type === "setupFile") {
      state.busy = false;
      state.awaitingFile = false;
      if (msg.ok && msg.source) {
        state.fileSource = msg.source;
        state.fileSource.id = "file";
        state.selectedId = "file";
        renderSources();
        showStatus("good", countLabel(msg.source.count) + " ready to import from " + sourceLabel(msg.source) + ".", "check");
        try {
          const row = els.sources.querySelector('input[value="file"]');
          if (row) row.focus({ preventScroll: true });
        } catch (e) { }
      } else {
        updateActions();
        showStatus("", "");
        if (!msg.canceled) showStatus("error", msg.error || "Couldn't read that bookmarks file.");
      }
      return;
    }
    if (msg.type === "setupDone") {
      if (msg.ok) {
        showDone(msg);
      } else {
        state.busy = false;
        state.awaitingFile = false;
        updateActions();
        showStatus("error", msg.message || "Couldn't import those bookmarks.");
      }
    }
  });

  setMode(new URLSearchParams(location.search).get("mode") === "import" ? "import" : "setup");
  post({ type: "ready", page: "setup" });
})();
