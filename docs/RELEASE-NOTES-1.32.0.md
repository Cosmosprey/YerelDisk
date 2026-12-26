# YerelDisk 1.32.0

A local disk-space analyzer for Windows 11 x64 with a Turkish and an English interface. This
update follows 1.31.0. It adds a treemap and a faster scan mode, and it makes the scan of a
whole drive easier to trust and to compare.

## Download

Download YerelDisk-1.32.0-win-x64.zip, extract the entire folder and open YerelDisk.exe.
The package includes .NET 11.0.1; a separate SDK or runtime installation is not required.
The application is unsigned.

## Changes

- **Treemap.** The largest subfolders appear as tiles next to the table and the distribution.
  The area of a tile is the percentage that it shows. Click selects, double-click opens.
- **Single-pass scan.** An optional setting skips the check after the first pass. The result is
  there sooner, but changes during the scan can go unnoticed. It is marked as not verified and
  cannot be used as a reference.
- **New and missing folders in the scan comparison.** Folders of at least 100 MiB that only one
  of the two scans has seen are listed as *Newly seen* or *No longer seen*, the 20 largest of
  each. On a system drive they were left out before. Their absence in the other scan is not
  verified, and the list says so.
- **Scans of a whole drive.** A folder that keeps changing, or a file or folder that stays
  locked, no longer makes the whole result unstable. Only that place is marked.
- **Fast refresh, said honestly.** After a scan, Settings says whether a single folder can be
  refreshed quickly and names the reasons if not. A whole system drive usually cannot.
- **Small and scaled screens.** Every page can be reached at 150% scaling, column titles are no
  longer cut off, an arrow shows the sorted column, and widths that you drag stay until you close
  the app. In the dark theme the title bars are dark and the main buttons readable.
- **Keyboard and screen readers.** The focus stays in the list when a folder is opened or left.
  Rows, tiles and buttons have proper names, and errors and saved reports are announced.
- **Search** finds names with i, I, ı and İ in both interface languages.
- **CSV reports** use the list separator of Windows, so that Excel splits them into columns, and
  the window says when a report was saved.
- **Personal notes** on review candidates survive *Remeasure all* and a folder refresh.

All changes are in the [changelog](https://github.com/Cosmosprey/YerelDisk/blob/main/CHANGELOG.md).

## Privacy

There is still no networking, telemetry, account or automatic update. Normal scans read metadata,
not file contents. The app remembers the language and the theme by itself, and profiles and recent
references only with *Remember*. After an unexpected error it shows the error text and closes; the
text can contain paths and is not saved or sent. References and CSV reports can contain private
paths. Review clues do not prove safe deletion or current use.
[Data scope](https://github.com/Cosmosprey/YerelDisk/blob/main/docs/PRIVACY.md).

## Verification and publication status

Local source runs passed 2,491 Normal and 262 Native assertions (2,753 across 59 suites) with
.NET SDK 11.0.101, with no failures or skips. Counts describe assertions, not independent
scenarios or a real-world accuracy percentage. In a separate experiment the tests detected all
eleven faults that were put into copies of the source on purpose. A scan of a real C: drive was
tried by hand on one Windows 11 machine only. The GitHub run and the checksum of the package are
on the Release page.

Not checked:

- a clean Windows machine without .NET;
- Narrator itself (names and announcements were tested through the accessibility interface of Windows);
- scaling on physical screens;
- the English wording by a native speaker;
- a real ReFS volume and a disk copied sector by sector (both were only simulated).

The offscreen WPF tests do not replace these checks.
