# ASCT – Star Citizen 5.0 einrichten (alle TURZX-Programme)

Gilt für **ASCT Mini**, **ASCT Web**, **ASCT Web_IN** und die **normale Turzx-Version** (Runner + Bridge).
Stand: 18.12.2026 (PTU-Patch und offizielle Quellen: Comm-Link „Introducing Telemetry StarDeck“ und
[cig-oss/sc-stardeck-plugin](https://github.com/cig-oss/sc-stardeck-plugin); seit 19.12. auch die
[offizielle API-Referenz](https://developers.robertsspaceindustries.com/sc/sdk/5.0.0/api/) und das SDK 5.0.4,
dessen Proto identisch mit dem der ASCT-Programme ist).

**ASCT** = **A**dvanced **S**hip & **C**haracter **T**elemetry.

> ⚠️ **Warnhinweis**
> * **Inoffiziell:** ASCT ist für Star Citizen, aber inoffiziell und unabhängig; weder von Roberts Space Industries
>   noch von Cloud Imperium Games unterstützt oder befürwortet. *This project is unofficial and independent. It is
>   neither endorsed nor supported by Roberts Space Industries or Cloud Imperium Games.*
> * **Nur im eigenen lokalen Netz (LAN/WLAN zu Hause):** ASCT Web und ASCT Web_IN nur mit eigenen Geräten im
>   eigenen Heimnetz benutzen. **Keine** Portfreigabe/Weiterleitung im Router, kein VPN-/Internet-Zugang von außen,
>   nicht in öffentlichen oder fremden WLANs (Hotel, LAN-Party, Firma). Die Programme lassen nur private Netze zu,
>   ein offenes Netz macht sie trotzdem unsicher.
> * Im Spiel **„Local Services Access“ auf „Local Only“** lassen – nie „External“. Laut offizieller Doku ist die
>   Verbindung zum Spiel **nicht verschlüsselt**: mit „External“ kann jedes Gerät im Netz Passphrase und Telemetrie
>   mitlesen und (mit Actions) Aktionen auslösen.
> * Kontakt (Support und Datenschutz): Tobias, raptorsds@googlemail.com

## 1. Im Spiel: Optionen › Comms, FOIP, VR & Head Tracking (ganz unten)

| Option | Einstellen | Wofür |
| --- | --- | --- |
| **Game Telemetry** | an | Alle Programme: ohne das kommen keine Werte |
| **Game Telemetry Actions** | nur an, wenn du **ASCT Web_IN** benutzt | Tasten auf dem Handy lösen Aktionen aus (Türen, Strom …). Mini, Web und Runner brauchen es nicht |
| **Game Telemetry Debug Info** | an, wenn du in ASCT Web die Seite **Performance** willst | FPS, CPU/GPU-Zeit, VRAM, Ping, Server-FPS (einmal pro Sekunde) |
| **Game Telemetry Passphrase** | nichts tun | die Programme lesen sie selbst aus dem Spielprofil (siehe 3.); anklicken kopiert sie, falls man sie doch eintragen will |
| **New Game Telemetry Passphrase** | nur wenn nötig | erzeugt eine neue; alle Programme fliegen raus und brauchen die neue |
| **Local Services Access** | **Local Only** lassen | Alle TURZX-Programme laufen auf diesem PC. Tablets/Handys gehen über ASCT Web / Web_IN mit Token, nicht direkt ans Spiel. „External“ würde jedem im Netz Lesen **und** Aktionen erlauben |

## 2. Einmal: Telemetrie freischalten (Datei `user.cfg`)

Die Optionen im Spiel reichen im aktuellen PTU. Als Rückfall schreiben die Programme die Zeilen in die
`user.cfg` der gefundenen Spielordner (LIVE, PTU …, Sicherung `user.cfg.bak-…`):

| Programm | Wo | Schreibt |
| --- | --- | --- |
| ASCT Mini | Tray › **Telemetrie in Star Citizen einschalten…** | Telemetrie |
| Runner (normale Version) | Tray › **Star Citizen einrichten › Telemetrie im Spiel einschalten…** | Telemetrie |
| Bridge | `--enable [Ordner]` | Telemetrie |
| ASCT Web | Taste **T** oder `--enable [Ordner]` | Telemetrie und Debug-Info (Seite Performance) |
| ASCT Web_IN | Taste **T** oder `--enable [Ordner]` | Telemetrie **und Aktionen** |

* Telemetrie: `server.game.telemetry.enabled = 1` (dazu für 4.10 LIVE die Benutzervariable `GRPC_CLIENT_SERVER_ENABLED=true`)
* Aktionen: `server.game.telemetry.trigger.actions.enabled = 1` – **nur** Web_IN schreibt das
* Debug-Info: `server.game.telemetry.debug.displayinfo=1` – **nur** ASCT Web (Taste T) schreibt das, für FPS/CPU/GPU

Weitere Zeilen aus der offiziellen Doku, die die Programme **lesen** (nie schreiben):

| Zeile | Wirkung in ASCT |
| --- | --- |
| `server.game.telemetry.passphrase = …` | eigene feste Passphrase; wird dann als erste genommen |
| `grpc.client.server.port = 2942` | anderer Port: die Programme nehmen ihn (wenn keiner von Hand angegeben ist) |
| `grpc.client.server.external = 1` | „External“: Warnung in Taste T bzw. beim Einschalten, bitte auf 0 / Local Only lassen |
| `server.game.telemetry.stream.interval.ms = 50` | Bildrate des Spiels (50 = ca. 20 Bilder/s), ASCT braucht keine Änderung |

Ohne Ordnerangabe werden die üblichen Installationsorte auf allen Laufwerken gesucht; sonst Ordner wählen
(merkt sich das Programm). Danach den RSI Launcher ganz beenden (auch das Tray-Symbol) und neu starten.

## 3. Passphrase: kommt automatisch aus dem Spielprofil

Das Spiel macht sie beim ersten Einschalten selbst (3 Wörter mit „-“, eigene bis 128 Zeichen, nur normale
ASCII-Zeichen) und speichert sie im Spielerprofil:
`<Spielordner>\USER\Client\0\Profiles\default\attributes.xml` (Zeile `GameTelemetryPassphrase`).
**Alle TURZX-Programme lesen sie dort selbst** – genauso wie das offizielle StarDeck-Plugin. Gesucht wird im Ordner
des laufenden Spiels, sonst im Ordner der Game.log, sonst an den üblichen Installationsorten.

Nur wenn das nicht klappt (anderes Profil, ungewöhnlicher Ordner), von Hand eintragen. Sie liegt dann **einmal**
in `%APPDATA%\TURZX.SC\passphrase.txt` und gilt für **alle** TURZX-Programme:

| Programm | Wo |
| --- | --- |
| ASCT Mini | Tray › **Passphrase (SC 5.0)…** – zeigt auch, woher die jetzige kommt; steht eine in der Zwischenablage, ist sie schon eingetragen |
| Runner (normale Version) | Tray › **Star Citizen einrichten › Passphrase (SC 5.0)…** (gleiches Fenster) |
| ASCT Web / ASCT Web_IN | Taste **P**, dann einfügen (Rechtsklick oder Strg+V) und Enter |
| Bridge allein | `--passphrase` oder `"Passphrase"` in `sc-bridge.json` nur, wenn sie abweichen soll |

Reihenfolge: eigene Angabe des Programms › `server.game.telemetry.passphrase` in user.cfg › Spielprofil ›
eingetragene › Benutzervariable `SC_TELEMETRY_PASSPHRASE`.
Lehnt das Spiel eine ab, wird sofort die nächste probiert und die abgelehnte eine Minute lang nicht mehr
geschickt (das Spiel sperrt nach mehreren falschen Versuchen kurz alles).

**Neue Passphrase im Spiel erzeugt?** Das Spiel trennt alle Programme. Sobald das Spiel die neue ins Profil
geschrieben hat, verbinden sich die Programme von selbst wieder. Klappt das nicht, zeigen ASCT Mini eine Meldung am
Tray, ASCT Web / Web_IN „Passphrase abgelehnt“ und die Displays „Passphrase falsch“: dann die neue im Spiel anklicken
und in **einem** Programm einfügen.

**„keine neuen Daten“** auf den Displays: das Spiel schickt seit 5 s immer dasselbe Bild (hängt oder lädt).

**„keine Passphrase im Spiel“**: das Spiel antwortet, hat aber noch keine Passphrase (Game Telemetry gerade erst
eingeschaltet). Sobald das Spiel eine gemacht hat, verbinden sich die Programme von selbst.

## 4. Was die Programme tun – und was nicht (Hinweis und Datenschutz)

* **Lesen:** nur die Telemetrie des Spiels auf diesem PC (127.0.0.1, „Local Only“). Kein Zugriff auf andere
  Spieler, keine Spieldateien außer `user.cfg` (nur auf Wunsch, mit Sicherung) und dem Profil (nur lesen).
* **Anzeigen:** ASCT Mini und Runner zeigen die Werte auf den Turzx-Displays an diesem PC. **ASCT Web / Web_IN**
  schicken das Bild bzw. die Tasten-Zustände an **eigene** Tablets/Handys im **lokalen** Netz – nur mit Token,
  nur private Netze, nichts ins Internet. Das ist eine bewusst eingeschaltete Übertragung an eigene Geräte und
  **nur für das eigene lokale Netz** gedacht (siehe Warnhinweis oben).
* **Aktionen:** nur ASCT Web_IN, und nur wenn du eine Taste drückst. Eine Anzeige löst nie eine Aktion aus, es gibt
  keine Makros oder Automatik.
* **Speichern:** keine Telemetrie-Historie auf der Platte (nur der FPS-Verlauf der Performance-Seite im Speicher).
  Die Passphrase steht nie im Log und wird nur maskiert angezeigt (erste 3 Zeichen).
* **Grenzen:** zeigt nur, was das Spiel sendet; Felder ändern sich mit Spielversionen. Kein Ersatz für das HUD.
* **Support und Datenschutz-Kontakt:** Tobias, raptorsds@googlemail.com (oder GitHub-Issues des jeweiligen Projekts).

## Kurz-Check

1. Spiel: Game Telemetry an (Web_IN: Actions an, ASCT Web Performance: Debug Info an), Local Only.
2. Passphrase: nichts tun (kommt aus dem Spielprofil); nur wenn „Passphrase falsch“ bleibt, einfügen.
3. Einmal Telemetrie einschalten (Mini-Tray, Runner-Tray oder Taste T), Launcher neu starten.
4. Werte kommen, sobald die Figur gespawnt ist.
