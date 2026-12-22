/* Noxium new tab - the time teller. Nothing else. */
(function () {
  "use strict";
  const NX = window.NX;
  const $ = function (s) { return document.querySelector(s); };

  const hh = $("#hh"), mm = $("#mm"), clockEl = $("#clock"), meridiem = $("#meridiem");
  const dateLine = $("#dateLine"), greeting = $("#greeting"), daybarFill = $("#daybarFill");
  let lastMinute = -1;

  function tickClock() {
    const now = new Date();
    const h24 = now.getHours();
    const h12 = h24 % 12 || 12;
    const m = now.getMinutes();
    const nh = String(h12).padStart(2, "0");
    const nm = String(m).padStart(2, "0");
    if (hh.textContent !== nh) hh.textContent = nh;
    if (mm.textContent !== nm) {
      mm.textContent = nm;
      if (lastMinute !== -1 && !NX.reducedMotion()) {
        clockEl.classList.remove("tick");
        void clockEl.offsetWidth;
        clockEl.classList.add("tick");
      }
    }
    if (lastMinute !== m || !meridiem.textContent) {
      meridiem.textContent = h24 < 12 ? "AM" : "PM";
      dateLine.textContent = now.toLocaleDateString([], { weekday: "long", month: "long", day: "numeric" });
      greeting.textContent = h24 >= 5 && h24 < 12 ? "Good morning"
        : h24 >= 12 && h24 < 17 ? "Good afternoon"
        : h24 >= 17 && h24 < 22 ? "Good evening" : "Good night";
    }
    lastMinute = m;
    const mins = h24 * 60 + m + now.getSeconds() / 60;
    const pct = Math.max(0.6, Math.min(100, (mins / 1440) * 100));
    daybarFill.style.width = pct.toFixed(2) + "%";
  }

  tickClock();
  setInterval(tickClock, 1000);

  // host messages: theme updates only
  NX.onMessage(function (msg) {
    if (!msg || typeof msg !== "object") return;
    if (msg.type === "theme") NX.applyTheme(msg);
  });

  // tell the host the page is alive so it can push the current theme
  NX.post({ type: "ready", page: "newtab" });
})();
