// TURZX ASCT Web_IN: Stream-Deck-like keys. Layout from /deck.json, lamps from /state, a tap posts /press.
"use strict";
(() => {
  // Symbols on a 24 x 24 grid, drawn as lines. A string is a path; {c:[x,y,r]} a circle; {t:"…"} text.
  const ICONS = {
    power: ["M12 3v8", "M6.6 6.6a7.6 7.6 0 1 0 10.8 0"],
    ready: [{ c: [12, 12, 9] }, "M7.5 12.5l3 3 6-7"],
    engines: ["M12 2.5c3.5 4 5.5 6.8 5.5 10.5a5.5 5.5 0 0 1-11 0c0-2.3 1-4 2.3-5.6.2 2.2 1.2 3.4 2.5 3.6-.6-3.4.2-6 .7-8.5z", "M12 21v-4"],
    shields: ["M12 2.8l8 3v6.2c0 4.8-3.4 8.2-8 9.4-4.6-1.2-8-4.6-8-9.4V5.8z", "M12 7v10"],
    weapons: ["M13.5 2.5L5 13.5h6.5l-1 8 8.5-11h-6.5z"],
    gear: ["M15 2.5v7l-4.5 4.5", "M12 6h6", { c: [9, 16.5, 3.8] }, { c: [9, 16.5, 1] }, "M3 21.5h18"],
    nav: [{ c: [12, 12, 9.5] }, "M12 5.5l2.8 6.5-2.8 6.5-2.8-6.5z", "M12 2.5v1.5", "M12 20v1.5", "M2.5 12h1.5", "M20 12h1.5"],
    scm: [{ c: [12, 12, 7] }, { c: [12, 12, 1.4] }, "M12 2v5", "M12 17v5", "M2 12h5", "M17 12h5"],
    guns: ["M5 21v-9l1.5-4 1.5 4v9z", "M10.5 21v-11l1.5-4.5 1.5 4.5v11z", "M16 21v-9l1.5-4 1.5 4v9z", "M4 21h16"],
    mining: ["M4 9l3-5h10l3 5-8 11z", "M4 9h16", "M9.5 4L12 20l2.5-16"],
    salvage: ["M14.5 4.5a4.5 4.5 0 0 0 5 5.6l-9.2 9.2a2.2 2.2 0 0 1-3.1-3.1l9.2-9.2a4.5 4.5 0 0 1-1.9-2.5z"],
    quantum: [{ c: [12, 12, 9.5] }, "M7 8l4 4-4 4", "M12 8l4 4-4 4"],
    scan: ["M12 12L19 5", "M4 12a8 8 0 0 1 8-8", "M7.5 12a4.5 4.5 0 0 1 4.5-4.5", "M20 12a8 8 0 0 1-16 0", { c: [12, 12, 1.4] }],
    refuel: ["M12 3c3.5 5 6 8 6 11a6 6 0 0 1-12 0c0-3 2.5-6 6-11z", "M9.5 15a2.5 2.5 0 0 0 2.5 2.5"],
    flight: ["M12 2.5l2 6.5 7.5 4v2l-7.5-2-.5 5 2.5 2v1.5L12 20.5 8 21.5V20l2.5-2-.5-5-7.5 2v-2L10 9z"],
    lights: ["M9 18h6", "M10 21h4", "M12 3a6 6 0 0 0-3.5 10.9c.4.4.5 1 .5 1.6V16h6v-.5c0-.6.1-1.2.5-1.6A6 6 0 0 0 12 3z"],
    doors: ["M6 21V3.5h12V21", "M3.5 21h17", { c: [14.8, 12.5, 0.9] }],
    lock: ["M5.5 10.5h13v10h-13z", "M8 10.5V7.5a4 4 0 0 1 8 0v3", "M12 14.5v2.5"],
    nightvision: ["M2.5 12s3.5-6.5 9.5-6.5 9.5 6.5 9.5 6.5-3.5 6.5-9.5 6.5S2.5 12 2.5 12z", { c: [12, 12, 3] }],
    ping: [{ c: [12, 12, 1.8] }, "M7.8 7.8a6 6 0 0 0 0 8.4", "M16.2 7.8a6 6 0 0 1 0 8.4", "M4.6 4.6a10.5 10.5 0 0 0 0 14.8", "M19.4 4.6a10.5 10.5 0 0 1 0 14.8"],
    decouple: ["M3 12h7", "M6 9l-3 3 3 3", "M21 12h-7", "M18 9l3 3-3 3", "M12 5v14"],
    gsafe: [{ t: "G" }],
    esp: [{ t: "ESP", s: 8 }],
    hud: [{ t: "HUD", s: 8 }],
    atc: [{ t: "ATC", s: 8 }],
    vtol: ["M7 14V4", "M4 7l3-3 3 3", "M17 14V4", "M14 7l3-3 3 3", "M4 19h16", "M8 16.5l-2 2.5", "M16 16.5l2 2.5"],
    transform: ["M4.5 9a8 8 0 0 1 14.5-2.5", "M19.5 3v4h-4", "M19.5 15a8 8 0 0 1-14.5 2.5", "M4.5 21v-4h4"],
    eject: ["M12 4l7.5 9h-15z", "M4.5 18h15"],
    exit: ["M10 3.5H4.5v17H10", "M9 12h11.5", "M17 8.5l3.5 3.5-3.5 3.5"],
    dock: ["M3 8h7v8H3z", "M14 8h7v8h-7z", "M10 12h4"],
    hail: ["M4 5h16v10H9l-5 4z", "M8 9.5h8", "M8 12h5"],
    dot: [{ c: [12, 12, 5] }],
  };
  const NS = "http://www.w3.org/2000/svg";

  function icon(name) {
    const svg = document.createElementNS(NS, "svg");
    svg.setAttribute("viewBox", "0 0 24 24");
    svg.setAttribute("aria-hidden", "true");
    for (const part of ICONS[name] || ICONS.dot) {
      let el;
      if (typeof part === "string") {
        el = document.createElementNS(NS, "path");
        el.setAttribute("d", part);
      } else if (part.c) {
        el = document.createElementNS(NS, "circle");
        el.setAttribute("cx", part.c[0]); el.setAttribute("cy", part.c[1]); el.setAttribute("r", part.c[2]);
      } else {
        el = document.createElementNS(NS, "text");
        el.setAttribute("x", "12"); el.setAttribute("y", "12.5");
        el.setAttribute("text-anchor", "middle"); el.setAttribute("dominant-baseline", "middle");
        el.setAttribute("font-size", String(part.s || 15));
        el.textContent = part.t;
        const ring = document.createElementNS(NS, "rect");
        ring.setAttribute("x", "2.5"); ring.setAttribute("y", "4.5"); ring.setAttribute("width", "19");
        ring.setAttribute("height", "15"); ring.setAttribute("rx", "3");
        svg.appendChild(ring);
      }
      svg.appendChild(el);
    }
    return svg;
  }

  const grid = document.getElementById("grid");
  const stateText = document.getElementById("state");
  const lamp = document.getElementById("lamp");
  const toast = document.getElementById("toast");
  const bar = document.getElementById("bar");
  const feelButton = document.getElementById("feel");
  let feel = localStorage.getItem("feel") !== "off";
  let deck = null, version = 0, keys = {}, toastTimer = 0, pollTimer = 0, failures = 0;

  function say(text, ok) {
    toast.textContent = text;
    toast.className = ok ? "ok" : "";
    toast.hidden = !text;
    clearTimeout(toastTimer);
    if (text) toastTimer = setTimeout(() => { toast.hidden = true; }, ok ? 1500 : 4000);
  }

  // Upright screens: a row of more than 3 keys is split into two rows, so the keys stay big enough.
  function layout() {
    if (!deck) return;
    const upright = window.innerHeight > window.innerWidth * 1.1;
    const cols = deck.columns, split = upright && cols > 3;
    const useCols = split ? Math.ceil(cols / 2) : cols;
    grid.style.setProperty("--cols", useCols);
    let rows = 0;
    deck.rows.forEach((row, ri) => {
      const parts = split ? Math.ceil(row.length / useCols) : 1;
      row.forEach((b, ci) => {
        const k = keys[b.id];
        const sub = split ? Math.floor(ci / useCols) : 0, col = split ? ci % useCols : ci;
        k.style.gridRow = String(rows + sub + 1);
        k.style.gridColumn = String(col + 1);
      });
      rows += parts;
    });
    grid.style.setProperty("--rows", rows);
    requestAnimationFrame(sizeKeys);
  }

  // Symbol size in pixels from the key size: the same on every browser, also where container units
  // (cqw/cqh) are missing or count differently.
  function sizeKeys() {
    for (const id in keys) {
      const k = keys[id], w = k.clientWidth, h = k.clientHeight;
      if (!w || !h) continue;
      k.style.setProperty("--gs", Math.round(Math.min(w * 0.54, h * 0.44)) + "px");
      k.style.setProperty("--fs", Math.round(Math.max(10, Math.min(30, w * 0.15, h * 0.13))) + "px");
    }
  }

  function build(d) {
    deck = d;
    version = d.version;
    keys = {};
    grid.textContent = "";
    for (const row of d.rows)
      for (const b of row) {
        const k = document.createElement("button");
        k.type = "button";
        k.className = "key";
        k.dataset.id = b.id;
        k.dataset.group = b.group || "misc";
        k.setAttribute("aria-label", b.label);
        if (b.lamp) { const led = document.createElement("span"); led.className = "led"; k.appendChild(led); }
        if (b.glyph) {
          // The game's own symbol (from the official StarDeck plugin); own drawing if it does not load.
          const img = document.createElement("img");
          img.className = "glyph";
          img.alt = "";
          img.src = "icons/" + encodeURIComponent(b.glyph) + ".svg?v=" + encodeURIComponent(d.icons || "");
          img.addEventListener("error", () => img.replaceWith(icon(b.icon)), { once: true });
          k.appendChild(img);
        } else k.appendChild(icon(b.icon));
        const label = document.createElement("span");
        label.className = "label";
        label.textContent = b.label;
        k.appendChild(label);
        wire(k, b);
        grid.appendChild(k);
        keys[b.id] = k;
      }
    layout();
  }

  function flash(k, cls) {
    k.classList.remove("ok", "err");
    void k.offsetWidth;   // restart the animation
    k.classList.add(cls);
  }

  function wire(k, b) {
    let armed = 0;
    k.addEventListener("pointerdown", () => k.classList.add("down"));
    for (const e of ["pointerup", "pointerleave", "pointercancel"]) k.addEventListener(e, () => k.classList.remove("down"));
    k.addEventListener("contextmenu", (e) => e.preventDefault());
    k.addEventListener("click", async () => {
      if (b.confirm && !armed) {
        k.classList.add("armed");
        say(`${b.label}: zum Auslösen nochmal tippen`);
        armed = setTimeout(() => { armed = 0; k.classList.remove("armed"); }, 2000);
        return;
      }
      clearTimeout(armed); armed = 0; k.classList.remove("armed");
      if (feel && navigator.vibrate) navigator.vibrate(15);
      try {
        const r = await fetch("/press", {
          method: "POST", credentials: "same-origin",
          headers: { "Content-Type": "application/x-www-form-urlencoded", "X-SCIN": "1" },
          body: "id=" + encodeURIComponent(b.id),
        });
        if (r.status === 401) { location.reload(); return; }
        const answer = await r.json().catch(() => ({ ok: false, text: "Fehler " + r.status }));
        flash(k, answer.ok ? "ok" : "err");
        say(answer.ok ? `${b.label} ✓` : `${b.label}: ${answer.text}`, answer.ok);
        if (!answer.ok && feel && navigator.vibrate) navigator.vibrate([40, 60, 40]);
        poll();
      } catch {
        flash(k, "err");
        say("Keine Verbindung zum PC");
      }
    });
  }

  const STATE = {
    ship: (s) => s.ship ? `${s.ship}` : "Im Schiff",
    foot: () => "Zu Fuß – Tasten wirken im Pilotensitz",
    menu: () => "Spiel verbunden – Menü / Laden",
    auth: () => "Passphrase falsch (am PC Taste P)",
    offline: () => "Spiel nicht gefunden",
    stale: () => "Keine neuen Daten – Spiel hängt?",
    nopass: () => "Spiel hat noch keine Passphrase",
  };

  async function poll() {
    clearTimeout(pollTimer);
    let wait = 700;
    try {
      const r = await fetch("/state", { cache: "no-store", credentials: "same-origin" });
      if (r.status === 401) { location.reload(); return; }
      if (!r.ok) throw new Error();
      const s = await r.json();
      failures = 0;
      if (s.version !== version) await loadDeck();
      stateText.textContent = (STATE[s.game] || STATE.offline)(s);
      lamp.className = "lamp " + (s.game === "ship" ? "on" : s.game === "foot" || s.game === "menu" || s.game === "stale" ? "warn" : "bad");
      grid.classList.toggle("offline", s.game === "offline" || s.game === "auth" || s.game === "nopass");
      for (const [id, on] of Object.entries(s.lit || {})) keys[id]?.classList.toggle("lit", on);
      for (const id of Object.keys(keys)) if (!(id in (s.lit || {}))) keys[id].classList.remove("lit");
    } catch {
      failures++;
      if (failures >= 3) { stateText.textContent = "Keine Verbindung zum PC …"; lamp.className = "lamp bad"; }
      wait = Math.min(5000, 700 * failures);
    } finally {
      if (!document.hidden) pollTimer = setTimeout(poll, wait);
    }
  }

  async function loadDeck() {
    const r = await fetch("/deck.json", { cache: "no-store", credentials: "same-origin" });
    if (r.status === 401) { location.reload(); return; }
    if (r.ok) build(await r.json());
  }

  document.getElementById("menu").addEventListener("click", () => { bar.hidden = !bar.hidden; });
  document.getElementById("full").addEventListener("click", async () => {
    bar.hidden = true;
    try {
      if (document.fullscreenElement) await document.exitFullscreen();
      else await document.documentElement.requestFullscreen({ navigationUI: "hide" });
    } catch { /* not allowed here */ }
  });
  function showFeel() { feelButton.textContent = "Vibration: " + (feel ? "an" : "aus"); }
  feelButton.addEventListener("click", () => { feel = !feel; localStorage.setItem("feel", feel ? "on" : "off"); showFeel(); });
  showFeel();
  window.addEventListener("resize", layout);
  document.addEventListener("visibilitychange", () => { if (!document.hidden) poll(); });

  loadDeck().then(poll).catch(() => { stateText.textContent = "Keine Verbindung zum PC …"; poll(); });
})();
