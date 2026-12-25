// TURZX ASCT Web viewer: asks the PC once a second for the screen, drawn for exactly this tablet's screen.
"use strict";
(() => {
  const img = document.getElementById("screen");
  const status = document.getElementById("status");
  const bar = document.getElementById("bar");
  const sharpButton = document.getElementById("sharp");
  // Views: the ASCT Mini screen (both/ship/player) and the SC 5.0 pages. Swipe left/right to switch.
  const VIEW = ["both", "ship", "player", "nav", "flight", "perf", "mission"];
  const viewSelect = document.getElementById("view");
  let view = VIEW.includes(localStorage.getItem("view")) ? localStorage.getItem("view") : "both";
  const SHARP = ["high", "medium"], SHARP_TEXT = { high: "{{t:web.page.sharp.high}}", medium: "{{t:web.page.sharp.medium}}" };
  let sharp = SHARP.includes(localStorage.getItem("sharp")) ? localStorage.getItem("sharp") : "high";
  let etag = "", url = "", timer = 0, failures = 0, busy = false, barTimer = 0;

  // The picture is drawn for exactly this screen (real pixels): sharp, and the layout fits its shape.
  // "mittel" asks for a smaller picture (less data on weak Wi-Fi); the browser scales it up.
  function size() {
    const dpr = window.devicePixelRatio || 1;
    const f = sharp === "medium" ? 0.6 : 1;
    return [Math.round(window.innerWidth * dpr * f), Math.round(window.innerHeight * dpr * f)];
  }

  function show(text, corner) {
    if (!text) { status.hidden = true; return; }
    status.textContent = text;
    status.className = corner ? "corner" : "";
    status.hidden = false;
  }

  async function tick() {
    if (busy || document.hidden) return;
    busy = true;
    clearTimeout(timer);
    let wait = 1000;
    try {
      const [w, h] = size();
      // Phones (about 5", short side under 500 CSS pixels): the SC 5.0 pages in their short form.
      const compact = Math.min(window.innerWidth, window.innerHeight) < 500 ? "&c=1" : "";
      const response = await fetch(`/frame.png?v=${view}&w=${w}&h=${h}${compact}`, { cache: "no-cache", credentials: "same-origin" });
      if (response.status === 401) { location.reload(); return; }
      if (response.status === 503) {
        show(response.headers.get("X-ASCT-Full") ? "{{t:web.js.full}}" : "{{t:web.js.preparing}}", !!url);
        wait = 3000;
      } else if (response.ok) {
        failures = 0;
        show("");
        const tag = response.headers.get("ETag") || "";
        if (tag !== etag || !url) {
          const blob = await response.blob();
          const next = URL.createObjectURL(blob);
          await new Promise((resolve) => { img.onload = img.onerror = resolve; img.src = next; });
          if (url) URL.revokeObjectURL(url);
          url = next;
          etag = tag;
        }
      } else {
        wait = 3000;
      }
    } catch {
      failures++;
      if (failures >= 3) show("{{t:page.js.no_connection}}", !!url);
      wait = Math.min(10000, 1000 * failures);
    } finally {
      busy = false;
      if (!document.hidden) timer = setTimeout(tick, wait);
    }
  }

  function again() { etag = ""; tick(); }

  // Tap: show the buttons for a few seconds.
  function toggleBar() {
    bar.hidden = !bar.hidden;
    clearTimeout(barTimer);
    if (!bar.hidden) barTimer = setTimeout(() => { bar.hidden = true; }, 5000);
  }
  img.addEventListener("click", toggleBar);
  status.addEventListener("click", toggleBar);
  bar.addEventListener("click", () => { clearTimeout(barTimer); barTimer = setTimeout(() => { bar.hidden = true; }, 5000); });

  document.getElementById("full").addEventListener("click", () => {
    const el = document.documentElement;
    if (document.fullscreenElement || document.webkitFullscreenElement)
      (document.exitFullscreen || document.webkitExitFullscreen).call(document);
    else if (el.requestFullscreen) el.requestFullscreen().catch(() => {});
    else if (el.webkitRequestFullscreen) el.webkitRequestFullscreen();
  });
  function setView(next) {
    view = next;
    localStorage.setItem("view", view);
    viewSelect.value = view;
    again();
  }
  viewSelect.value = view;
  viewSelect.addEventListener("change", () => setView(VIEW.includes(viewSelect.value) ? viewSelect.value : "both"));

  // Swipe across the picture: next / previous view.
  let touchX = null, touchY = 0;
  img.addEventListener("touchstart", (e) => {
    if (e.touches.length !== 1) { touchX = null; return; }
    touchX = e.touches[0].clientX; touchY = e.touches[0].clientY;
  }, { passive: true });
  img.addEventListener("touchend", (e) => {
    if (touchX === null || e.changedTouches.length !== 1) return;
    const dx = e.changedTouches[0].clientX - touchX, dy = e.changedTouches[0].clientY - touchY;
    touchX = null;
    if (Math.abs(dx) < Math.min(window.innerWidth, window.innerHeight) * 0.15 || Math.abs(dx) < Math.abs(dy) * 1.5) return;
    const step = dx < 0 ? 1 : VIEW.length - 1;
    setView(VIEW[(VIEW.indexOf(view) + step) % VIEW.length]);
  }, { passive: true });
  sharpButton.textContent = "{{t:web.page.sharp}} " + SHARP_TEXT[sharp];
  sharpButton.addEventListener("click", () => {
    sharp = SHARP[(SHARP.indexOf(sharp) + 1) % SHARP.length];
    localStorage.setItem("sharp", sharp);
    sharpButton.textContent = "{{t:web.page.sharp}} " + SHARP_TEXT[sharp];
    again();
  });

  let resizeTimer = 0;
  window.addEventListener("resize", () => { clearTimeout(resizeTimer); resizeTimer = setTimeout(again, 250); });
  document.addEventListener("visibilitychange", () => { if (!document.hidden) again(); else clearTimeout(timer); });

  // Keep the tablet screen on where the browser allows it (needs https on most browsers, so often not).
  async function wake() {
    try { if (navigator.wakeLock && !document.hidden) await navigator.wakeLock.request("screen"); } catch { }
  }
  document.addEventListener("visibilitychange", wake);
  wake();

  show("{{t:page.js.connecting}}");
  tick();
})();
