# Third-party notices / Fremdteile

TURZX ASCT Web (Copyright (c) 2026 Tobias, GitHub: RaptorSDS) is licensed under the PolyForm Noncommercial
License 1.0.0 (see `LICENSE`). The parts listed below come from other projects and keep their own licenses.

## Star Citizen telemetry API description

File: `src/Shared/Telemetry/Protos/sc_telemetry_v1.proto`

Originally copied from https://github.com/SpartanWolf723/sc-telemetry-api (only `csharp_namespace` was changed);
for Star Citizen 5.0 checked field by field against the official Cloud Imperium Games sources
(https://github.com/cig-oss/sc-stardeck-plugin and the Star Citizen SDK 5.0.4,
https://developers.robertsspaceindustries.com/sc/sdk/5.0.0/api/) and wire-identical with them. The
service, message and field names describe the local telemetry interface of the Star Citizen client by Cloud
Imperium Games; they are reproduced only for interoperability. The PolyForm license of this project does not
apply to this file.

## Star Citizen deck symbols (ASCT Web_IN)

Files: `src/TURZX.ASCT.WebIn/deck-icons/*.svg`

Symbols from the official StarDeck plugin by Cloud Imperium Games (https://github.com/cig-oss/sc-stardeck-plugin),
used under the CIG asset license that is included as `src/TURZX.ASCT.WebIn/deck-icons/LICENSE.md`. They may only
be used inside free Star Citizen related software, not distributed on their own; no logos are included. The
PolyForm license of this project does not apply to these files. This project is unofficial and independent.
It is neither endorsed nor supported by Roberts Space Industries or Cloud Imperium Games.

## Ship and vehicle list

File: `ships/ship-kinds.json` (class names and display names of all ships and vehicles)

Data from the Star Citizen Wiki API, https://api.star-citizen.wiki (https://github.com/StarCitizenWiki),
generated with `update-ship-kinds.ps1`. Ship names are property of Cloud Imperium Games. The PolyForm license
of this project covers only the mapping to picture kinds, not the names themselves.

The ship-class pictures in `ships/_*.png` were drawn by a program of TURZX ASCT Mini (same author) and are
covered by this project's license.

## NuGet packages (included in the release builds)

| Package | License | Source |
| --- | --- | --- |
| Grpc.Net.Client, Grpc.Net.Common, Grpc.Core.Api | Apache-2.0 | https://github.com/grpc/grpc-dotnet |
| Grpc.Tools (build only) | Apache-2.0 | https://github.com/grpc/grpc |
| Google.Protobuf | BSD-3-Clause | https://github.com/protocolbuffers/protobuf |
| System.Drawing.Common | MIT | https://github.com/dotnet/winforms |
| .NET runtime (standalone build) | MIT | https://github.com/dotnet/runtime |

The full license texts are available at the source links above.

## Trademarks

Star Citizen®, Roberts Space Industries® and Cloud Imperium® are trademarks of Cloud Imperium Rights LLC.
TURZX is a name of its respective owner. This is an unofficial fan project, not affiliated
with or endorsed by any of them.
