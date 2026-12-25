# Localization

ASCT Web and ASCT Web_IN are available in **English** and **German**: the console window, the web pages, the drawn
Star Citizen picture of ASCT Web and the default buttons of Web_IN. These two languages are maintained by the
author. Other languages are **not shipped**, because the author cannot check them: every user can add an own
translation with the template [`locales/other.ini`](../locales/other.ini).

The build on branch `main` starts in English, the build on branch `deutsch` starts in German
(`src/Shared/Localization/LanguageDefault.cs`); both contain the same files and can switch with key **G**.
This default is only for fresh installs: when the program already ran on this PC (files in its
`%APPDATA%\TURZX.SC.Web` or `%APPDATA%\TURZX.SC.WebIn` folder, made by the German-only versions) and no language is
saved yet, it keeps German (`ConsoleSetup.InitLanguage`), so an update never changes what you see.

The same small `key=value` localizer as ASCT Mini is used (idea and first implementation: pull request by
@sKeepers for ASCT Mini). Both programs read the same three files.

## Files

| File | Purpose |
| --- | --- |
| [`locales/en.ini`](../locales/en.ini) | English catalog; also the final fallback |
| [`locales/de.ini`](../locales/de.ini) | German catalog (the original program texts) |
| [`locales/other.ini`](../locales/other.ini) | template for an own language (starts as the English text) |
| `src/Shared/Localization/Localizer.cs` | parser, catalog loader, fallback and language selection (same as ASCT Mini) |
| `src/TURZX.ASCT.Web/PageText.cs` | fills `{{t:key}}` and `{{lang}}` in the web pages and scripts when they are sent |

The files are embedded in both EXEs **and** copied to `locales\` next to them (also for the standalone
single-file EXE). An edited external file wins over the embedded copy; missing keys show the English text.
Format, escapes (`\n`, `\\`) and placeholder rules are the same as in ASCT Mini: keep keys and `{0}` `{1}`
untouched, save as UTF-8.

## Choosing a language

- Key **G** in the console window: list of languages, `A` = Auto (Windows language). Applies at once to the console,
  the picture (next frame) and the web pages (reload them in the browser).
- Or start with `--language en|de|other|auto`.

The choice is saved as `"Language"` in the program's `settings.json` (`%APPDATA%\TURZX.SC.Web\settings.json` or
`%APPDATA%\TURZX.SC.WebIn\settings.json`). Web_IN writes its default `buttons.json` once, in the language of that
moment; your own button labels in `buttons.json` are never translated.

## Your own language

1. Open `locales\other.ini` next to the EXE, set `locale.name` (for example `locale.name=Français`), translate the
   values right of `=`. Save as UTF-8.
2. Restart and choose it with key **G**. For several own languages copy it to `locales\<code>.ini` (e.g. `fr.ini`).

Only English and German are maintained in this repository. **Pull requests with further languages are not
merged**; please share your own file with others yourself. Corrections to `en.ini` and `de.ini` are welcome.

## Not translated

Product and game names, game option names quoted in sentences (`Game Telemetry`, `Local Only` …), telemetry
data from the game (ship, location, mission), action names (`v_power_toggle` …), and error details from Windows,
.NET or gRPC.
