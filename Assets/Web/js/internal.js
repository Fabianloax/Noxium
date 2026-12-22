/* Noxium library pages — History, Bookmarks, Downloads, Extensions. Rendered from host payloads. */
(function () {
  "use strict";
  const $ = function (s) { return document.querySelector(s); };
  const I = window.NX.icon;
  const esc = window.NX.esc;
  const post = function (obj) { window.NX.post(obj); };

  const SECTIONS = {
    history: {
      title: "History", kicker: "Library / History", filter: "Filter history",
      icon: "history", crumb: "History",
      sub: function (total) {
        return total === 0 ? "Every page you open lands here — on this device only, cleared whenever you like."
          : "Your recent pages, grouped by day. " + total.toLocaleString() + " in total — stored on this device only.";
      },
    },
    bookmarks: {
      title: "Bookmarks", kicker: "Library / Bookmarks", filter: "Filter bookmarks",
      icon: "bookmark", crumb: "Bookmarks",
      sub: function (total) {
        return total === 0 ? "Pages you keep with the star live here, ready when you need them."
          : "Pages worth keeping. " + total.toLocaleString() + " saved — available in every space via the bookmark bar and palette.";
      },
    },
    downloads: {
      title: "Downloads", kicker: "Library / Downloads", filter: "Filter downloads",
      icon: "download", crumb: "Downloads",
      sub: function (total) {
        return total === 0 ? "Files you download appear here with live progress and one-click open."
          : "Files you've downloaded. " + total.toLocaleString() + " in this list — stored on this device only.";
      },
    },
    extensions: {
      title: "Extensions", kicker: "Library / Extensions", filter: "Filter extensions",
      icon: "puzzle", crumb: "Extensions",
      sub: function (total) {
        return total === 0 ? "Nothing installed in this space yet — paste a Chrome Web Store link above, or load an unpacked folder or package."
          : "Installed for this space only. " + total.toLocaleString() + " loaded in Chrome-compatible extension support — turn them on or off anytime.";
      },
    },
  };

  // icon slots
  document.querySelectorAll("[data-icon]").forEach(function (el) { el.innerHTML = I(el.getAttribute("data-icon")); });

  const els = {
    seg: $("#seg"), glider: $("#segGlider"), crumb: $("#crumb"), kicker: $("#kicker"), title: $("#pageTitle"),
    sub: $("#pageSub"), filterWrap: $("#filterWrap"), filter: $("#filter"), filterX: $("#filterX"),
    clearBtn: $("#clearBtn"), clearLabel: $("#clearLabel"), folderBtn: $("#folderBtn"),
    extPanel: $("#extPanel"), extInput: $("#extInput"), extInstallBtn: $("#extInstallBtn"),
    extFolderBtn: $("#extFolderBtn"), extArchiveBtn: $("#extArchiveBtn"), extStatus: $("#extStatus"),
    list: $("#list"), empty: $("#empty"), emptyOrb: $("#emptyOrb"), emptyTitle: $("#emptyTitle"),
    emptyText: $("#emptyText"), emptyActions: $("#emptyActions"), footCount: $("#footCount"),
    tabs: Array.prototype.slice.call(document.querySelectorAll(".segbtn")),
  };

  let section = sectionFromHash();
  let items = [];
  let total = 0;
  let folder = "";
  let query = "";
  let loaded = false;
  let signature = "";
  let armTimer = 0;
  let sectionCounts = {};
  let lastAnimatedSection = "";

  function sectionFromHash() {
    const h = (location.hash || "").replace(/^#\/?/, "").toLowerCase();
    return SECTIONS[h] ? h : "history";
  }

  // ── segmented control ─────────────────────────────────────────
  function selectTab(s) {
    els.tabs.forEach(function (t) {
      const on = t.getAttribute("data-section") === s;
      t.setAttribute("aria-selected", on ? "true" : "false");
      t.tabIndex = on ? 0 : -1;
    });
    els.crumb.textContent = SECTIONS[s].crumb;
    positionGlider();
  }

  function positionGlider() {
    const active = els.tabs.find(function (t) { return t.getAttribute("aria-selected") === "true"; });
    if (!active) return;
    const g = els.glider;
    const first = els.tabs[0];
    if (!first.offsetWidth) return; // hidden / not laid out yet
    g.style.width = active.offsetWidth + "px";
    g.style.transform = "translate3d(" + (active.offsetLeft) + "px, 0, 0)";
  }

  els.tabs.forEach(function (t) {
    t.addEventListener("click", function () {
      const s = t.getAttribute("data-section");
      if (s === section) return;
      location.hash = s;
      onSectionChange(s);
    });
    t.addEventListener("keydown", function (e) {
      const idx = els.tabs.indexOf(t);
      if (e.key === "ArrowRight" || e.key === "ArrowLeft") {
        e.preventDefault();
        const next = els.tabs[(idx + (e.key === "ArrowRight" ? 1 : els.tabs.length - 1)) % els.tabs.length];
        next.focus();
        next.click();
      }
    });
  });

  function onSectionChange(s) {
    section = s;
    query = "";
    els.filter.value = "";
    els.filterX.hidden = true;
    disarmClear();
    selectTab(s);
    document.title = SECTIONS[s].title + " — Noxium";
    post({ type: "section", section: s });
    // optimistic header while we wait for the payload
    applyHeader();
  }

  window.addEventListener("hashchange", function () {
    const s = sectionFromHash();
    if (s !== section) onSectionChange(s);
  });
  window.addEventListener("resize", function () { positionGlider(); });

  $("#settingsBtn").addEventListener("click", function () {
    post({ type: "internal", action: "openSettings", tab: "general" });
  });

  // ── filter ────────────────────────────────────────────────────
  els.filter.addEventListener("input", function () {
    query = els.filter.value.trim().toLowerCase();
    els.filterX.hidden = !query;
    renderList(loaded && section === lastAnimatedSection ? false : true);
  });
  els.filterX.addEventListener("click", function () {
    els.filter.value = "";
    query = "";
    els.filterX.hidden = true;
    els.filter.focus();
    renderList(false);
  });
  document.addEventListener("keydown", function (e) {
    if (e.key === "/" && document.activeElement !== els.filter && !e.ctrlKey && !e.metaKey && !e.altKey) {
      const tag = (e.target && e.target.tagName) || "";
      if (tag === "INPUT" || tag === "TEXTAREA") return;
      e.preventDefault();
      els.filter.focus();
      els.filter.select();
    } else if (e.key === "Escape" && document.activeElement === els.filter) {
      if (query) {
        els.filterX.click();
      } else {
        els.filter.blur();
      }
    } else if (e.key === "f" && (e.ctrlKey || e.metaKey)) {
      e.preventDefault();
      els.filter.focus();
      els.filter.select();
    }
  });

  // ── clear history (two-step) ─────────────────────────────────
  function disarmClear() {
    clearTimeout(armTimer);
    els.clearBtn.classList.remove("armed");
    els.clearLabel.textContent = "Clear history";
  }
  els.clearBtn.addEventListener("click", function () {
    if (!loaded || !items.length) return;
    if (!els.clearBtn.classList.contains("armed")) {
      els.clearBtn.classList.add("armed");
      els.clearLabel.textContent = "Click again to clear all";
      clearTimeout(armTimer);
      armTimer = setTimeout(disarmClear, 3200);
      return;
    }
    disarmClear();
    els.list.style.transition = "opacity .2s ease, transform .25s var(--ease-out)";
    els.list.style.opacity = "0";
    els.list.style.transform = "translate3d(-8px, 0, 0)";
    setTimeout(function () { post({ type: "internal", action: "clearHistory" }); }, 180);
  });

  els.folderBtn.addEventListener("click", function () {
    post({ type: "internal", action: "openDownloadsFolder" });
  });

  // ── helpers ───────────────────────────────────────────────────
  function matches(it) {
    if (!query) return true;
    const hay = [it.title, it.fileName, it.url, it.domain, it.filePath, it.status, it.name,
      it.description, it.version, it.extId, it.key, it.source].join(" ").toLowerCase();
    return hay.indexOf(query) !== -1;
  }

  function trimUrl(url) {
    try {
      const u = new URL(url);
      let p = u.pathname + u.search;
      if (p === "/") p = "";
      if (p.length > 42) p = p.slice(0, 40) + "…";
      return p;
    } catch (e) { return ""; }
  }

  function applyHeader() {
    const s = SECTIONS[section];
    els.kicker.textContent = s.kicker;
    els.title.textContent = s.title;
    els.filter.placeholder = s.filter;
    const n = total || items.length || 0;
    els.sub.innerHTML = esc(s.sub(n));
    if (section === "downloads" && folder) {
      els.sub.innerHTML += ' <span class="mono-path" title="' + esc(folder) + '">' + esc(folder) + "</span>";
    }
    els.clearBtn.hidden = section !== "history" || !items.length;
    els.folderBtn.hidden = section !== "downloads";
    els.extPanel.hidden = section !== "extensions";
  }

  // ── rendering ─────────────────────────────────────────────────
  function rowActions(it, kind) {
    function btn(cls, act, icon, title) {
      return '<button class="iconbtn ' + cls + '" data-act="' + act + '" data-id="' + esc(it.id) + '" title="' + title +
        '" aria-label="' + title + '">' + I(icon) + "</button>";
    }
    if (kind === "history") {
      return btn("go", "open-new", "arrow-up-right", "Open in new tab") + btn("danger", "delete", "trash", "Remove from history");
    }
    if (kind === "bookmarks") {
      return btn("go", "open-new", "arrow-up-right", "Open in new tab") + btn("danger", "remove", "trash", "Remove bookmark");
    }
    // downloads
    let out = "";
    if (it.canOpen) out += btn("go", "open-dl", "external", "Open file");
    if (it.state === "completed" && it.filePath) out += btn("", "show-dl", "folder", "Show in folder");
    if (it.isActive) out += btn("danger", "cancel-dl", "x", "Cancel download");
    out += btn("danger", "remove-dl", "trash", "Remove from list");
    return out;
  }

  function bucketByDay(list) {
    const groups = [];
    const index = {};
    list.forEach(function (it) {
      const label = window.NX.dayLabel(it.ts);
      if (!(label in index)) { index[label] = groups.length; groups.push({ label: label, items: [] }); }
      groups[index[label]].items.push(it);
    });
    return groups;
  }

  function tileFor(it, kind) {
    if (kind === "downloads") {
      return '<span class="tile lg" style="width:34px;height:34px;border-radius:9px;display:grid;place-items:center;background:var(--accent-soft);color:var(--accent)">' + I("file", 16) + "</span>";
    }
    return window.NX.tile(it, "lg");
  }

  function renderExtRow(it, i) {
    const name = esc(it.name || "Extension");
    const on = !!it.enabled;
    const letter = esc(((it.name || "?").trim()[0] || "?").toUpperCase());
    let tile = '<span class="tile ext lg" style="background:var(--accent-soft);color:var(--accent)">' + letter + "</span>";
    if (it.icon && /^data:image\/(png|jpe?g|gif|webp|bmp|x-icon);/i.test(it.icon)) {
      tile = '<span class="tile ext lg has-img"><img class="tile-img" src="' + esc(it.icon) + '" alt="" draggable="false" data-letter="' + letter + '"></span>';
    }
    const ver = it.version ? '<span class="chip mono">v' + esc(it.version) + "</span>" : "";
    const off = on ? "" : '<span class="chip off-chip">Off</span>';
    const desc = it.description ? '<span class="row-sub ext-desc">' + esc(it.description) + "</span>" : "";
    const src = esc(it.source || "Extension");
    const extId = esc(it.extId || "");
    let acts = "";
    if (it.optionsUrl) acts += '<button class="ext-link" type="button" data-act="ext-options" title="Open options page" aria-label="Open options for ' + name + '">' + I("settings") + "<span>Options</span></button>";
    if (it.popupUrl) acts += '<button class="ext-link" type="button" data-act="ext-popup" title="Open popup as a tab" aria-label="Open popup for ' + name + '">' + I("external") + "<span>Popup</span></button>";
    acts += '<button class="iconbtn danger" type="button" data-act="ext-remove" title="Remove extension" aria-label="Remove ' + name + '">' + I("trash") + "</button>";
    return '<div class="row ext' + (on ? "" : " off") + '" role="listitem" tabindex="0" style="--i:' + Math.min(i, 14) + '" data-id="' + esc(it.id) +
      '" data-kind="extensions" data-options-url="' + esc(it.optionsUrl || "") + '" data-popup-url="' + esc(it.popupUrl || "") + '">' +
      tile +
      '<div class="row-main"><div class="title-line"><span class="row-title">' + name + "</span>" + ver + off + "</div>" + desc +
      '<span class="row-sub"><span class="dom">' + src + '</span><span class="sep">·</span><span class="mono">' + extId + "</span></span></div>" +
      '<div class="row-actions"><button class="ext-switch" type="button" role="switch" aria-checked="' + (on ? "true" : "false") + '" data-act="ext-toggle" title="' + (on ? "Turn off" : "Turn on") + '" aria-label="Enable ' + name + '"><span class="ext-knob"></span></button>' + acts + "</div></div>";
  }

  function renderRow(it, kind, i) {
    if (kind === "extensions") return renderExtRow(it, i);
    const title = esc(kind === "downloads" ? it.fileName : (it.title || it.domain || it.url));
    let subHtml = "";
    if (kind === "downloads") {
      const extra = it.state === "completed" ? (it.filePath || "") : (it.status || "");
      subHtml = '<span class="dom">' + esc(it.domain || "") + "</span>" +
        (extra ? '<span class="sep">·</span>' + esc(extra) : "");
    } else {
      const path = trimUrl(it.url);
      subHtml = '<span class="dom">' + esc(it.domain || "") + "</span>" + (path ? '<span class="sep">·</span>' + esc(path) : "");
    }

    let body = "";
    if (kind === "downloads") {
      const state = it.state || "inprogress";
      let chip = '<span class="chip live"><span class="pdot"></span>Downloading</span>';
      if (state === "completed") chip = '<span class="chip good">' + I("check", 11) + "Done · " + esc(it.size || "") + "</span>";
      else if (state === "interrupted") chip = '<span class="chip bad">' + I("alert", 11) + "Interrupted</span>";
      else if (state === "cancelled") chip = '<span class="chip">Cancelled</span>';
      let bar = "";
      if (it.isActive) {
        const pct = Math.max(2, Math.round((Number(it.fraction) || 0) * 100));
        bar = '<div class="dl-bar" role="progressbar" aria-valuemin="0" aria-valuemax="100" aria-valuenow="' + pct + '">' +
          '<div class="dl-fill live" data-fill="' + esc(it.id) + '" style="width:' + pct + '%"></div></div>';
      }
      body = '<div class="title-line"><span class="row-title">' + title + "</span>" + chip + "</div>" +
        '<span class="row-sub">' + subHtml + "</span>" +
        '<span class="row-sub" data-status="' + esc(it.id) + '"' + (it.isActive ? "" : " hidden") + ">" + esc(it.status || "") + "</span>" + bar;
      return '<div class="row dl" role="listitem" tabindex="0" style="--i:' + Math.min(i, 14) + '" data-id="' + esc(it.id) + '" data-kind="downloads">' +
        tileFor(it, kind) +
        '<div class="row-main">' + body + "</div>" +
        '<div class="row-actions">' + rowActions(it, kind) + "</div></div>";
    }

    const when = window.NX.clockTime(it.ts);
    return '<div class="row clickable" role="listitem" tabindex="0" style="--i:' + Math.min(i, 14) + '" data-url="' + esc(it.url) +
      '" data-id="' + esc(it.id) + '" data-kind="' + kind + '">' +
      tileFor(it, kind) +
      '<div class="row-main"><span class="row-title">' + title + '</span><span class="row-sub">' + subHtml + "</span></div>" +
      '<div class="row-meta"><span class="row-when">' + esc(when) + "</span></div>" +
      '<div class="row-actions">' + rowActions(it, kind) + "</div></div>";
  }

  function renderEmpty(kind) {
    const filtered = !!query;
    const meta = {
      history: { icon: "history", title: "No history yet", text: "Pages you visit will show up here, grouped by day. Nothing leaves this device." },
      bookmarks: { icon: "bookmark", title: "No bookmarks yet", text: "Star a page from the address bar, or press Ctrl+D, and it will be waiting here." },
      downloads: { icon: "download", title: "No downloads yet", text: "When you download a file, its progress and location will appear here." },
      extensions: { icon: "puzzle", title: "No extensions yet", text: "Install one with a Chrome Web Store link above, or load an unpacked folder or .zip / .crx package. Extensions run in this space only." },
    }[kind];
    let title = meta.title, text = meta.text, iconName = meta.icon;
    if (filtered) {
      title = "No matches";
      text = "Nothing in " + SECTIONS[kind].title.toLowerCase() + " matches “" + query + "”. Try a different word, or clear the filter.";
      iconName = "search";
    }
    els.emptyOrb.innerHTML = I(iconName);
    els.emptyTitle.textContent = title;
    els.emptyText.textContent = text;
    let actions = "";
    if (filtered) {
      actions = '<button class="btn" data-empty="clear-filter">' + I("x") + "Clear filter</button>";
    } else {
      if (kind === "history") {
        actions = '<button class="btn" data-empty="to-bookmarks">' + I("bookmark") + "Browse bookmarks</button>" +
          '<button class="btn ghost" data-empty="clear-filter">Open a new tab with Ctrl+T</button>';
      } else if (kind === "bookmarks") {
        actions = '<button class="btn" data-empty="to-history">' + I("history") + "Browse history</button>";
      } else if (kind === "downloads") {
        actions = '<button class="btn" data-empty="open-folder">' + I("folder") + "Open downloads folder</button>";
      } else if (kind === "extensions") {
        actions = "";
      }
    }
    els.emptyActions.innerHTML = actions;
  }

  function renderList(animate) {
    const kind = section;
    const visible = items.filter(matches);
    const wrap = els.list;
    wrap.style.transition = "";
    wrap.style.opacity = "";
    wrap.style.transform = "";
    if (!loaded) return;

    if (!items.length || !visible.length) {
      wrap.innerHTML = "";
      wrap.hidden = true;
      els.empty.hidden = false;
      renderEmpty(kind);
      els.footCount.textContent = query && items.length ? visible.length + " of " + items.length + " shown" : (items.length === 0 ? "Nothing yet" : "");
      return;
    }
    wrap.hidden = false;
    els.empty.hidden = true;

    if (kind === "downloads" || kind === "extensions") {
      // downloads are flat, newest first; extensions are flat, by name
      wrap.innerHTML = visible.map(function (it, i) { return renderRow(it, kind, animate ? i : 0); }).join("");
    } else {
      const groups = bucketByDay(visible);
      let n = 0, html = "";
      groups.forEach(function (g) {
        html += '<div class="dayhead"><span class="eyebrow">' + esc(g.label) + '</span><span class="rule"></span>' +
          '<span class="count">' + g.items.length + (g.items.length === 1 ? " ITEM" : " ITEMS") + "</span></div>";
        g.items.forEach(function (it) {
          html += renderRow(it, kind, animate ? n : 0);
          n++;
        });
      });
      wrap.innerHTML = html;
    }

    const shown = visible.length;
    els.footCount.textContent = (query && shown !== items.length ? shown + " of " + items.length + " shown" : shown.toLocaleString() + (shown === 1 ? " item" : " items"));
  }

  // in-place patch for live download progress
  function patchDownloads(visible) {
    visible.forEach(function (it) {
      const fill = els.list.querySelector('[data-fill="' + cssEscape(it.id) + '"]');
      const status = els.list.querySelector('[data-status="' + cssEscape(it.id) + '"]');
      if (fill && it.isActive) {
        const pct = Math.max(2, Math.round((Number(it.fraction) || 0) * 100));
        fill.style.width = pct + "%";
        const bar = fill.parentElement;
        if (bar) bar.setAttribute("aria-valuenow", String(pct));
        if (status) status.textContent = it.status || "";
      }
    });
  }
  function cssEscape(v) {
    if (window.CSS && CSS.escape) return CSS.escape(String(v));
    return String(v).replace(/["\\]/g, "\\$&");
  }

  // ── row interactions ──────────────────────────────────────────
  function animateOutAndPost(row, msg) {
    if (window.NX.reducedMotion()) { post(msg); return; }
    row.style.pointerEvents = "none";
    row.style.transition = "opacity .18s ease, transform .24s var(--ease-out), max-height .24s var(--ease-out), padding .24s ease, margin .24s ease";
    row.style.opacity = "0";
    row.style.transform = "translate3d(14px, 0, 0) scale(.98)";
    setTimeout(function () { post(msg); }, 150);
  }

  els.list.addEventListener("click", function (e) {
    const actBtn = e.target.closest("[data-act]");
    const row = e.target.closest(".row");
    if (!row) return;
    const id = row.getAttribute("data-id");
    const kind = row.getAttribute("data-kind");
    if (actBtn) {
      e.stopPropagation();
      const act = actBtn.getAttribute("data-act");
      if (kind === "extensions") {
        if (act === "ext-toggle") {
          const next = actBtn.getAttribute("aria-checked") !== "true";
          actBtn.setAttribute("aria-checked", next ? "true" : "false");
          actBtn.title = next ? "Turn off" : "Turn on";
          row.classList.toggle("off", !next);
          const titleLine = row.querySelector(".title-line");
          if (titleLine) {
            const offChip = titleLine.querySelector(".chip.off-chip");
            if (next) {
              if (offChip) offChip.remove();
            } else if (!offChip) {
              const chip = document.createElement("span");
              chip.className = "chip off-chip";
              chip.textContent = "Off";
              titleLine.appendChild(chip);
            }
          }
          post({ type: "internal", action: "toggleExtension", id: id, enabled: next });
        } else if (act === "ext-options") {
          post({ type: "internal", action: "openExtensionPage", url: row.getAttribute("data-options-url") });
        } else if (act === "ext-popup") {
          post({ type: "internal", action: "openExtensionPage", url: row.getAttribute("data-popup-url") });
        } else if (act === "ext-remove") {
          animateOutAndPost(row, { type: "internal", action: "removeExtension", id: id });
        }
        return;
      }
      if (act === "open-new") post({ type: "internal", action: "open", url: row.getAttribute("data-url"), newTab: true });
      else if (act === "delete") animateOutAndPost(row, { type: "internal", action: "deleteHistory", id: id });
      else if (act === "remove") animateOutAndPost(row, { type: "internal", action: "removeBookmark", id: id });
      else if (act === "remove-dl") animateOutAndPost(row, { type: "internal", action: "removeDownload", id: id });
      else if (act === "cancel-dl") {
        post({ type: "internal", action: "cancelDownload", id: id });
        const chip = row.querySelector(".chip.live");
        if (chip) { chip.className = "chip"; chip.textContent = "Cancelling…"; }
      } else if (act === "open-dl") post({ type: "internal", action: "openDownload", id: id });
      else if (act === "show-dl") post({ type: "internal", action: "showDownload", id: id });
      return;
    }
    if (kind === "downloads" || kind === "extensions") return;
    post({ type: "internal", action: "open", url: row.getAttribute("data-url") });
  });

  els.list.addEventListener("dblclick", function (e) {
    const row = e.target.closest(".row");
    if (!row || e.target.closest("[data-act]")) return;
    const kind = row.getAttribute("data-kind");
    if (kind === "downloads") {
      post({ type: "internal", action: "openDownload", id: row.getAttribute("data-id") });
    } else if (kind === "extensions") {
      const url = row.getAttribute("data-options-url") || row.getAttribute("data-popup-url");
      if (url) post({ type: "internal", action: "openExtensionPage", url: url });
    }
  });

  els.list.addEventListener("keydown", function (e) {
    const row = e.target.closest(".row");
    if (!row || e.target !== row) return;
    const kind = row.getAttribute("data-kind");
    if (kind === "extensions") {
      if (e.key === "Enter" || e.key === " ") {
        e.preventDefault();
        const sw = row.querySelector('[data-act="ext-toggle"]');
        if (sw) sw.click();
      } else if (e.key === "Delete" || e.key === "Backspace") {
        e.preventDefault();
        animateOutAndPost(row, { type: "internal", action: "removeExtension", id: row.getAttribute("data-id") });
      }
      return;
    }
    if (e.key === "Enter" || e.key === " ") {
      e.preventDefault();
      if (kind === "downloads") post({ type: "internal", action: "openDownload", id: row.getAttribute("data-id") });
      else post({ type: "internal", action: "open", url: row.getAttribute("data-url") });
    } else if (e.key === "Delete" || e.key === "Backspace") {
      e.preventDefault();
      const id = row.getAttribute("data-id");
      const act = kind === "bookmarks" ? "removeBookmark" : kind === "downloads" ? "removeDownload" : "deleteHistory";
      animateOutAndPost(row, { type: "internal", action: act, id: id });
    }
  });

  els.emptyActions.addEventListener("click", function (e) {
    const btn = e.target.closest("[data-empty]");
    if (!btn) return;
    const kind = btn.getAttribute("data-empty");
    if (kind === "clear-filter") els.filterX.click();
    else if (kind === "to-bookmarks") { location.hash = "bookmarks"; onSectionChange("bookmarks"); }
    else if (kind === "to-history") { location.hash = "history"; onSectionChange("history"); }
    else if (kind === "open-folder") post({ type: "internal", action: "openDownloadsFolder" });
  });

  // ── extensions toolbar ────────────────────────────────────────
  let extBusy = false;
  function setExtStatus(kind, text) {
    if (kind === "hide" || !text) {
      els.extStatus.hidden = true;
      els.extStatus.innerHTML = "";
      els.extStatus.className = "ext-status";
      return;
    }
    els.extStatus.hidden = false;
    els.extStatus.className = "ext-status " + (kind === "ok" ? "ok" : kind === "error" ? "error" : "");
    const ico = kind === "busy" ? '<span class="spinner"></span>' : I(kind === "ok" ? "check" : "alert");
    els.extStatus.innerHTML = ico + "<span>" + esc(text) + "</span>";
  }
  function setExtBusy(busy, text) {
    extBusy = !!busy;
    els.extInstallBtn.disabled = extBusy;
    els.extFolderBtn.disabled = extBusy;
    els.extArchiveBtn.disabled = extBusy;
    els.extInput.disabled = extBusy;
    if (extBusy) setExtStatus("busy", text || "Working…");
  }
  function installFromInput() {
    if (extBusy) return;
    const value = els.extInput.value.trim();
    if (!value) {
      setExtStatus("error", "Paste a Chrome Web Store link or a 32-character extension ID.");
      els.extInput.focus();
      return;
    }
    setExtBusy(true, "Installing from the Chrome Web Store…");
    post({ type: "internal", action: "installStore", input: value });
  }
  els.extInstallBtn.addEventListener("click", installFromInput);
  els.extInput.addEventListener("keydown", function (e) {
    if (e.key === "Enter") { e.preventDefault(); installFromInput(); }
    else if (e.key === "Escape") {
      if (els.extInput.value) els.extInput.value = "";
      if (!extBusy) setExtStatus("hide");
    }
  });
  els.extFolderBtn.addEventListener("click", function () {
    if (extBusy) return;
    setExtStatus("busy", "Choose an unpacked extension folder in the dialog…");
    post({ type: "internal", action: "installFolder" });
  });
  els.extArchiveBtn.addEventListener("click", function () {
    if (extBusy) return;
    setExtStatus("busy", "Choose a .zip or .crx package in the dialog…");
    post({ type: "internal", action: "installArchive" });
  });
  function handleExtResult(msg) {
    setExtBusy(false);
    const ok = !!msg.ok;
    const action = msg.action || "";
    const text = msg.message || "";
    if (ok) {
      if (action === "install") { els.extInput.value = ""; setExtStatus("ok", text); }
      else if (action === "remove") setExtStatus("ok", text);
      else if (action === "toggle" || action === "dismiss") setExtStatus("hide");
    } else {
      setExtStatus("error", text || "Something went wrong.");
    }
  }

  // ── host payload ──────────────────────────────────────────────
  let pendingProgressTick = 0;
  function applyPayload(msg) {
    const incoming = SECTIONS[msg.section] ? msg.section : "history";
    const sameSection = incoming === section && loaded;
    section = incoming;
    total = Number(msg.total != null ? msg.total : (msg.items || []).length) || 0;
    sectionCounts[section] = total || (msg.items || []).length;
    if (section === "downloads") { folder = msg.folder || ""; updateTabCounts(); }

    const nextItems = Array.isArray(msg.items) ? msg.items : [];
    const nextSig = section + "|" + nextItems.map(function (x) {
      return x.id + ":" + x.state + ":" + (x.canOpen ? 1 : 0) + ":" + (x.enabled == null ? "" : x.enabled ? 1 : 0) + ":" + (x.fileName || x.title || x.name || "") + ":" + (x.version || "");
    }).join(",");

    const isPatchOnly = sameSection && section === "downloads" && nextSig === signature && !query;

    items = nextItems;
    signature = nextSig;
    loaded = true;
    selectTab(section);
    applyHeader();
    updateTabCounts();

    if (isPatchOnly) {
      // live progress: update bars/status in place, don't restart row animations
      patchDownloads(items.filter(matches));
      if (items.length) els.clearBtn.hidden = true;
      return;
    }

    // reset scroll on section switch only
    if (!sameSection) window.scrollTo({ top: 0, behavior: window.NX.reducedMotion() ? "auto" : "smooth" });
    renderList(true);
    requestAnimationFrame(positionGlider);
  }

  function updateTabCounts() {
    [["history", "tabHistory"], ["bookmarks", "tabBookmarks"], ["downloads", "tabDownloads"], ["extensions", "tabExtensions"]].forEach(function (pair) {
      const tab = document.getElementById(pair[1]);
      if (!tab) return;
      let badge = tab.querySelector(".seg-count");
      const n = sectionCounts[pair[0]];
      if (n == null) { if (badge) badge.remove(); return; }
      if (!badge) {
        badge = document.createElement("span");
        badge.className = "seg-count";
        tab.appendChild(badge);
        const st = document.createElement("style");
        st.textContent = ".seg-count{font-family:var(--mono);font-size:9.5px;font-weight:500;opacity:.72;margin-left:1px;letter-spacing:.02em}";
        document.head.appendChild(st);
      }
      badge.textContent = Number(n).toLocaleString();
    });
  }

  window.NX.onMessage(function (msg) {
    if (!msg || typeof msg !== "object") return;
    if (msg.type === "theme") window.NX.applyTheme(msg);
    else if (msg.type === "internal") applyPayload(msg);
    else if (msg.type === "extResult") handleExtResult(msg);
  });

  // keyboard shortcut hint for section switching: Ctrl+1/2/3/4
  document.addEventListener("keydown", function (e) {
    if ((e.ctrlKey || e.metaKey) && !e.shiftKey && !e.altKey) {
      if (e.key === "1" || e.key === "2" || e.key === "3" || e.key === "4") {
        e.preventDefault();
        const order = ["history", "bookmarks", "downloads", "extensions"];
        const s = order[Number(e.key) - 1];
        if (s !== section) { location.hash = s; onSectionChange(s); }
      }
    }
  });

  // ── boot ──────────────────────────────────────────────────────
  document.title = SECTIONS[section].title + " — Noxium";
  selectTab(section);
  applyHeader();
  if (document.fonts && document.fonts.ready) document.fonts.ready.then(positionGlider);
  window.addEventListener("load", positionGlider);
  post({ type: "ready", page: "internal", section: section });
})();
