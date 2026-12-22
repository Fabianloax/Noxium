namespace Noxium;

/// <summary>
/// Script injected into every page (main frame) before any page script runs.
/// It forwards browser shortcuts, Shift+click Glance, middle-click new tab, reading progress,
/// and implements the reading-mode overlay.
/// </summary>
public static class Bridge
{
    public const string Js = """
(function () {
  if (window.__noxBridge) return;
  window.__noxBridge = true;
  var isTop = false;
  try { isTop = window.top === window; } catch (e) { isTop = false; }
  function post(m) { try { if (window.chrome && chrome.webview) chrome.webview.postMessage(m); } catch (e) {} }

  // Tell pages that honour Global Privacy Control that we send the signal.
  try {
    if (!('globalPrivacyControl' in navigator)) {
      Object.defineProperty(navigator, 'globalPrivacyControl', { get: function () { return true; }, configurable: true });
    }
  } catch (e) {}

  // ───────────────────────── keyboard shortcuts ─────────────────────────
  window.addEventListener('keydown', function (e) {
    if (!isTop) return;
    if (e.defaultPrevented) return;
    var c = e.ctrlKey || e.metaKey, a = e.altKey, s = e.shiftKey, k = e.key, code = e.code || '';
    if (k === 'Escape' || code === 'Escape') {
      if (window.__noxReader && window.__noxReader.isOpen()) { e.preventDefault(); window.__noxReader.exit(); return; }
      post({ type: 'key', key: k, code: code, ctrl: c, shift: s, alt: a });
      return;
    }
    var send = false;
    if (c && !a) {
      if (!s && /^Key[KTWDFRHJPL]$/.test(code)) send = true;
      else if (code === 'Comma' && !s) send = true;
      else if (s && /^Key[TRSNBOM]$/.test(code)) send = true;
      else if (s && (code === 'Delete' || code === 'Backspace')) send = true;
      else if (code === 'Tab') send = true;
      else if (!s && /^Digit[1-9]$/.test(code)) send = true;
      else if (!s && (code === 'Equal' || code === 'NumpadAdd' || code === 'Minus' || code === 'NumpadSubtract' || code === 'Digit0' || code === 'Numpad0')) send = true;
    } else if (a && !c) {
      if (code === 'KeyD' && !s) send = true;
      else if ((code === 'ArrowLeft' || code === 'ArrowRight') && !s) send = true;
      else if (code === 'KeyN' && s) send = true;
    } else if (!c && !a) {
      if (code === 'F3' || code === 'F5' || code === 'F12') send = true;
    }
    if (send) {
      post({ type: 'key', key: k, code: code, ctrl: c, shift: s, alt: a });
      e.preventDefault();
      e.stopPropagation();
    }
  }, true);

  // ───────────────────────── link gestures ─────────────────────────
  window.addEventListener('click', function (e) {
    if (!isTop || e.defaultPrevented) return;
    var a = e.target && e.target.closest ? e.target.closest('a[href]') : null;
    if (!a) return;
    if (e.shiftKey && !e.ctrlKey && !e.altKey && !e.metaKey) {
      var href = a.href || '';
      if (!/^https?:/i.test(href)) return;
      if (a.hasAttribute('download')) return;
      if (a.closest('[data-noxium]')) return;
      e.preventDefault();
      e.stopPropagation();
      post({ type: 'glance', url: href });
    }
  }, true);

  window.addEventListener('auxclick', function (e) {
    if (!isTop || e.button !== 1) return;
    var a = e.target && e.target.closest ? e.target.closest('a[href]') : null;
    if (!a) return;
    var href = a.href || '';
    if (!/^https?:/i.test(href)) return;
    if (a.closest('[data-noxium]')) return;
    e.preventDefault();
    e.stopPropagation();
    post({ type: 'openTab', url: href, background: true });
  }, true);

  // ───────────────────────── reading progress ─────────────────────────
  var lastProg = -1, ticking = false;
  function sendProgress() {
    ticking = false;
    if (!isTop) return;
    var doc = document.documentElement, body = document.body;
    var sh = Math.max(doc ? doc.scrollHeight : 0, body ? body.scrollHeight : 0);
    var vh = window.innerHeight || (doc ? doc.clientHeight : 0) || 0;
    var top = window.scrollY || (doc ? doc.scrollTop : 0) || 0;
    var max = sh - vh;
    var p = max > 48 ? Math.min(1, Math.max(0, top / max)) : 0;
    if (Math.abs(p - lastProg) > 0.004) {
      lastProg = p;
      post({ type: 'progress', v: Math.round(p * 1000) / 1000 });
    }
  }
  window.addEventListener('scroll', function () {
    if (!ticking) { ticking = true; requestAnimationFrame(sendProgress); }
  }, { passive: true, capture: true });
  window.addEventListener('resize', function () { requestAnimationFrame(sendProgress); }, { passive: true });

  // ───────────────────────── reading mode ─────────────────────────
  var R = { open: false, root: null, styleEl: null, scroller: null, bar: null, pct: null, step: 0, serif: true, prevOverflow: '' };
  var BASE = 20;

  function pickArticle() {
    var sels = ['article', 'main', '[role="main"]', '[itemprop="articleBody"]', '#mw-content-text', '.mw-parser-output',
      '.markdown-body', '.post-content', '.entry-content', '.article-content', '.article-body', '.story-body',
      '.post-body', '.content-body', '#article-body', '.post', '.entry', '#content', '.content'];
    var nodes = [];
    sels.forEach(function (s) {
      try { document.querySelectorAll(s).forEach(function (n) { if (nodes.indexOf(n) < 0) nodes.push(n); }); } catch (e) {}
    });
    if (!nodes.length && document.body) nodes.push(document.body);
    var best = null, bestScore = 0;
    nodes.forEach(function (n) {
      if (n.closest && n.closest('#__nox-reader')) return;
      var ps = n.querySelectorAll('p');
      var len = 0, lnk = 0;
      for (var i = 0; i < ps.length && i < 240; i++) {
        var t = (ps[i].innerText || '').trim();
        len += t.length;
        var la = ps[i].querySelectorAll('a');
        var lt = 0;
        for (var j = 0; j < la.length; j++) lt += (la[j].innerText || '').length;
        lnk += lt;
      }
      if (len < 180) return;
      var score = len + ps.length * 35 - (len > 0 ? (lnk / len) * 420 : 0);
      if (score > bestScore) { bestScore = score; best = n; }
    });
    return best;
  }

  function cleanContent(article) {
    var clone = article.cloneNode(true);
    var kill = 'script,style,noscript,iframe,svg,canvas,form,input,button,select,textarea,nav,aside,footer,header,template,video,audio,object,embed,dialog,' +
      '[aria-hidden="true"],[role="navigation"],[role="complementary"],[role="banner"],[role="contentinfo"],[role="dialog"],[role="search"],' +
      '[class*="advert"],[id*="advert"],[class*="newsletter"],[class*="related-"],[class*="share-"],[class*="social"],[class*="comments"],[id*="comments"],' +
      '[class*="cookie"],[class*="promo"],[class*="sidebar"],[class*="breadcrumb"],[class*="paywall"],[class*="subscribe"]';
    try { clone.querySelectorAll(kill).forEach(function (n) { if (n.parentNode) n.parentNode.removeChild(n); }); } catch (e) {}
    try { clone.querySelectorAll('#__nox-reader, #__nox-reader-style').forEach(function (n) { n.remove(); }); } catch (e) {}
    try { var h1 = clone.querySelector('h1'); if (h1) h1.remove(); } catch (e) {}
    var keep = { A: 1, IMG: 1, BR: 1, HR: 1, CODE: 1, PRE: 1, BLOCKQUOTE: 1, UL: 1, OL: 1, LI: 1, P: 1, H2: 1, H3: 1, H4: 1, H5: 1, H6: 1,
      STRONG: 1, EM: 1, B: 1, I: 1, U: 1, S: 1, TABLE: 1, THEAD: 1, TBODY: 1, TR: 1, TH: 1, TD: 1, FIGURE: 1, FIGCAPTION: 1, SPAN: 1, DIV: 1,
      SECTION: 1, ARTICLE: 1, MAIN: 1, SUP: 1, SUB: 1, MARK: 1, DEL: 1, INS: 1, DL: 1, DT: 1, DD: 1, ABBR: 1, TIME: 1, KBD: 1 };
    var all = clone.querySelectorAll('*');
    for (var i = 0; i < all.length; i++) {
      var el = all[i];
      var tag = el.tagName;
      if (!keep[tag]) {
        if (/^(FONT|CENTER|SMALL|BIG|TT)$/.test(tag)) {
          while (el.firstChild) el.parentNode.insertBefore(el.firstChild, el);
          el.parentNode.removeChild(el);
        }
        continue;
      }
      var href = el.getAttribute('href') || '';
      var imgSrc = el.getAttribute('src') || el.getAttribute('data-src') || el.getAttribute('data-original') || el.getAttribute('data-lazy-src') || '';
      var alt = el.getAttribute('alt') || '';
      var attrs = Array.prototype.slice.call(el.attributes);
      for (var a = 0; a < attrs.length; a++) { try { el.removeAttribute(attrs[a].name); } catch (e) {} }
      if (tag === 'A') {
        try {
          var abs = new URL(href, location.href).href;
          if (/^https?:/i.test(abs)) { el.setAttribute('href', abs); el.setAttribute('target', '_blank'); el.setAttribute('rel', 'noopener noreferrer'); }
        } catch (e) {}
      } else if (tag === 'IMG') {
        try {
          var isrc = new URL(imgSrc, location.href).href;
          if (/^(https?:|data:image\/)/i.test(isrc)) {
            el.setAttribute('src', isrc);
            el.setAttribute('alt', alt);
            el.setAttribute('loading', 'lazy');
          } else { el.remove(); }
        } catch (e) { el.remove(); }
      }
    }
    // unwrap non-content leftovers that are not allowed
    var junk = clone.querySelectorAll('script,style,noscript,iframe,svg,canvas,form,input,button,select,textarea,video,audio,object,embed');
    junk.forEach(function (n) { n.remove(); });
    // remove empty blocks
    var elems = clone.querySelectorAll('p,div,section,li,span,h2,h3,h4,h5,h6,blockquote,figure,ul,ol');
    for (var j = elems.length - 1; j >= 0; j--) {
      var e2 = elems[j];
      if (e2.querySelector('img,hr,br,pre,table')) continue;
      if ((e2.textContent || '').replace(/\s+/g, '').length === 0) e2.remove();
    }
    return clone.innerHTML;
  }

  function esc(s) {
    return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
      return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c];
    });
  }

  var UI = '"Segoe UI Variable Text","Segoe UI",system-ui,-apple-system,sans-serif';
  var STYLE = [
    '#__nox-reader{position:fixed;inset:0;z-index:2147483646;background:var(--nxr-bg);color:var(--nxr-text);overflow:hidden;font-family:var(--nxr-font);text-align:left;line-height:1.75;font-weight:400;letter-spacing:normal;text-transform:none;-webkit-font-smoothing:antialiased;}',
    '#__nox-reader *{box-sizing:border-box;}',
    '#__nox-reader .nxr-bar{position:absolute;top:0;left:0;right:0;height:52px;display:flex;align-items:center;gap:8px;padding:0 16px;background:var(--nxr-bg);border-bottom:1px solid var(--nxr-border);z-index:5;font-family:' + UI + ';}',
    '#__nox-reader .nxr-logo{width:22px;height:22px;border-radius:6px;background:var(--nxr-accent);color:var(--nxr-accentText);font-weight:700;font-family:' + UI + ';font-size:12px;display:flex;align-items:center;justify-content:center;line-height:1;}',
    '#__nox-reader .nxr-label{font-size:12px;letter-spacing:.01em;color:var(--nxr-muted);font-weight:600;margin-left:2px;}',
    '#__nox-reader .nxr-sp{flex:1;}',
    '#__nox-reader .nxr-pct{font-family:"JetBrains Mono",ui-monospace,monospace;font-size:10.5px;color:var(--nxr-muted);margin-right:8px;min-width:34px;text-align:right;}',
    '#__nox-reader .nxr-btn{appearance:none;border:1px solid var(--nxr-border);background:var(--nxr-panel);color:var(--nxr-text);font:600 12px ' + UI + ';height:28px;padding:0 10px;border-radius:6px;cursor:pointer;white-space:nowrap;}',
    '#__nox-reader .nxr-btn:hover{background:var(--nxr-hover,var(--nxr-panel));border-color:var(--nxr-border);}',
    '#__nox-reader .nxr-prog{position:absolute;left:0;top:0;height:2px;background:var(--nxr-accent);width:0;z-index:6;border-radius:0 2px 2px 0;}',
    '#__nox-reader .nxr-scroll{position:absolute;inset:0;overflow-y:auto;overflow-x:hidden;scroll-behavior:auto;}',
    '#__nox-reader .nxr-scroll::-webkit-scrollbar{width:10px;}',
    '#__nox-reader .nxr-scroll::-webkit-scrollbar-thumb{background:var(--nxr-border);border-radius:8px;border:3px solid var(--nxr-bg);}',
    '#__nox-reader .nxr-article{max-width:700px;margin:0 auto;padding:96px 28px 160px;}',
    '#__nox-reader .nxr-kicker{font:700 11px ' + UI + ';letter-spacing:.12em;text-transform:uppercase;color:var(--nxr-accent);margin-bottom:14px;}',
    '#__nox-reader .nxr-title{font:650 calc(var(--nxr-size) * 1.95)/1.2 var(--nxr-titleFont);letter-spacing:-0.02em;margin:0 0 14px;color:var(--nxr-text);}',
    '#__nox-reader .nxr-dek{font-size:calc(var(--nxr-size) * 1.04);line-height:1.55;color:var(--nxr-muted);margin:0 0 26px;font-weight:400;}',
    '#__nox-reader .nxr-rule{height:1px;background:var(--nxr-border);margin:0 0 32px;border:0;}',
    '#__nox-reader .nxr-body{font-size:var(--nxr-size);}',
    '#__nox-reader .nxr-body p{margin:0 0 1.3em;color:var(--nxr-body);}',
    '#__nox-reader .nxr-body h2{font:650 calc(var(--nxr-size) * 1.4)/1.3 var(--nxr-titleFont);letter-spacing:-0.012em;margin:1.8em 0 .6em;color:var(--nxr-text);}',
    '#__nox-reader .nxr-body h3,#__nox-reader .nxr-body h4,#__nox-reader .nxr-body h5{font:650 calc(var(--nxr-size) * 1.16)/1.35 var(--nxr-titleFont);letter-spacing:-0.008em;margin:1.5em 0 .5em;color:var(--nxr-text);}',
    '#__nox-reader .nxr-body a{color:var(--nxr-accent);text-decoration:underline;text-decoration-thickness:1px;text-underline-offset:3px;}',
    '#__nox-reader .nxr-body img{max-width:100%;height:auto;border-radius:8px;margin:1.4em 0;display:block;background:var(--nxr-panel);}',
    '#__nox-reader .nxr-body figure{margin:1.5em 0;}',
    '#__nox-reader .nxr-body figcaption{font-size:.76em;color:var(--nxr-muted);margin-top:.5em;line-height:1.5;}',
    '#__nox-reader .nxr-body blockquote{margin:1.5em 0;padding:.15em 0 .15em 1.2em;border-left:2px solid var(--nxr-accent);color:var(--nxr-muted);font-style:italic;}',
    '#__nox-reader .nxr-body pre{background:var(--nxr-panel);border:1px solid var(--nxr-border);border-radius:8px;padding:14px;overflow:auto;font:500 .8em/1.6 "JetBrains Mono",ui-monospace,monospace;margin:1.4em 0;}',
    '#__nox-reader .nxr-body code{font-family:"JetBrains Mono",ui-monospace,monospace;font-size:.86em;background:var(--nxr-panel);padding:.1em .35em;border-radius:4px;}',
    '#__nox-reader .nxr-body pre code{background:transparent;padding:0;font-size:1em;}',
    '#__nox-reader .nxr-body ul,#__nox-reader .nxr-body ol{padding-left:1.4em;margin:0 0 1.3em;}',
    '#__nox-reader .nxr-body li{margin:.4em 0;color:var(--nxr-body);}',
    '#__nox-reader .nxr-body hr{border:0;height:1px;background:var(--nxr-border);margin:2em 0;}',
    '#__nox-reader .nxr-body table{width:100%;border-collapse:collapse;margin:1.4em 0;font-size:.86em;display:block;overflow-x:auto;}',
    '#__nox-reader .nxr-body th,#__nox-reader .nxr-body td{border:1px solid var(--nxr-border);padding:8px 10px;text-align:left;vertical-align:top;}',
    '#__nox-reader .nxr-body sup{font-size:.7em;vertical-align:super;line-height:0;}',
    '#__nox-reader .nxr-foot{margin-top:56px;padding-top:22px;border-top:1px solid var(--nxr-border);font:400 12px ' + UI + ';color:var(--nxr-muted);display:flex;gap:10px;align-items:center;flex-wrap:wrap;}',
    '#__nox-reader .nxr-foot b{color:var(--nxr-text);font-weight:600;}',
    '@media (max-width:680px){#__nox-reader .nxr-article{padding:84px 20px 116px;}#__nox-reader .nxr-label{display:none;}}'
  ].join('\n');

  function applyTypo() {
    if (!R.root) return;
    var serif = R.serif;
    R.root.style.setProperty('--nxr-size', (BASE + R.step * 1.5) + 'px');
    R.root.style.setProperty('--nxr-font', serif ? "Georgia, 'Iowan Old Style', 'Palatino Linotype', 'Book Antiqua', 'Times New Roman', serif" : UI);
    R.root.style.setProperty('--nxr-titleFont', serif ? "'Segoe UI Variable Display','Segoe UI',system-ui,sans-serif" : "'Segoe UI Variable Display','Segoe UI Variable Text','Segoe UI',system-ui,sans-serif");
    var b = R.root.querySelector('[data-act="serif"]');
    if (b) b.textContent = serif ? 'Sans' : 'Serif';
  }

  function exit(notify) {
    if (!R.open) return;
    try { if (R.root && R.root.parentNode) R.root.parentNode.removeChild(R.root); } catch (e) {}
    try { if (R.styleEl && R.styleEl.parentNode) R.styleEl.parentNode.removeChild(R.styleEl); } catch (e) {}
    try { document.documentElement.style.overflow = R.prevOverflow; } catch (e) {}
    R.open = false; R.root = null; R.styleEl = null; R.scroller = null; R.bar = null; R.pct = null;
    if (notify) post({ type: 'readerExited' });
  }

  function enter(opts) {
    opts = opts || {};
    try {
      if (R.open) exit(false);
      var host = (document.querySelector('#__nox-reader'));
      if (host) host.remove();
      var article = pickArticle();
      if (!article) return { ok: false, reason: 'none' };
      var html = cleanContent(article);
      var probe = document.createElement('div');
      probe.innerHTML = html;
      var plain = (probe.textContent || '').replace(/\s+/g, ' ').trim();
      if (plain.length < 280) return { ok: false, reason: 'short' };
      var words = plain.split(/\s+/).length;
      var mins = Math.max(1, Math.round(words / 220));
      var h1 = document.querySelector('article h1, main h1, h1');
      var title = (h1 && (h1.innerText || '').trim()) || (document.title || '').split(/\s[|\-–—]\s/)[0] || location.hostname;
      if (title.length > 180) title = title.slice(0, 180) + '…';
      var dm = document.querySelector('meta[name="description"], meta[property="og:description"]');
      var dek = dm ? (dm.getAttribute('content') || '').trim() : '';
      if (dek.length > 260) dek = dek.slice(0, 260) + '…';
      if (dek && dek.toLowerCase() === title.toLowerCase()) dek = '';
      var site = location.hostname.replace(/^www\./, '');

      R.step = typeof opts.step === 'number' ? Math.max(-4, Math.min(8, opts.step)) : 0;
      R.serif = opts.serif !== false; R.open = true;
      R.prevOverflow = document.documentElement.style.overflow;
      document.documentElement.style.overflow = 'hidden';

      var styleEl = document.createElement('style');
      styleEl.id = '__nox-reader-style';
      styleEl.textContent = STYLE;
      (document.head || document.documentElement).appendChild(styleEl);
      R.styleEl = styleEl;

      var root = document.createElement('div');
      root.id = '__nox-reader';
      root.setAttribute('data-noxium', 'reader');
      root.setAttribute('role', 'dialog');
      root.setAttribute('aria-label', 'Reading mode');
      root.style.setProperty('--nxr-bg', opts.bg || '#FFFFFF');
      root.style.setProperty('--nxr-text', opts.text || '#1F1F1F');
      root.style.setProperty('--nxr-body', opts.body || opts.text || '#1F1F1F');
      root.style.setProperty('--nxr-muted', opts.muted || '#5F6368');
      root.style.setProperty('--nxr-accent', opts.accent || '#3551D2');
      root.style.setProperty('--nxr-accentText', opts.accentText || '#FFFFFF');
      root.style.setProperty('--nxr-panel', opts.panel || '#FFFFFF');
      root.style.setProperty('--nxr-hover', opts.fillHover || '#F3F4F6');
      root.style.setProperty('--nxr-border', opts.border || '#E9E9E9');

      root.innerHTML =
        '<div class="nxr-prog"></div>' +
        '<div class="nxr-bar">' +
          '<div class="nxr-logo">N</div><span class="nxr-label">Reading mode</span>' +
          '<span class="nxr-sp"></span>' +
          '<span class="nxr-pct">0%</span>' +
          '<button class="nxr-btn" data-act="smaller" title="Smaller text">A−</button>' +
          '<button class="nxr-btn" data-act="larger" title="Larger text">A+</button>' +
          '<button class="nxr-btn" data-act="serif" title="Switch typeface">Sans</button>' +
          '<button class="nxr-btn" data-act="exit" title="Exit reading mode (Esc)">Close &nbsp;Esc</button>' +
        '</div>' +
        '<div class="nxr-scroll">' +
          '<article class="nxr-article">' +
            '<div class="nxr-kicker">' + esc(site) + ' &nbsp;·&nbsp; ' + mins + ' min read</div>' +
            '<h1 class="nxr-title">' + esc(title) + '</h1>' +
            (dek ? '<p class="nxr-dek">' + esc(dek) + '</p>' : '') +
            '<hr class="nxr-rule">' +
            '<div class="nxr-body">' + html + '</div>' +
            '<div class="nxr-foot"><b>Noxium</b><span>Reading mode strips the page down to the words. Links open in a new tab.</span></div>' +
          '</article>' +
        '</div>';
      (document.body || document.documentElement).appendChild(root);
      R.root = root;
      R.scroller = root.querySelector('.nxr-scroll');
      R.bar = root.querySelector('.nxr-prog');
      R.pct = root.querySelector('.nxr-pct');
      applyTypo();
      root.addEventListener('click', function (e) {
        var btn = e.target && e.target.closest ? e.target.closest('[data-act]') : null;
        if (!btn) return;
        var act = btn.getAttribute('data-act');
        if (act === 'exit') { e.preventDefault(); exit(true); }
        else if (act === 'smaller') { R.step = Math.max(-4, R.step - 1); applyTypo(); post({ type: 'readerPref', step: R.step, serif: R.serif }); }
        else if (act === 'larger') { R.step = Math.min(8, R.step + 1); applyTypo(); post({ type: 'readerPref', step: R.step, serif: R.serif }); }
        else if (act === 'serif') { R.serif = !R.serif; applyTypo(); post({ type: 'readerPref', step: R.step, serif: R.serif }); }
      });
      var onScroll = function () {
        if (!R.open || !R.scroller) return;
        var max = R.scroller.scrollHeight - R.scroller.clientHeight;
        var p = max > 8 ? Math.min(1, Math.max(0, R.scroller.scrollTop / max)) : 0;
        R.bar.style.width = (p * 100).toFixed(1) + '%';
        R.pct.textContent = Math.round(p * 100) + '%';
      };
      R.scroller.addEventListener('scroll', onScroll, { passive: true });
      R.scroller.scrollTop = 0;
      onScroll();
      return { ok: true, title: title, words: words };
    } catch (err) {
      try { exit(false); } catch (e) {}
      return { ok: false, reason: 'error' };
    }
  }

  // ───────────────────────── favicon discovery ─────────────────────────
  // Report the page's declared icon links (absolute URLs) so the host can fetch the site's real
  // icon even when the engine's own favicon database has nothing yet. Top frame, http(s) only.
  (function () {
    if (!isTop) return;
    var proto = '', hostName = '';
    try { proto = location.protocol; hostName = location.hostname; } catch (e) { return; }
    if (proto !== 'http:' && proto !== 'https:') return;
    if (hostName === 'noxium.local') return;
    var sent = null;
    function collect() {
      try {
        var out = [];
        var nodes = document.querySelectorAll('link[rel]');
        for (var i = 0; i < nodes.length && out.length < 6; i++) {
          var rel = (nodes[i].getAttribute('rel') || '').toLowerCase();
          if (!/(^|\s)(icon|apple-touch-icon|apple-touch-icon-precomposed)(\s|$)/.test(rel)) continue;
          var href = nodes[i].href || '';
          if (!href) continue;
          if (/^data:image\//i.test(href)) {
            if (href.length > 150000 || /svg/i.test(href.slice(0, 40))) continue;
          } else if (!/^https?:/i.test(href)) continue;
          if (out.indexOf(href) === -1) out.push(href);
        }
        var sig = out.join('\n');
        if (sig === sent) return;
        sent = sig;
        post({ type: 'faviconLinks', hrefs: out });
      } catch (e) {}
    }
    function arm() {
      collect();
      setTimeout(collect, 1200);
    }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', arm, { once: true });
    else arm();
    window.addEventListener('load', collect, { once: true });
  })();

  window.__noxReader = {
    enter: enter,
    exit: function () { exit(true); },
    isOpen: function () { return R.open; }
  };
})();
""";
}
