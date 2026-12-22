namespace Noxium;

/// <summary>
/// A calm, original Noxium loading veil injected at document start for top-level web pages.
/// It lives in a shadow root with a constructable stylesheet, so page CSS and strict CSP cannot
/// break it. Light by default, follows prefers-color-scheme for dark pages, reveals only if the
/// load takes long enough to notice (no flash on fast pages), fades out on DOMContentLoaded/load
/// and always clears itself after a hard timeout. Never runs on Noxium's own local pages.
/// </summary>
public static class PageLoader
{
    public const string Js = """
(function () {
  'use strict';
  try {
    if (window.__noxVeil) return;
    var isTop = true;
    try { isTop = window.top === window; } catch (e) { isTop = false; }
    if (!isTop) return;
    var proto = location.protocol;
    if (proto !== 'http:' && proto !== 'https:') return;
    var hostName = '';
    try { hostName = location.hostname || ''; } catch (e) {}
    if (hostName === 'noxium.local') return;
    if (/\.pdf$/i.test(location.pathname || '')) return;

    var doc = document;
    try { window.__noxVeil = { on: true }; } catch (e) { return; }

    var css =
      ':host{all:initial}' +
      '.veil{position:fixed;inset:0;z-index:2147483647;display:flex;align-items:center;justify-content:center;' +
        'background:#FFFFFF;opacity:0;transition:opacity 160ms linear;pointer-events:auto;' +
        'font-family:"Segoe UI Variable Text","Segoe UI",system-ui,-apple-system,sans-serif;-webkit-font-smoothing:antialiased}' +
      '@media (prefers-color-scheme: dark){.veil{background:#202124}}' +
      '.veil.in{opacity:1}' +
      '.veil.out{opacity:0;transition:opacity 240ms cubic-bezier(.22,1,.36,1)}' +
      '.veil-stage{display:flex;flex-direction:column;align-items:center;gap:17px;transform:translateY(-2vh)}' +
      '.veil-mark{width:46px;height:46px;filter:drop-shadow(0 10px 18px rgba(41,63,169,.24));' +
        'animation:nv-breathe 2.8s ease-in-out infinite}' +
      '.veil-mark svg{display:block;width:100%;height:100%}' +
      '@media (prefers-color-scheme: dark){.veil-mark{filter:drop-shadow(0 12px 22px rgba(0,0,0,.5)) drop-shadow(0 0 18px rgba(80,106,255,.28))}}' +
      '.veil-bar{position:relative;width:128px;height:2px;border-radius:2px;overflow:hidden;background:rgba(31,31,31,.10)}' +
      '@media (prefers-color-scheme: dark){.veil-bar{background:rgba(255,255,255,.12)}}' +
      '.veil-bar-fill{position:absolute;top:0;left:0;width:38%;height:100%;border-radius:2px;background:#3551D2;' +
        'animation:nv-slide 1.15s cubic-bezier(.45,0,.2,1) infinite}' +
      '@media (prefers-color-scheme: dark){.veil-bar-fill{background:#7087FF}}' +
      '.veil-host{font-size:12px;letter-spacing:.01em;color:#5F6368;max-width:60vw;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}' +
      '@media (prefers-color-scheme: dark){.veil-host{color:#9AA0A6}}' +
      '@keyframes nv-slide{0%{transform:translateX(-110%)}100%{transform:translateX(270%)}}' +
      '@keyframes nv-breathe{0%,100%{transform:scale(1)}50%{transform:scale(1.035)}}' +
      '@media (prefers-reduced-motion: reduce){' +
        '.veil{transition-duration:.01ms}.veil.out{transition-duration:.12ms}' +
        '.veil-mark{animation:none}.veil-bar-fill{animation:none;width:100%;opacity:.5;transform:none}}' +
      '@media print{.veil{display:none}}';

    var label = hostName.replace(/^www\./i, '');
    var host = null, veil = null, shadow = null;
    var revealed = false, finished = false, mounted = false, sawDcl = false;
    var revealTimer = 0, settleTimer = 0, hardTimer = 0;

    function off() { try { window.__noxVeil = { on: false }; } catch (e) {} }
    function clearTimers() {
      clearTimeout(revealTimer);
      clearTimeout(settleTimer);
      clearTimeout(hardTimer);
    }
    function remove() {
      try { if (host && host.parentNode) host.parentNode.removeChild(host); } catch (e) {}
      off();
    }
    function finish() {
      if (finished) return;
      finished = true;
      clearTimers();
      if (!mounted || !veil) { off(); return; }
      if (!revealed) { remove(); return; }
      try { veil.className = 'veil out'; } catch (e) {}
      setTimeout(remove, 300);
    }
    function reveal() {
      if (finished || revealed || sawDcl) return;
      revealed = true;
      if (!veil) return;   // applied when the veil is built
      try { veil.className = 'veil in'; } catch (e) {}
    }
    function settle() {
      sawDcl = true;
      if (finished) return;
      clearTimeout(settleTimer);
      settleTimer = setTimeout(finish, 260);
    }

    function svgEl(name, attrs) {
      var el = doc.createElementNS('http://www.w3.org/2000/svg', name);
      if (attrs) for (var k in attrs) el.setAttribute(k, attrs[k]);
      return el;
    }
    function makeMark() {
      var svg = svgEl('svg', { viewBox: '0 0 64 64', fill: 'none', 'aria-hidden': 'true' });
      var defs = svgEl('defs');
      var grad = svgEl('linearGradient', { id: 'nvSheen', x1: '8', y1: '4', x2: '54', y2: '62', gradientUnits: 'userSpaceOnUse' });
      grad.appendChild(svgEl('stop', { 'stop-color': '#fff', 'stop-opacity': '.26' }));
      grad.appendChild(svgEl('stop', { offset: '.48', 'stop-color': '#fff', 'stop-opacity': '0' }));
      grad.appendChild(svgEl('stop', { offset: '1', 'stop-color': '#0B1020', 'stop-opacity': '.24' }));
      defs.appendChild(grad);
      svg.appendChild(defs);
      svg.appendChild(svgEl('rect', { x: '2', y: '2', width: '60', height: '60', rx: '18', fill: '#3551D2' }));
      svg.appendChild(svgEl('rect', { x: '2', y: '2', width: '60', height: '60', rx: '18', fill: 'url(#nvSheen)' }));
      svg.appendChild(svgEl('path', {
        d: 'M32 14v36M15.2 23.5l33.6 17M48.8 23.5 15.2 41',
        stroke: '#fff', 'stroke-width': '4.4', 'stroke-linecap': 'round'
      }));
      return svg;
    }

    function build() {
      if (finished || mounted) return;
      var root = doc.documentElement;
      if (!root) return;
      var ct = '';
      try { ct = (doc.contentType || '').toLowerCase(); } catch (e) {}
      if (ct.indexOf('html') < 0) { finish(); return; }

      try {
        host = doc.createElement('div');
        host.setAttribute('data-nox-veil', '');
        host.style.cssText = 'position:fixed!important;inset:0!important;width:100%!important;height:100%!important;' +
          'margin:0!important;padding:0!important;border:0!important;background:transparent!important;' +
          'z-index:2147483647!important;display:block!important;';
        try { shadow = host.attachShadow({ mode: 'open' }); } catch (e) { off(); return; }

        veil = doc.createElement('div');
        veil.className = revealed ? 'veil in' : 'veil';
        var stage = doc.createElement('div');
        stage.className = 'veil-stage';
        var mark = doc.createElement('div');
        mark.className = 'veil-mark';
        mark.appendChild(makeMark());
        var bar = doc.createElement('div');
        bar.className = 'veil-bar';
        bar.setAttribute('role', 'progressbar');
        bar.setAttribute('aria-label', label ? 'Loading ' + label : 'Loading');
        var fill = doc.createElement('div');
        fill.className = 'veil-bar-fill';
        bar.appendChild(fill);
        stage.appendChild(mark);
        stage.appendChild(bar);
        if (label) {
          var hostLabel = doc.createElement('div');
          hostLabel.className = 'veil-host';
          hostLabel.textContent = label;
          stage.appendChild(hostLabel);
        }
        veil.appendChild(stage);
        shadow.appendChild(veil);

        var sheetOk = false;
        try {
          if (window.CSSStyleSheet && 'adoptedStyleSheets' in ShadowRoot.prototype) {
            var sheet = new CSSStyleSheet();
            sheet.replaceSync(css);
            shadow.adoptedStyleSheets = [sheet];
            sheetOk = true;
          }
        } catch (e) { sheetOk = false; }
        if (!sheetOk) {
          var st = doc.createElement('style');
          st.textContent = css;
          shadow.insertBefore(st, veil);
        }

        root.appendChild(host);
        mounted = true;
        if (doc.readyState === 'complete' || doc.readyState === 'interactive') settle();
      } catch (e) {
        host = null; veil = null;
        off();
      }
    }

    // Listeners are attached right away so fast pages never reveal the veil.
    doc.addEventListener('DOMContentLoaded', settle, { once: true });
    window.addEventListener('load', finish, { once: true });
    window.addEventListener('pageshow', finish);
    revealTimer = setTimeout(reveal, 120);
    hardTimer = setTimeout(finish, 8000);

    if (doc.documentElement) {
      build();
    } else {
      // At document-start the parser has not created <html> yet. Mount as soon as it exists.
      var mo = null, poll = 0, stopped = false;
      var stopWatch = function () {
        stopped = true;
        try { if (mo) mo.disconnect(); } catch (e) {}
        if (poll) clearInterval(poll);
      };
      var attempt = function () {
        if (stopped) return;
        if (finished) { stopWatch(); return; }
        if (doc.documentElement) { stopWatch(); build(); }
      };
      try {
        mo = new MutationObserver(attempt);
        mo.observe(doc, { childList: true, subtree: true });
      } catch (e) { mo = null; }
      poll = setInterval(attempt, 2);
      setTimeout(function () { stopWatch(); if (!mounted) finish(); }, 1500);
    }

    if (doc.readyState === 'complete') finish();
  } catch (e) { }
})();
""";
}
