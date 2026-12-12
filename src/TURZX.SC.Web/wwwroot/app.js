// TURZX SC Web viewer: asks the PC once a second for the screen, in exactly the size this tablet shows it.
"use strict";
(() => {
  const img = document.getElementById("screen");
  const status = document.getElementById("status");
  const bar = document.getElementById("bar");
  const turnButton = document.getElementById("turn");
  const sharpButton = document.getElementById("sharp");
  const SIZE = { tall: [320, 480], wide: [480, 320], ship: [320, 320], player: [240, 320] };
  const VIEW = ["both", "ship", "player"], VIEW_TEXT = { both: "Beides", ship: "Schiff", player: "Spieler" };
  const viewButton = document.getElementById("view");
  let view = VIEW.includes(localStorage.getItem("view")) ? localStorage.getItem("view") : "both";
  const TURN = ["auto", "tall", "wide"], TURN_TEXT = { auto: "Auto", tall: "Hochkant", wide: "Quer" };
  const SHARP = ["high", "medium"], SHARP_TEXT = { high: "hoch", medium: "mittel" };
  let turn = TURN.includes(localStorage.getItem("turn")) ? localStorage.getItem("turn") : "auto";
  let sharp = SHARP.includes(localStorage.getItem("sharp")) ? localStorage.getItem("sharp") : "high";
  let etag = "", url = "", timer = 0, failures = 0, busy = false, barTimer = 0;

  function orientation() {
    if (turn !== "auto") return turn;
    return window.innerWidth > window.innerHeight ? "wide" : "tall";
  }

  // Picture scale so that one picture pixel is one screen pixel (sharp text); "mittel" halves the data.
  function scale(o) {
    const [w, h] = SIZE[view === "both" ? o : view];
    const dpr = window.devicePixelRatio || 1;
    let s = Math.min(window.innerWidth * dpr / w, window.innerHeight * dpr / h);
    if (sharp === "medium") s *= 0.6;
    return Math.max(1, Math.min(6, s)).toFixed(2);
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
      const o = orientation();
      const response = await fetch(`/frame.png?v=${view}&o=${o}&s=${scale(o)}`, { cache: "no-cache", credentials: "same-origin" });
      if (response.status === 401) { location.reload(); return; }
      if (response.status === 503) {
        const text = await response.text();
        show(text.includes("Tablets") ? "Es schauen schon genug Tablets zu. Neuer Versuch gleich …" : "Bild wird vorbereitet …", !!url);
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
      if (failures >= 3) show("Keine Verbindung zum PC …", !!url);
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
  viewButton.textContent = "Ansicht: " + VIEW_TEXT[view];
  viewButton.addEventListener("click", () => {
    view = VIEW[(VIEW.indexOf(view) + 1) % VIEW.length];
    localStorage.setItem("view", view);
    viewButton.textContent = "Ansicht: " + VIEW_TEXT[view];
    again();
  });
  turnButton.textContent = "Ausrichtung: " + TURN_TEXT[turn];
  turnButton.addEventListener("click", () => {
    turn = TURN[(TURN.indexOf(turn) + 1) % TURN.length];
    localStorage.setItem("turn", turn);
    viewButton.textContent = "Ansicht: " + VIEW_TEXT[view];
  viewButton.addEventListener("click", () => {
    view = VIEW[(VIEW.indexOf(view) + 1) % VIEW.length];
    localStorage.setItem("view", view);
    viewButton.textContent = "Ansicht: " + VIEW_TEXT[view];
    again();
  });
  turnButton.textContent = "Ausrichtung: " + TURN_TEXT[turn];
    again();
  });
  sharpButton.textContent = "Schärfe: " + SHARP_TEXT[sharp];
  sharpButton.addEventListener("click", () => {
    sharp = SHARP[(SHARP.indexOf(sharp) + 1) % SHARP.length];
    localStorage.setItem("sharp", sharp);
    sharpButton.textContent = "Schärfe: " + SHARP_TEXT[sharp];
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

  show("Verbinde …");
  tick();
})();
