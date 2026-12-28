# TURZX ASCT Web – Advanced Ship & Character Telemetry

🇩🇪 Deutsch · 🇬🇧 [English version](README.en.md)

**ASCT** = **A**dvanced **S**hip & **C**haracter **T**elemetry. Früher hieß das Projekt *TURZX SC Web*
(alte Links auf `TURZX-SC-Web` leitet GitHub hierher weiter).

**Star Citizen auf dem Tablet.** Ein kleines Windows-Konsolenprogramm, das die lokale Star-Citizen-Telemetrie
liest, daraus das Cockpit-Dashboard von [TURZX ASCT Mini](https://github.com/RaptorSDS/TURZX-ASCT-Mini) malt und es
als Webseite an Tablets **im eigenen Heimnetz** schickt: geschützt mit 8-stelligen Tokens, die man am PC per
Taste erzeugt und wieder löscht.

Erstellt von **Tobias ([@RaptorSDS](https://github.com/RaptorSDS))**. Nur für nicht-kommerzielle Nutzung,
siehe [Lizenz](#lizenz).

> ⚠️ **Warnhinweis**
> * **Inoffiziell:** ASCT ist für Star Citizen, aber inoffiziell und unabhängig; weder von Roberts Space Industries
>   noch von Cloud Imperium Games unterstützt oder befürwortet. *This project is unofficial and independent. It is
>   neither endorsed nor supported by Roberts Space Industries or Cloud Imperium Games.* Star Citizen® ist eine
>   Marke von Cloud Imperium Rights LLC.
> * **Nur im eigenen lokalen Netz (LAN/WLAN zu Hause):** nur mit eigenen Geräten im eigenen Heimnetz benutzen.
>   **Keine** Portfreigabe/Weiterleitung im Router, kein VPN-/Internet-Zugang von außen, nicht in öffentlichen
>   oder fremden WLANs (Hotel, LAN-Party, Firma). Das Programm lässt nur private Netze zu, ein offenes Netz macht
>   es trotzdem unsicher.
> * Im Spiel (ab SC 5.0) **„Local Services Access“ auf „Local Only“** lassen – nie „External“.
> * Kontakt (Support und Datenschutz): Tobias, raptorsds@googlemail.com, oder [GitHub-Issues](../../issues).

## Funktionen

- Telemetrie (gRPC, `127.0.0.1:2942`) → Dashboard → Browser im WLAN, kein App-Install auf dem Tablet
- Bild wird genau für den Bildschirm des Tablets gemalt, das Layout passt sich an: scharf vom 5"-Tablet (800 × 600) bis zum 14"-Tablet (2048 × 1960), hoch wie quer
- Pro Tablet wählbar: **Beides**, nur **Schiff** oder nur **Spieler**
- Nur private Heimnetze (automatisch oder selbst eingegeben), Token-Anmeldung, höchstens 3 Tablets gleichzeitig
- Läuft neben TURZX ASCT Mini, braucht kein Display am PC

![Tablet quer, Ansicht Beides](docs/vorschau-tablet-quer.png)

| Tablet hochkant | 5,2"-Format 1280 × 720 | Anmeldung |
| --- | --- | --- |
| ![hochkant](docs/vorschau-tablet-hoch.png) | ![1280 x 720](docs/vorschau-5.2-zoll.png) | ![Anmeldung](docs/vorschau-login.png) |

Die Vorschaubilder malt GitHub Actions bei jedem Push mit Beispielwerten (Branch `previews`).

## Neu mit Star Citizen 5.0

- **Neue Seiten** (Auswahl „Ansicht“ oder nach links/rechts wischen): **Navigator** (Standort, Gerichtsbarkeit,
  Schutzzone, CrimeStat, Quantum-Ziel, Distanz, Restzeit), **Flug** (Höhe, Radarhöhe, Steig-/Sinkrate, Kompass, G),
  **Performance** (FPS mit Verlauf, Server-FPS, Ping, CPU/GPU-Zeit, VRAM – Taste T schaltet die Debug-Info ein),
  **Mission** (verfolgter Vertrag, Ziel, Fortschritt, Restzeit). Auf Handys (5") eine Kurzform mit dem Wichtigsten.
- Schild mit **Schildseiten**, Hülle und Master Mode im Hauptbild.
- **Passphrase:** wird selbst aus dem Spielprofil gelesen; nur falls nötig **Taste P** (gilt für alle ASCT-Programme).
- **ASCT Web_IN (RC):** Stream-Deck-artige Touch-Tasten fürs Handy, die Aktionen im Spiel auslösen (Strom,
  Triebwerke, Schilde, Türen, Fahrwerk, NAV/SCM, Modi …), mit den Symbolen des Spiels. Eigenes Programm
  `TURZX.ASCT.WebIn.exe`, siehe [ASCT Web_IN](#asct-web_in-rc).
- Ausführlich (Spieloptionen, user.cfg, Warnhinweis, Datenschutz): [docs/asct-5.0-einrichtung.md](docs/asct-5.0-einrichtung.md)

## Download

Fertige Programme gibt es unter **[Releases](../../releases/latest)**:

| Datei | Inhalt |
| --- | --- |
| `TURZX-ASCT-Web-…-win-x64.zip` | EXE + DLLs + `ships`, braucht die [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |
| `TURZX-ASCT-Web-…-win-x64-standalone.zip` | eine EXE + `ships`, läuft ohne installiertes .NET |

Entpacken und `TURZX.ASCT.Web.exe` starten.

## Star Citizen vorbereiten

Die Telemetrie-Schnittstelle des Spiels ist standardmäßig aus. **Taste T** im Fenster zeigt, ob sie an ist, und
schaltet sie für beide Spielversionen ein:

- **SC 4.10:** Benutzer-Umgebungsvariable `GRPC_CLIENT_SERVER_ENABLED=true`
- **SC 5.0:** in `user.cfg` des Spielordners (`LIVE`, `PTU`, …) die Zeile `server.game.telemetry.enabled = 1`;
  steht dort `= 0`, wird es auf 1 geändert (vorher Sicherung `user.cfg.bak-…`). In 5.0 zusätzlich den
  Telemetrie-Schalter in den Spieloptionen einschalten.

Die Spielordner werden gesucht (Ordner der `Game.log`, `…\Roberts Space Industries\StarCitizen\LIVE`,
`X:\StarCitizen\LIVE` usw. auf allen Laufwerken). Im Menü: **J** = alles einschalten, **1–9** = Variable + nur
dieser Ordner, **U** = nur die Umgebungsvariable, **O** = anderen Ordner eintippen (wird gemerkt), Esc = abbrechen.
Ohne Fenster: `TURZX.ASCT.Web.exe --enable` (alle gefundenen Ordner) oder `--enable "D:\StarCitizen\LIVE"`.

Danach den RSI Launcher ganz beenden (auch Tray-Symbol), neu starten und das Spiel starten. Werte kommen erst,
wenn die Figur gespawnt ist.

## Start

```
TURZX.ASCT.Web.exe                     Port 8650, 4 Token-Plätze, max. 3 Tablets gleichzeitig
TURZX.ASCT.Web.exe --port 8651 --clients 2 --tokens 3 --no-stars --network 192.168.1.0/24
TURZX.ASCT.Web.exe --enable ["D:\StarCitizen\LIVE"]   Telemetrie einschalten (SC 4.10 + 5.0), wie Taste T
```

Das Fenster zeigt die Adresse(n) für das Tablet, z. B. `http://192.168.1.20:8650/`. Spieladresse (`Target`,
`GameLog`) wird aus den Einstellungen der Mini übernommen (`%APPDATA%\TURZX.SC.Mini\settings.json`), sonst
`--target` / `--gamelog`.

### Tasten im Fenster

| Taste | Wirkung |
| --- | --- |
| **N** | neuen 8-stelligen Token im nächsten freien Platz erzeugen |
| **1 – 4** | Token in diesem Platz löschen (mit J bestätigen); das Tablet ist sofort abgemeldet |
| **S** | erlaubte Netze eingeben (siehe unten); leer = automatisch |
| **T** | Telemetrie prüfen und einschalten (Umgebungsvariable für SC 4.10, `user.cfg` für SC 5.0) |
| **P** | Passphrase (SC 5.0) eintragen, falls sie nicht aus dem Spielprofil gelesen wird |
| **G** | Sprache wählen (Konsole, Webseiten und Bild; sofort, Seiten im Browser neu laden) |
| **L** | Adresse, erlaubtes Subnetz und Token-Liste neu anzeigen |
| **Q** / Esc / Strg+C | beenden |

## Sicherheit

* **Nur private Heimnetze:** Ohne Einstellung gelten die Subnetze der eigenen Netzwerkkarten (z. B.
  `192.168.1.0/24`). Mit Taste **S** (oder `--network`) lassen sich die Netze selbst festlegen, z. B.
  `192.168.1.0/24` oder nur ein Tablet `192.168.1.50`, bis zu 4 mit Komma. Erlaubt sind nur private Bereiche
  (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16` und Teile davon). Internet-Adressen, `localhost`, `0.0.0.0`
  und `169.254.x` werden abgelehnt, als Eingabe wie als Verbindung. Ausnahme: `127.0.0.1` (der PC selbst) darf immer. Die Eingabe nimmt nur die Form
  `xxx.xxx.xxx.xxx` (optional `/nn` oder Maske `255.255.255.0`) an: nur Ziffern, Punkt, `/` und Komma, höchstens
  80 Zeichen, jede Zahl 0–255. Gespeichert in `%APPDATA%\TURZX.SC.Web\settings.json`.
  Alle anderen Verbindungen werden ohne Antwort geschlossen. Am PC: `http://127.0.0.1:8650/`.
* **Token:** bis zu 4 Plätze, je 8 Ziffern, per Taste **N** erzeugt. Auf dem Tablet einmal eingeben; danach
  bleibt das Tablet angemeldet (Cookie), auch nach Neustart von PC oder Programm, **bis der Token im Fenster
  gelöscht wird**. Ein Token gehört zu einem Tablet: wird er auf einem zweiten eingegeben, wird das erste abgemeldet.
* **Höchstens 3 Tablets gleichzeitig** (`--clients`). Ein viertes bekommt „Es schauen schon 3 Tablets zu“.
* 5 falsche Tokens von einer Adresse sperren sie 1 min (danach länger), mehr als 20 Fehlversuche pro Minute
  sperren alle Anmeldungen für diese Minute.
* Gespeichert in `%APPDATA%\TURZX.SC.Web\tokens.json` (Tokens und nur ein Hash der Tablet-Sitzung).
* Es ist einfaches HTTP ohne Verschlüsselung: für das Heimnetz gedacht, nicht fürs Internet / Port-Weiterleitung.

### Windows-Firewall

Beim ersten Start fragt Windows nach dem Zugriff: **Private Netzwerke** erlauben. Oder per Admin-Konsole
eine Regel nur für das lokale Subnetz:

```
netsh advfirewall firewall add rule name="TURZX ASCT Web" dir=in action=allow protocol=TCP localport=8650 remoteip=localsubnet profile=private
```

## Auf dem Tablet

Adresse im Browser öffnen, Token eingeben, fertig. Das Bild wird **genau für den Bildschirm des Tablets**
gemalt (echte Pixel, bis ca. 7 Megapixel) und das Layout richtet sich nach dessen Form: breit = Teile
nebeneinander, hoch = untereinander, nichts wird gestreckt oder abgeschnitten. Scharf vom 5"-Tablet
(800 x 600) bis zum 14"-Tablet (2048 x 1960), hochkant wie quer. Dasselbe Layout zeigt
[TURZX ASCT Mini](https://github.com/RaptorSDS/TURZX-ASCT-Mini) ab v1.4.0 auf den großen Turzx-USB-Displays
(ab 4,6": 960 x 320, 5,2" 1280 x 720 usw.), quer oder hochkant.

Jedes Tablet wählt seine **Ansicht**:

| Ansicht | Inhalt |
| --- | --- |
| **Beides** | Schiff und Spieler zusammen, wie TURZX ASCT Mini (quer nebeneinander, hochkant untereinander) |
| **Schiff** | Schiffsname, Master Mode, Schild-Ring mit Schiffsbild, Speed, Höhe, Kurs, G, H2/QT/Schild/Hülle, Status-Chips (Fahrwerk, Licht, Türen, Coupled, Cruise, Begrenzer, Schwerkraft-Ausgleich, Umbau, Restlicht, Gimbal Lock, Stagger, Täuschkörper, G-Grenze) und die 10 Cockpit-Warnlampen (gelb/rot, blinkend) |
| **Spieler** | Fortbewegung und Rolle, aUEC, Gesundheit, O2, Essen, Wasser, Außentemperatur, Puls, Luft, letztes Ereignis |

Welche Werte angezeigt werden, kommt aus der Auswahlliste vom Dezember 2026. Ist das Spiel aus oder im Menü,
zeigen alle Ansichten den Offline-Bildschirm.

Antippen zeigt Knöpfe: **Ansicht** (Beides / Schiff / Spieler), **Vollbild**, **Schärfe** (hoch / mittel =
weniger Daten für schwaches WLAN), **Abmelden**. Tipp: „Zum Startbildschirm hinzufügen“ öffnet die Seite
ohne Browserleiste. Display-an-lassen klappt im Browser ohne HTTPS meist nicht: in den Tablet-Einstellungen
die Bildschirm-Zeitsperre hochsetzen.

Vorschaubilder in allen Größen: `TURZX.ASCT.Web.exe --render-samples <Ordner>` malt sie mit Beispielwerten.

## ASCT Web_IN (RC)

`TURZX.ASCT.WebIn.exe` (im selben Release-Zip) zeigt auf Handy oder Tablet 1–3 Reihen mit bis zu 6 Tasten
(Standard 3 × 6: Schiff Strom, Flugbereit, Triebwerke, Schilde, Türen, Fahrwerk / NAV, SCM, Waffen, Bergbau,
Bergung, Landung / Licht, Nachtsicht, Tempomat, Begrenzer, Gimbal, Helm). Ein Tipp löst die Aktion im Spiel aus (`TriggerGameAction`, ab SC 5.0); Lämpchen zeigen den
echten Zustand aus der Telemetrie. Port 8651, eigene Tokens (max. 2 Geräte), gleiche Netzregeln wie ASCT Web.

- Im Spiel zusätzlich **„Game Telemetry Actions“** einschalten (oder Taste **T** in Web_IN, schreibt
  `server.game.telemetry.trigger.actions.enabled = 1`).
- Eigene Belegung: `%APPDATA%\TURZX.SC.WebIn\buttons.json` (Taste **A** listet alle Aktionen, die das Spiel erlaubt).
- Aktionen gibt es **nur, wenn du eine Taste drückst** – keine Makros, keine Automatik.
- Bildschirmschoner wie bei ASCT Mini: nach 15 Minuten ohne Schiff/zu Fuß schwarz mit Ring und wandernden Sternen;
  ein Tippen holt die Tasten zurück, ohne eine auszulösen.
- Die Tasten-Symbole sind die UI-Icons des Spiels aus dem offiziellen StarDeck-Plugin von Cloud Imperium Games
  (Ordner `deck-icons`, eigene Lizenz in `deck-icons/LICENSE.md`; nur als Teil dieses Programms, kostenlos).

| Handy quer | Handy hoch | Anmeldung | Bildschirmschoner |
| --- | --- | --- | --- |
| ![Web_IN auf dem Handy quer](docs/webin-handy-quer.png) | ![Web_IN auf dem Handy hoch](docs/webin-handy-hoch.png) | ![Anmeldung mit Token](docs/webin-login.png) | ![Bildschirmschoner](docs/webin-bildschirmschoner.png) |

![Web_IN auf dem Tablet](docs/webin-tablet.png)

*Vorschaubilder mit Beispielzustand (im Schiff, einige Lämpchen an).*

### Lizenzen und Quellen (Web_IN)

| Teil | Lizenz | Quelle |
| --- | --- | --- |
| Programm `TURZX.ASCT.WebIn` (Code, Seite, eigene Strich-Symbole) | PolyForm Noncommercial 1.0.0 ([LICENSE](LICENSE)) | dieses Repository |
| Tasten-Symbole `deck-icons/*.svg` (Spiel-UI-Icons, ohne Logos) | CIG-Asset-Lizenz ([deck-icons/LICENSE.md](src/TURZX.ASCT.WebIn/deck-icons/LICENSE.md)): nur in kostenloser Star-Citizen-Software, nicht einzeln weitergeben | [cig-oss/sc-stardeck-plugin](https://github.com/cig-oss/sc-stardeck-plugin) |
| Telemetrie- und Aktions-Schnittstelle (`sc_telemetry_v1.proto`: `TelemetryStream`, `TriggerGameAction`, `ListTriggerableActions`) | Schnittstelle von Cloud Imperium Games, nur zur Kompatibilität | [Star Citizen SDK 5.0 API](https://developers.robertsspaceindustries.com/sc/sdk/5.0.0/api/), [cig-oss/starcitizen-sdk](https://github.com/cig-oss/starcitizen-sdk) (geprüft gegen 5.0.4), ursprünglich [SpartanWolf723/sc-telemetry-api](https://github.com/SpartanWolf723/sc-telemetry-api) |
| Aktionsnamen, Passphrase, `user.cfg`-Schalter | Angaben aus der offiziellen Dokumentation | [Comm-Link „Introducing Telemetry StarDeck“](https://robertsspaceindustries.com/en/comm-link/transmission/21500-Introducing-Telemetry-StarDeck), SDK-Doku `docs/telemetry-service.md` |
| Grpc.Net.Client, Grpc.Tools | Apache 2.0 | [grpc/grpc-dotnet](https://github.com/grpc/grpc-dotnet), [grpc/grpc](https://github.com/grpc/grpc) |
| Google.Protobuf | BSD-3-Clause | [protocolbuffers/protobuf](https://github.com/protocolbuffers/protobuf) |
| .NET-Laufzeit (Standalone-Zip) | MIT | [dotnet/runtime](https://github.com/dotnet/runtime) |

Alle Lizenztexte: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). This project is unofficial and independent. It is
neither endorsed nor supported by Roberts Space Industries or Cloud Imperium Games.

## Selbst bauen

Voraussetzung: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet publish src\TURZX.ASCT.Web -c Release -o out\framework
dotnet publish src\TURZX.ASCT.Web -c Release -p:SelfContained=true -p:PublishSingleFile=true -o out\standalone
```

Der Ordner `ships` gehört neben die EXE. Ein GitHub-Release baut beide ZIPs automatisch
(`.github/workflows/release.yml`).

## Sprachen

ASCT Web und Web_IN gibt es auf **Englisch** und **Deutsch** (Konsole, Webseiten, das gezeichnete Bild, die
Standard-Tasten von Web_IN). Die Texte stehen in `locales\en.ini`, `de.ini` und `other.ini` neben der EXE.

- Branch **`main`** (die Releases) startet auf **Englisch**, Branch **`deutsch`** startet auf **Deutsch**. Das gilt
  für Neuinstallationen: **wer das Programm schon benutzt hat, bleibt nach dem Update auf Deutsch** und sieht alles
  wie vorher; eine andere Sprache nur mit Taste **G** oder `--language en|de|other|auto` (wird gespeichert).
- **Weitere Sprachen** fügst du selbst hinzu: `locales\other.ini` übersetzen, `locale.name` setzen, neu starten,
  mit **G** wählen. Gepflegt werden nur Englisch und Deutsch; andere Sprachen kann ich nicht kontrollieren, deshalb
  werden Pull Requests mit weiteren Sprachen nicht übernommen. Details: [docs/LOCALIZATION.md](docs/LOCALIZATION.md).
- Die Idee mit den Sprachdateien stammt aus dem Pull Request von **@sKeepers** für ASCT Mini – danke!

## Projektaufbau

| Ordner | Inhalt |
| --- | --- |
| `src/TURZX.ASCT.Web` | Konsole, Token-Verwaltung, Subnetz-Filter, kleiner HTTP-Server, Bild-Erzeugung, Webseiten (`wwwroot`) |
| `src/Shared/Telemetry` | gRPC-Telemetrie, Werte, Dashboard-Zeichnung, Schiffsbilder-Auswahl, Sterne (wie TURZX ASCT Mini) |
| `ships` | Schiffsklassen-Bilder und Zuordnung `ship-kinds.json` |

## Quellen und Danksagung

- **sc-telemetry-api** von SpartanWolf723 ([github.com/SpartanWolf723/sc-telemetry-api](https://github.com/SpartanWolf723/sc-telemetry-api)):
  Beschreibung der Star-Citizen-Telemetrie (`sc_telemetry_v1.proto`); Schnittstelle und Feldnamen stammen von
  Cloud Imperium Games.
- **Offizielle Quellen von Cloud Imperium Games:** [Star Citizen SDK 5.0 API](https://developers.robertsspaceindustries.com/sc/sdk/5.0.0/api/),
  [cig-oss/starcitizen-sdk](https://github.com/cig-oss/starcitizen-sdk), [cig-oss/sc-stardeck-plugin](https://github.com/cig-oss/sc-stardeck-plugin)
  (Schnittstelle, Passphrase, Aktionen; Tasten-Symbole von Web_IN).
- **Star Citizen Wiki API** ([api.star-citizen.wiki](https://api.star-citizen.wiki), [StarCitizenWiki](https://github.com/StarCitizenWiki)):
  Liste aller Schiffe und Fahrzeuge für `ships/ship-kinds.json`.
- NuGet-Pakete: Grpc.Net.Client und Grpc.Tools (Apache 2.0), Google.Protobuf (BSD-3-Clause),
  System.Drawing.Common (MIT).

Vollständige Hinweise und Lizenztexte der Fremdteile: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Lizenz

Copyright © 2026 Tobias ([@RaptorSDS](https://github.com/RaptorSDS)).

Dieses Projekt steht unter der **[PolyForm Noncommercial License 1.0.0](LICENSE)**:

- ✅ privat nutzen, ändern, weitergeben, für Hobby, Bildung, Forschung und gemeinnützige Zwecke
- ✅ Bedingung: der Hinweis auf den Ersteller (`Required Notice` in [LICENSE](LICENSE)) muss bei jeder Weitergabe erhalten bleiben
- ❌ keine kommerzielle Nutzung (z. B. Verkauf, Beilage zu verkaufter Hardware, Einbau in kommerzielle Produkte)

Für eine kommerzielle Nutzung bitte vorher den Ersteller fragen. Übernommene Teile von Dritten behalten ihre
eigene Lizenz (siehe [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)).
