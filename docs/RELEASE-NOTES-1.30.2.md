# YerelDisk 1.30.2

A local disk-space analyzer for Windows 11 x64, with a Turkish WPF interface.
This update follows 1.29.4. The local versions 1.30.0 and 1.30.1 were not separate
GitHub releases; their changes are included here.

## Download

Download YerelDisk-1.30.2-win-x64.zip, extract the entire folder
and open YerelDisk.exe. The package includes .NET 11.0.0; a separate SDK or
runtime installation is not required. The application is unsigned.

## Changes

- The app, tests and tools now target .NET 11 (`net11.0-windows`).
  The previous release shipped .NET 10.0.15. .NET 11 is a standard-term-support
  release, so a later move to a long-term-support release will be needed.
- Mouse wheel: 36 px per notch at the default three lines (12 px per Windows scroll
  line); it was 24 px, about 0.6 of a table row. The Windows lines-per-notch setting
  and page mode are still followed.
- Smallest window: while a scan warning is shown the page title yields its space, so
  the results table keeps more than three rows instead of about 1.5. The sidebar
  version card is hidden below 790 DIPs instead of being cut off.
- Choosing a Subst drive now says that Subst drives are not scanned and asks for the
  real folder path. Behavior is unchanged: they were already refused.
- All assemblies load native libraries from System32 only. An unused property was removed.
- Twelve new test checks cover gaps found by 27 extra mutation tests, plus six for the
  items above. See the [changelog](https://github.com/Cosmosprey/YerelDisk/blob/main/CHANGELOG.md), [usage](https://github.com/Cosmosprey/YerelDisk/blob/main/docs/USAGE.md) and
  [refresh scopes](https://github.com/Cosmosprey/YerelDisk/blob/main/docs/REFRESH.md).

Known limits (documented, not changed): exclusions ignore letter case, including inside
Windows case-sensitive folders, where a sibling that differs only by case is excluded as
well. Scan time grows roughly with the square of folder depth, which only matters for
trees hundreds of levels deep.

## Privacy

Normal scans read metadata. There is no app networking, telemetry, account or
automatic update code. Saving/opening references, CSV, clipboard and Explorer
are explicit actions. Optional Remember preferences are local. References and
exports can contain private paths; references are not encrypted. Review clues
do not prove safe deletion or current use. [Data scope](https://github.com/Cosmosprey/YerelDisk/blob/main/docs/PRIVACY.md).

## Verification and publication status

Local source runs passed 1,609 Normal and 195 Native assertions (1,804 across 47 suites)
with .NET SDK 11.0.101, with no failures or skips. Counts describe assertions, not
independent scenarios or a real-world accuracy percentage. One interface check that
waits for the mouse-wheel scroll position failed once under load and was made to wait for
the expected position; the same code then passed.

GitHub Windows CI for commit 12c982f succeeded: SDK 11.0.100 setup, self-contained ZIP
publication, and 1,609 Normal assertions (36 suites) against the published DLLs. The
195 Native assertions ran on the source locally, not in CI. The downloaded package was
checked before this release: the ZIP matches SHA256SUMS.txt, all 417 file hashes in the
package match, the source manifest equals the repository's 80 production sources, and
YerelDisk.exe started from the extracted folder with the bundled .NET 11.0.0 runtime,
showed the 1.30.2 window and closed normally. The checking machine also has .NET installed.

Earlier source audits reviewed 1.29.x. The 1.30.x changes were reviewed by one AI-assisted
audit with generated-fixture probes and mutation tests; this is not independent
validation of every change.

Not checked: a clean Windows machine without .NET, a hands-on scan of a real system drive
with the extracted executable, physical-monitor DPI scaling, keyboard-only use and touchpad
feel. The offscreen WPF tests do not replace those environment checks.

Release assets are only the final ZIP and SHA256SUMS.txt. Do not upload SDKs, caches,
developer package.json, raw local logs, preferences, saved references or private audit
evidence. SHA256 provides integrity checking rather than a publisher signature.
[Windows CI](https://github.com/Cosmosprey/YerelDisk/actions/workflows/ci.yml).