# YerelDisk 1.31.0

A local disk-space analyzer for Windows 11 x64, now with a Turkish and an English WPF
interface. This update follows 1.30.2. The local version 1.30.3 was not a separate GitHub
release; its audit fixes are included here.

## Download

Download YerelDisk-1.31.0-win-x64.zip, extract the entire folder and open YerelDisk.exe.
The package includes .NET 11.0.1; a separate SDK or runtime installation is not required.
The application is unsigned.

## Changes

- **English interface.** The **TR / EN** button in the sidebar switches the language without
  losing the scan result, the selection or the session lists. The first start follows the
  Windows display language. Numbers, percent and dates follow Turkish or US English
  conventions. The English text is a translation of the Turkish original and has not been
  reviewed by a native speaker; texts already stored in a result, such as scan warnings, keep
  their language until the next measurement.
- **Language and theme are remembered.** Only these two choices are stored, in
  `%LOCALAPPDATA%\YerelDisk-ayarlar.json`. The file is written only when you change the
  language or the theme (never at start-up), contains no folder paths or scan data, and the app
  continues silently in memory if it cannot be written or read. *Restore defaults* in
  Settings (Turkish: *Varsayılanlara dön*) returns both to the defaults and deletes the file.
  Profiles and recent references contain paths, so they stay opt-in and separate.
- **Audit fixes** from an independent review (each finding was verified first): no exception
  when the window closes while Settings starts a scan; the skipped sibling in a case-sensitive
  folder keeps its row; a drive root always has a name; collected application records stay
  readable when the read budget runs out; consistent size and percent boundaries; a damaged
  profile file can be switched off; atomic CSV writes with filter-independent header notes;
  refresh counters accumulate; cloud and recall attributes are refused for the reference library
  too. See the [changelog](https://github.com/Cosmosprey/YerelDisk/blob/main/CHANGELOG.md).
- **.NET 11.0.1** replaces 11.0.0 in the portable package.

## Privacy

Normal scans read metadata. There is no app networking, telemetry, account or automatic update
code. Saving/opening references, CSV, clipboard and Explorer are explicit actions. The app
writes `YerelDisk-ayarlar.json` (language and theme only) when you change them; optional
Remember preferences for profiles and references are local and contain paths. References and
exports can contain private paths; references are not encrypted. Review clues do not prove safe
deletion or current use. [Data scope](https://github.com/Cosmosprey/YerelDisk/blob/main/docs/PRIVACY.md).

## Verification and publication status

Local source runs passed 1,732 Normal and 213 Native assertions (1,945 across 51 suites) with
.NET SDK 11.0.101, with no failures or skips. Counts describe assertions, not independent
scenarios or a real-world accuracy percentage. The new interface-language checks scan the
source and the English catalog for missing, unwrapped or mismatched texts and look for Turkish
text in every main view, dialog and CSV output while English is selected. The maintainer also
tried the English interface, the dark theme, the restart and the *Restore defaults* button by
hand on one Windows 11 machine.

GitHub Windows CI for commit d576c31 succeeded (run 49390524980): SDK setup from `global.json` (11.0.101),
self-contained ZIP publication, and 1,732 Normal assertions (39 suites) against the published DLLs. The
213 Native assertions ran on the source locally, not in CI. An earlier CI run on the previous commit
(0f2fc9f) failed because the local sync had overwritten this repository's own verification scripts
(`-PublishedProductDirectory` was missing); d576c31 restored them. The CI package was downloaded and
checked before this release: the ZIP matches SHA256SUMS.txt (SHA256
2FB314C061227AFCFB1130B0034FCEE6873340C9F22AD17412293845D56D1753, 68,286,210 bytes), all 417 file hashes
in the package match, the source manifest equals the repository's 83 production sources, and
YerelDisk.exe started from the extracted folder with the bundled .NET 11.0.1 runtime, showed the 1.31.0
window and closed normally. The checking machine also has .NET installed.

Earlier source audits reviewed 1.29.x and 1.30.x. The 1.30.3 fixes and the language work were
reviewed by AI-assisted audits with generated-fixture probes and mutation tests; this is not
independent validation of every change.

Not checked: a clean Windows machine without .NET, a hands-on scan of a real system drive with
the extracted executable, physical-monitor DPI scaling, keyboard-only use and touchpad feel, and
the English wording by a native speaker. The offscreen WPF tests do not replace those checks.

Release assets are only the final ZIP and SHA256SUMS.txt. Do not upload SDKs, caches, developer
package.json, raw local logs, preferences, saved references or private audit evidence. SHA256
provides integrity checking rather than a publisher signature.
[Windows CI](https://github.com/Cosmosprey/YerelDisk/actions/workflows/ci.yml).
