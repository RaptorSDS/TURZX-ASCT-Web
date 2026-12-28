# TURZX ASCT Web – Advanced Ship & Character Telemetry

🇩🇪 [Deutsche Version](README.md) · 🇬🇧 English

**ASCT** = **A**dvanced **S**hip & **C**haracter **T**elemetry. The project used to be called *TURZX SC Web*
(GitHub redirects old links to `TURZX-SC-Web` here).

**Star Citizen on your tablet.** A small Windows console program that reads the local Star Citizen telemetry,
draws the cockpit dashboard of [TURZX ASCT Mini](https://github.com/RaptorSDS/TURZX-ASCT-Mini) from it and sends it
as a web page to tablets **in your own home network**: protected by 8-digit tokens that you create and delete with
a key press on the PC.

Made by **Tobias ([@RaptorSDS](https://github.com/RaptorSDS))**. Non-commercial use only, see
[License](#license).

> ⚠️ **Warning**
> * **Unofficial:** ASCT is made for Star Citizen, but *this project is unofficial and independent. It is neither
>   endorsed nor supported by Roberts Space Industries or Cloud Imperium Games.* Star Citizen® is a trademark of
>   Cloud Imperium Rights LLC.
> * **Only in your own local network (home LAN/Wi-Fi):** use it only with your own devices in your own home
>   network. **No** port forwarding in the router, no VPN/internet access from outside, not in public or other
>   people's Wi-Fi (hotel, LAN party, office). The program only allows private networks, but an open network still
>   makes it unsafe.
> * In the game (SC 5.0 and later) keep **“Local Services Access” on “Local Only”** – never “External”.
> * Contact (support and privacy): Tobias, raptorsds@googlemail.com, or [GitHub issues](../../issues).

The program itself (console, web page) is in German. Key and button names below are given in German with a
translation.

## Features

- Telemetry (gRPC, `127.0.0.1:2942`) → dashboard → browser over Wi-Fi, no app install on the tablet
- The picture is drawn for exactly the tablet's screen and the layout adapts: sharp from a 5" tablet (800 × 600) to a 14" tablet (2048 × 1960), portrait or landscape
- Choose per tablet: **both**, only **ship** or only **player**
- Only private home networks (automatic or entered by you), token login, at most 3 tablets at once
- Runs next to TURZX ASCT Mini, needs no display on the PC

![Tablet landscape, view both](docs/vorschau-tablet-quer.png)

| Tablet portrait | 5.2" format 1280 × 720 | Login |
| --- | --- | --- |
| ![portrait](docs/vorschau-tablet-hoch.png) | ![1280 x 720](docs/vorschau-5.2-zoll.png) | ![Login](docs/vorschau-login.png) |

GitHub Actions draws the preview pictures with sample values on every push (branch `previews`).

## New with Star Citizen 5.0

- **New pages** ("Ansicht" selector or swipe left/right): **Navigator** (location, jurisdiction, armistice zone,
  CrimeStat, quantum target, distance, time left), **Flight** (altitude, radar altitude, vertical speed, compass, G),
  **Performance** (FPS with history, server FPS, ping, CPU/GPU time, VRAM – key T turns the debug info on),
  **Mission** (tracked contract, objective, progress, time left). On phones (5") a short form with the key values.
- Shield with **shield faces**, hull and master mode in the main screen.
- **Passphrase:** read from the game profile itself; only if needed **key P** (shared by all ASCT programs).
- **ASCT Web_IN (RC):** Stream-Deck-like touch buttons on the phone that trigger game actions (power, engines,
  shields, doors, landing gear, NAV/SCM, modes …), with the game's own symbols. Separate program
  `TURZX.ASCT.WebIn.exe`, see [ASCT Web_IN](#asct-web_in-rc).
- Details (German: game options, user.cfg, warning, privacy): [docs/asct-5.0-einrichtung.md](docs/asct-5.0-einrichtung.md)

## Download

Ready-made programs are under **[Releases](../../releases/latest)**:

| File | Contents |
| --- | --- |
| `TURZX-ASCT-Web-…-win-x64.zip` | EXE + DLLs + `ships`, needs the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |
| `TURZX-ASCT-Web-…-win-x64-standalone.zip` | one EXE + `ships`, runs without .NET installed |

Unzip and start `TURZX.ASCT.Web.exe`.

## Preparing Star Citizen

The game's telemetry interface is off by default. **Key T** in the window shows whether it is on and turns it on
for both game versions:

- **SC 4.10:** user environment variable `GRPC_CLIENT_SERVER_ENABLED=true`
- **SC 5.0:** the line `server.game.telemetry.enabled = 1` in `user.cfg` of the game folder (`LIVE`, `PTU`, …);
  if it says `= 0`, it is changed to 1 (backup `user.cfg.bak-…` first). In 5.0 also turn on the telemetry switch
  in the game options.

The game folders are searched for (folder of `Game.log`, `…\Roberts Space Industries\StarCitizen\LIVE`,
`X:\StarCitizen\LIVE` etc. on all drives). In the menu: **J** = turn everything on, **1–9** = variable + only this
folder, **U** = only the environment variable, **O** = type another folder (remembered), Esc = cancel.
Without the window: `TURZX.ASCT.Web.exe --enable` (all folders found) or `--enable "D:\StarCitizen\LIVE"`.

Then quit the RSI Launcher completely (tray icon too), start it again and start the game. Values only arrive once
your character has spawned.

## Starting

```
TURZX.ASCT.Web.exe                     port 8650, 4 token slots, at most 3 tablets at once
TURZX.ASCT.Web.exe --port 8651 --clients 2 --tokens 3 --no-stars --network 192.168.1.0/24
TURZX.ASCT.Web.exe --enable ["D:\StarCitizen\LIVE"]   turn on telemetry (SC 4.10 + 5.0), like key T
```

The window shows the address(es) for the tablet, e.g. `http://192.168.1.20:8650/`. The game address (`Target`,
`GameLog`) is taken from the Mini's settings (`%APPDATA%\TURZX.SC.Mini\settings.json`), otherwise
`--target` / `--gamelog`.

### Keys in the window

| Key | Effect |
| --- | --- |
| **N** | create a new 8-digit token in the next free slot |
| **1 – 4** | delete the token in this slot (confirm with Y); the tablet is logged out immediately |
| **S** | enter allowed networks (see below); empty = automatic |
| **T** | check and turn on telemetry (environment variable for SC 4.10, `user.cfg` for SC 5.0) |
| **P** | enter the passphrase (SC 5.0) if it is not read from the game profile |
| **G** | choose the language (console, web pages and picture; at once, reload the pages in the browser) |
| **L** | show address, allowed subnet and token list again |
| **Q** / Esc / Ctrl+C | quit |

## Security

* **Only private home networks:** without a setting, the subnets of your own network adapters apply (e.g.
  `192.168.1.0/24`). With key **S** (or `--network`) you can set the networks yourself, e.g. `192.168.1.0/24` or
  just one tablet `192.168.1.50`, up to 4 separated by commas. Only private ranges are allowed (`10.0.0.0/8`,
  `172.16.0.0/12`, `192.168.0.0/16` and parts of them). Internet addresses, `localhost`, `0.0.0.0` and `169.254.x`
  are refused, both as input and as a connection. Exception: `127.0.0.1` (the PC itself) is always allowed. The input
  only accepts the form `xxx.xxx.xxx.xxx` (optionally `/nn` or a mask `255.255.255.0`): only digits, dot, `/` and
  comma, at most 80 characters, each number 0–255. Stored in `%APPDATA%\TURZX.SC.Web\settings.json`.
  All other connections are closed without an answer. On the PC: `http://127.0.0.1:8650/`.
* **Tokens:** up to 4 slots, 8 digits each, created with key **N**. Enter it once on the tablet; after that the
  tablet stays logged in (cookie), even after restarting the PC or the program, **until the token is deleted in the
  window**. One token belongs to one tablet: if it is entered on a second one, the first is logged out.
* **At most 3 tablets at once** (`--clients`). A fourth gets “Es schauen schon 3 Tablets zu” (3 tablets are already
  watching).
* 5 wrong tokens from one address block it for 1 min (then longer); more than 20 failed attempts per minute block
  all logins for that minute.
* Stored in `%APPDATA%\TURZX.SC.Web\tokens.json` (tokens and only a hash of the tablet session). The folder keeps
  its name from before the rename, so tablets stay logged in.
* It is plain HTTP without encryption: meant for the home network, not for the internet / port forwarding.

### Windows Firewall

On first start Windows asks for access: allow **Private networks**. Or, in an admin console, a rule for the local
subnet only:

```
netsh advfirewall firewall add rule name="TURZX ASCT Web" dir=in action=allow protocol=TCP localport=8650 remoteip=localsubnet profile=private
```

## On the tablet

Open the address in the browser, enter the token, done. The picture is drawn **for exactly the tablet's screen**
(real pixels, up to about 7 megapixels) and the layout follows its shape: wide = parts side by side, tall = stacked,
nothing is stretched or cut off. Sharp from a 5" tablet (800 x 600) to a 14" tablet (2048 x 1960), portrait or
landscape. [TURZX ASCT Mini](https://github.com/RaptorSDS/TURZX-ASCT-Mini) shows the same layout from v1.4.0 on the
large Turzx USB displays (from 4.6": 960 x 320, 5.2" 1280 x 720 etc.), landscape or portrait.

Each tablet chooses its **view** (Ansicht):

| View | Contents |
| --- | --- |
| **Beides** (both) | ship and player together, like TURZX ASCT Mini (side by side in landscape, stacked in portrait) |
| **Schiff** (ship) | ship name, master mode, shield ring with ship picture, speed, altitude, heading, G, H2/QT/shield/hull, status chips (landing gear, lights, doors, coupled, cruise, limiter, gravity compensation, transform, night vision, gimbal lock, stagger, countermeasures, G-limit) and the 10 cockpit warning lamps (yellow/red, blinking) |
| **Spieler** (player) | movement and role, aUEC, health, O2, food, water, outside temperature, pulse, air, last event |

Which values are shown comes from the selection list of December 2026. When the game is off or in the menu, all
views show the offline screen.

Tapping shows buttons: **Ansicht** (view: both / ship / player), **Vollbild** (full screen), **Schärfe** (sharpness:
high / medium = less data for weak Wi-Fi), **Abmelden** (log out). Tip: “Add to home screen” opens the page without
the browser bar. Keeping the display on usually doesn't work in the browser without HTTPS: raise the screen timeout
in the tablet's settings.

Preview pictures in all sizes: `TURZX.ASCT.Web.exe --render-samples <folder>` draws them with sample values.

## ASCT Web_IN (RC)

`TURZX.ASCT.WebIn.exe` (in the same release zip) shows 1–3 rows of up to 6 buttons on a phone or tablet
(default 3 × 6: ship power, flight ready, engines, shields, doors, landing gear / NAV, SCM, guns, mining, salvage,
landing / light, night vision, cruise, limiter, gimbals, helmet). A tap triggers the action in the game (`TriggerGameAction`, SC 5.0 and later); lamps show the real
state from the telemetry. Port 8651, own tokens (max. 2 devices), same network rules as ASCT Web.

- In the game also turn on **"Game Telemetry Actions"** (or key **T** in Web_IN, writes
  `server.game.telemetry.trigger.actions.enabled = 1`).
- Own layout: `%APPDATA%\TURZX.SC.WebIn\buttons.json` (key **A** lists all actions the game allows).
- Actions happen **only when you press a button** – no macros, no automation.
- Screen saver as in ASCT Mini: after 15 minutes without ship or on foot the page turns black with a ring and
  drifting stars; a tap brings the buttons back without pressing one.
- The button symbols are the game's UI icons from the official StarDeck plugin by Cloud Imperium Games
  (folder `deck-icons`, own licence in `deck-icons/LICENSE.md`; only as part of this program, free of charge).

| Phone landscape | Phone portrait | Sign-in | Screen saver |
| --- | --- | --- | --- |
| ![Web_IN on a phone, landscape](docs/webin-handy-quer.png) | ![Web_IN on a phone, portrait](docs/webin-handy-hoch.png) | ![Sign-in with token](docs/webin-login.png) | ![Screen saver](docs/webin-bildschirmschoner.png) |

![Web_IN on a tablet](docs/webin-tablet.png)

*Preview pictures with a sample state (in the ship, some lamps on).*

### Licenses and sources (Web_IN)

| Part | License | Source |
| --- | --- | --- |
| Program `TURZX.ASCT.WebIn` (code, page, own line symbols) | PolyForm Noncommercial 1.0.0 ([LICENSE](LICENSE)) | this repository |
| Button symbols `deck-icons/*.svg` (game UI icons, no logos) | CIG asset license ([deck-icons/LICENSE.md](src/TURZX.ASCT.WebIn/deck-icons/LICENSE.md)): only inside free Star Citizen software, not distributed on their own | [cig-oss/sc-stardeck-plugin](https://github.com/cig-oss/sc-stardeck-plugin) |
| Telemetry and action interface (`sc_telemetry_v1.proto`: `TelemetryStream`, `TriggerGameAction`, `ListTriggerableActions`) | Interface by Cloud Imperium Games, for interoperability only | [Star Citizen SDK 5.0 API](https://developers.robertsspaceindustries.com/sc/sdk/5.0.0/api/), [cig-oss/starcitizen-sdk](https://github.com/cig-oss/starcitizen-sdk) (checked against 5.0.4), originally [SpartanWolf723/sc-telemetry-api](https://github.com/SpartanWolf723/sc-telemetry-api) |
| Action names, passphrase, `user.cfg` switches | From the official documentation | [Comm-Link "Introducing Telemetry StarDeck"](https://robertsspaceindustries.com/en/comm-link/transmission/21500-Introducing-Telemetry-StarDeck), SDK docs `docs/telemetry-service.md` |
| Grpc.Net.Client, Grpc.Tools | Apache 2.0 | [grpc/grpc-dotnet](https://github.com/grpc/grpc-dotnet), [grpc/grpc](https://github.com/grpc/grpc) |
| Google.Protobuf | BSD-3-Clause | [protocolbuffers/protobuf](https://github.com/protocolbuffers/protobuf) |
| .NET runtime (standalone zip) | MIT | [dotnet/runtime](https://github.com/dotnet/runtime) |

All license texts: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). This project is unofficial and independent. It is
neither endorsed nor supported by Roberts Space Industries or Cloud Imperium Games.

## Building it yourself

Requirement: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet publish src\TURZX.ASCT.Web -c Release -o out\framework
dotnet publish src\TURZX.ASCT.Web -c Release -p:SelfContained=true -p:PublishSingleFile=true -o out\standalone
```

The `ships` folder belongs next to the EXE. A GitHub release builds both ZIPs automatically
(`.github/workflows/release.yml`).

## Languages

ASCT Web and Web_IN are available in **English** and **German** (console, web pages, the drawn picture, the
default buttons of Web_IN). The texts are in `locales\en.ini`, `de.ini` and `other.ini` next to the EXE.

- Branch **`main`** (the releases) starts in **English**, branch **`deutsch`** starts in **German**. This is for
  fresh installs: **if you have used the program before, it stays German after the update** and everything looks as
  before; another language only with key **G** or `--language en|de|other|auto` (saved).
- **Other languages** you add yourself: translate `locales\other.ini`, set `locale.name`, restart, choose it with
  **G**. Only English and German are maintained; other languages cannot be checked by the author, so pull requests
  with more languages are not merged. Details: [docs/LOCALIZATION.md](docs/LOCALIZATION.md).
- The idea of language files comes from the pull request by **@sKeepers** for ASCT Mini – thank you!

## Project layout

| Folder | Contents |
| --- | --- |
| `src/TURZX.ASCT.Web` | console, token management, subnet filter, small HTTP server, picture rendering, web pages (`wwwroot`) |
| `src/Shared/Telemetry` | gRPC telemetry, values, dashboard drawing, ship picture choice, stars (as in TURZX ASCT Mini) |
| `ships` | ship class pictures and the mapping `ship-kinds.json` |

## Sources and thanks

- **sc-telemetry-api** by SpartanWolf723 ([github.com/SpartanWolf723/sc-telemetry-api](https://github.com/SpartanWolf723/sc-telemetry-api)):
  description of the Star Citizen telemetry (`sc_telemetry_v1.proto`); interface and field names come from
  Cloud Imperium Games.
- **Official sources by Cloud Imperium Games:** [Star Citizen SDK 5.0 API](https://developers.robertsspaceindustries.com/sc/sdk/5.0.0/api/),
  [cig-oss/starcitizen-sdk](https://github.com/cig-oss/starcitizen-sdk), [cig-oss/sc-stardeck-plugin](https://github.com/cig-oss/sc-stardeck-plugin)
  (interface, passphrase, actions; button symbols of Web_IN).
- **Star Citizen Wiki API** ([api.star-citizen.wiki](https://api.star-citizen.wiki), [StarCitizenWiki](https://github.com/StarCitizenWiki)):
  list of all ships and vehicles for `ships/ship-kinds.json`.
- NuGet packages: Grpc.Net.Client and Grpc.Tools (Apache 2.0), Google.Protobuf (BSD-3-Clause),
  System.Drawing.Common (MIT).

Full notices and license texts of third-party parts: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## License

Copyright © 2026 Tobias ([@RaptorSDS](https://github.com/RaptorSDS)).

This project is licensed under the **[PolyForm Noncommercial License 1.0.0](LICENSE)**:

- ✅ use privately, change, share, for hobby, education, research and non-profit purposes
- ✅ condition: the notice about the author (`Required Notice` in [LICENSE](LICENSE)) must be kept with every copy
- ❌ no commercial use (e.g. selling, bundling with sold hardware, building into commercial products)

For commercial use please ask the author first. Parts taken from third parties keep their own license (see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)).
