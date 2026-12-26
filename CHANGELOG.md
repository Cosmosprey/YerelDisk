# Changelog

## 1.32.0 — 2026-12-26

### Views

- **Treemap** next to Table and Distribution in the Folders view: up to 48 of the largest matching subfolders as
  proportional tiles, plus grouped tiles for the rest. Click selects, double-click or Enter opens. The area of a
  tile is the percentage that it shows. What was seen of folders whose size is unknown has one grey tile of its own;
  excluded areas are described in text and never drawn as empty space.

### Scan

- Optional **single-pass fast scan** (Settings, this session only): the verification step after the first scan is
  skipped. The result, F6, CSV and summary say so, also when some areas could not be read, and a single-pass result
  cannot be used as a comparison reference or as the base of a fast folder refresh. While it is on, the refresh
  settings say that only a folder refresh, which always verifies, prepares the index, and *Remeasure all* says that
  its result will not be verified. The verified scan stays the default. A file that cannot be opened stays partial
  with a warning; it does not make the whole result unstable.
- A file that fails to open twice in the same way, such as `hiberfil.sys` while Windows runs, counts as unmeasurable
  instead of as a change. It keeps its warning, but it no longer uses up the verification rounds of a drive scan.
- When a folder changed during the scan, its subfolders are checked in the same round instead of the next one.
- A folder that never stops changing no longer makes the whole scan unstable. Only the folder itself is partial and its
  own files unverified; subfolders confirmed in the last round stay usable. The status says how many folders kept
  changing and the CSV lists them.
- **Remeasure all** and the full-scope fallback of a folder refresh accept such a partial result, and also one where a
  root was missing both before and now. They refused both after a complete scan. A changed root or disk, a change at an
  unknown place and a root that is worse off than before are still refused.
- **ReFS / Dev Drive:** Windows gives every file whose ID does not fit into 64 bits the same value. Such files were taken for
  one single file: almost all of them were missing from the totals, each with a false warning about a moved file. That value now
  counts as "no ID", like 0. Names of a hard-linked file cannot be matched without an ID, so its allocated space may be counted
  more than once; the file says so and counts as an incomplete measurement. Tested only with simulated IDs.
- **Copied disks:** a disk that was copied sector by sector has the serial number and the file IDs of the original. When both were
  scanned together, the files of the first one were taken for files that had moved to the second, so the first disk looked almost
  empty. The GUID that Windows gives each volume now tells them apart, also when a folder is refreshed. Hard links between two
  selected folders of one volume are still counted once. Tested only with simulated disks.
- The scan no longer mistakes its own effect for a change. Opening a file makes NTFS refresh the size and date in the
  folder listing, so files with several hard links and files that another program keeps open caused needless rounds.

### Scan comparison

- Large folders that only one of the two scans has seen are no longer missing from the result. On a system drive most parent
  folders are read only in part, so a new folder of 50 GiB counted as "could not be compared" and was not among the largest
  differences. **Newly seen** and **No longer seen** now list such folders from 100 MiB, the 20 largest of each, always with the
  note that their absence was not verified. They are not mixed with the verified differences and never shown as `+50 GiB`.
- The first sentence of the result names these folders, their total and the largest one, also when no verified difference was
  found. A folder that was opened from one of the two lists has a button that leads back to it.
- Subfolders whose difference is not known are ordered by the size that is known instead of by name, so that the largest part of
  a newly seen folder comes first.
- A screen reader reads the path, both sizes and the difference of a row instead of an internal record.
- The list keeps at least two rows in the smallest window, also in English, where the file buttons took a second line. The
  explanations are short enough not to be cut off where Windows draws the font a little wider.

### Fixes

- **Small and scaled screens:** at 150% on a 1920x1080 screen the Settings page lay behind the language button. The pages in
  the sidebar now scroll, and the main window opens maximized where it would be lower than its design.
- **Widths that were dragged stay:** the details panel jumped back to its usual width at the next search, sort, folder or change of
  the window, and the columns at the next page or measurement. Both keep their width now, the columns for each list, also when the
  language changes. They are kept until the application is closed and are not written to the disk; *Restore defaults* resets them.
  The panel always leaves the list 600 units, about the room it had so far in the narrowest window that shows both.
- **Lines between the column headers:** a column could be made wider at the edge of its header, but nothing showed where that edge was.
  Every table now has a thin line there, in both themes, and none behind the last column. The lines take no room.
- **Fast refresh, said honestly:** Settings recommended the 128 MiB index "for fast refresh" and called an index ready that could
  not be used. A drive with 1.4 million files needs over 500 MiB, and a single file without a complete measurement rules out the
  fast way as well, so that every folder refresh measured the whole drive. After a scan, Settings now shows the size of the index
  that this result needs and lists all reasons against a fast refresh: size, working memory, folders that kept changing, files
  without a complete measurement. The button hint shows the same, and the notice after a refresh names the actual reason.
- **Keyboard browsing:** opening a folder lost the keyboard focus, and the way back to the list took about twenty Tab
  presses. The focus now goes to the first row, marked by two lines and not selected, so that Refresh folder and File
  structure still mean the open folder. Going up selects and focuses the folder that was left. Sorting and opening a
  folder from the comparison window keep the focus in the list. Focus in the search box or on a button is left alone.
  Enter opens the row that has the focus, also when another row is selected, and does nothing on a folder that cannot be
  opened; it moved on to the next row, so that a second Enter opened the wrong folder.
- A folder opened from a scrolled list starts at its largest subfolder again; the list kept the old scroll position.
- **Personal notes** on review candidates survive *Remeasure all* and a folder refresh as long as the path is still a candidate.
  Refreshing a single folder deleted all of them. They are still kept only in memory, and a new full scan starts without notes.
- **CSV report:** the window now says that the report was saved, with the time and the file name; it said nothing before. While a
  report is being saved, the button is off. A new attempt removes the error of the last one, which stayed on the screen even
  after a report was saved. Closing the window at the moment when a report was finished could crash the application.
- **Error box:** an error had the colour of a selected row and looked less serious than the ordinary notice below it. It now has a
  heading, a thick edge, colours of its own in both themes and a *Close* button. Opening a location and copying a path remove
  the last error as well. In the smallest window the scope notice is shortened meanwhile, so that the list keeps two rows,
  also where Windows draws the font a little wider.
- A CSV report that cannot be saved is explained in the interface language, with the same texts as in the comparison window; the
  message was always English (`Access to the path is denied.`).
- **CSV and Excel:** a report was always separated by semicolons, so an Excel that expects commas showed every row in one cell. It
  now uses the list separator of the Windows region settings. When both did not match, a file name like `a;=1+1;b.txt` fell apart
  into cells and Excel calculated the middle one. The sign after a `;`, a `,` or a quotation mark inside a cell is now marked with an
  apostrophe, like the one at the start of a cell. Such rare names carry the apostrophe in the report.
- **Scan scope:** a path that was typed but not added is no longer dropped without a word. *Use this scope* adds it to the list
  that is open, folders to scan or excluded folders. If it is not valid, the window stays open, says why and keeps the text.
- **Folders that cover each other:** the scan leaves out a folder below another selected one, but the scope window listed both and
  dropped the lower one without a word. The list now shows what will be scanned. `C:\Users` is not added while `C:\` is selected;
  the text names the folder to remove. Adding `C:\` takes the folders below it out of the list and says how many. The same rule
  holds for the box, for several folders chosen at once and for an old profile. A folder that is not scanned because it is excluded
  is named as such.
- **Scan comparison by keyboard:** the same rules hold in the comparison window. Enter opens the row that has the focus and does
  nothing on a folder without subfolders. Opening a folder focuses its first row; going up selects and focuses the folder that
  was left. The buttons of the window no longer lose the focus after they were used.
- **Treemap by keyboard:** Space selects the focused tile, and entering a folder or going up keeps the focus in the map.
- **Screen reader:** folder and candidate rows were read as `YerelDisk.FolderEntry` or as an internal record. A row and its first
  cell now say the name, the size with *partial* or *last measurement*, and the warnings; the other cells say what they show. The
  buttons `↑` and `×`, the personal note, the lists of the scope window, the pages in the sidebar and the choices of every box have
  names as well, in the language of the interface. Tried with the interfaces that Windows uses, not yet with Narrator itself.
- **Treemap with a screen reader:** the tiles had names, but Windows was never told about them. The map is now a list, and every
  tile an entry with its folder, size, share and whether it is selected. It can also be selected and opened from there.
- File structure, Scan comparison and Recent references are fitted to the work area like the other windows; the Close button
  of File structure lay behind the taskbar at 150%.
- The result cards, summary, distribution and treemap follow a TR / EN switch at once. The cards kept the number
  format of the old language until the next measurement (`4.39 MiB` next to `2,96 MiB`).
- Search finds names with `i`, `I`, `ı` and `İ` in both interface languages. In the Turkish interface `intel`
  did not find `Intel`; in the English interface `istanbul` did not find `İstanbul`. Sorting still follows
  the interface language.
- `C:` without a backslash meant the current folder of that drive, which is the folder of the application after a start from
  Explorer. A drive letter alone is now the whole drive, and `C:folder` is refused with the right spelling.
- **File structure** showed *Could not be measured* or *partial* for the files directly in a folder when only something far below
  it had not been read. The row now depends on the list of the folder itself.
- Stopping *Remeasure all* or a folder refresh while its list was being sorted was reported as an error, in English. It is a stop.
- After a folder refresh the times of the measurements are written like all other dates of the language: `12/3/2026 5:05:00.007 PM`
  in English. `03.12.2026` was used in both languages and reads as the 12th of March there.
- The yellow notice about a single-pass scan said twice that the verification was skipped.
- *Restore defaults* can change the language. Rows that were drawn afterwards kept the number format of the old one.
- **Recent references:** switching *Remember on this computer* on replaced the list that another window had saved, and also a file
  that could not be read for a moment. The entries are now added to it, the other window goes on remembering, and a default
  folder that only the other window has chosen is kept. A file that cannot be read is not replaced; the message says so.
- When the file with language and theme was deleted or damaged while the application was open, the next change of one of them
  saved the default of the other. The dark theme was light again after a restart. Both are saved as they are shown.
- **Scan scope:** loading a profile replaced folders that had been added by hand without a word. The window now says how many paths
  of the previous list are not in the profile, and *Back to the previous list* restores them.
- When the recent references could not be saved, the warning stood behind the text about the comparison and was cut off in a small
  window. It comes first now.
- A maximized window forgot the size it had before when the language was changed, at the latest at the second change.
- **Sorted column:** nothing showed by which column a list is sorted. An arrow above the title does now, in both themes and also in the
  narrowest column, where it leaves the title alone. It stays when a folder is opened, searched or measured again.
- In English two titles of columns were cut off in the smallest windows: *Latest measurement* in the scan comparison, which is
  *Latest* now, and *Count share* in File structure.
- Titles such as *Allocated space¹* and *Warnings*, and *Ayrılan alan¹* in Turkish, were cut off in a narrow list. No column can be
  narrower than its title in either language now; the first column gives the room, so that the list still fits.
- **Main buttons:** the white text of *New full scan* could hardly be read on the light blue of the dark theme, and in both themes
  not while the button was off. The text now has a contrast of at least 4.5 to its button, also under the mouse, pressed and off;
  pressing one is visible, and so is the keyboard focus on it.
- **Dark title bars:** in the dark theme the title bars stayed light. They follow the theme now in every window, also when it changes
  while a window is open.
- The scope window wrote in a smaller size than all others.
- The *TR / EN* button did nothing while a scan was running, without saying so. It is off then, also while a report is saved or the
  application records are read, and its hint names the reason.
- A double-click with the right mouse button opened folders like one with the left button, in the list and in the scan comparison.
- **Scope window by keyboard:** Enter adds the path in the box, and accepts the scope when the box is empty or the list has the focus.
  Delete takes the selected folders out of the list; in the box it still belongs to the text. A *Cancel* button stands beside
  *Use this scope*.
- **Space distribution by keyboard:** opening a folder with its arrow lost the keyboard focus. It goes to the first arrow of the new
  folder, and going up returns to the bar of the folder that was left, as in the table and the treemap.
- A screen reader now announces the error box and the "Report saved" message when they appear, each of them once. Until now they
  appeared silently, away from the keyboard focus.
- **Folders that stay locked:** a folder that another program holds open during the whole scan was reported as "kept changing", and
  the scan counted as unstable. It is still tried again in every round and measured when the lock ends. If every attempt fails with
  the same error, it is shown as unmeasured, with its warning, and no longer counts as a change.
- **Unexpected errors:** the program closed without a word. It now hides its windows, so that no half-finished result stays on the
  screen, explains that it is going to close and offers *Copy error text*. The text can contain paths and is not written anywhere.
- A reference file made to do harm could keep the scan comparison busy for minutes, and the window could not be closed. The scopes
  are compared first now, so a file that does not fit the current scan is refused at once.
- Saving a reference to OneDrive, where Windows often keeps Documents and the desktop, was refused with a message about the scan
  scope. The message now names the reason and asks for a local folder.

## 1.31.0 — 2026-12-15

This collects the local 1.30.3 audit fixes (never a separate GitHub release), the move to
.NET 11.0.1 and the English interface since 1.30.2.

### Interface language and theme

- The interface is available in Turkish and English. The Turkish text is the catalog key;
  `Kaynak/Core/Localization/en.json` (about 1,100 entries, embedded) holds the English text, and a missing
  entry falls back to Turkish. The **TR / EN** button in the sidebar rebuilds the window for the same
  view model, so the scan result, selection and session lists are kept. Numbers, percent and dates follow
  one culture pair (tr-TR or en-US).
- Language and colour theme are remembered in `%LOCALAPPDATA%\YerelDisk-ayarlar.json` (version,
  language, theme). The file is written only when the user changes one of them, never at start-up, never
  holds paths or scan data, and failures are silent (the session continues in memory). *Restore defaults*
  returns both to the defaults and deletes the file. Profiles and recent references stay opt-in.
- Known limits: texts already stored in a result (for example scan warnings) keep the language they were
  written in until the next measurement; the English translation has not been reviewed by a native speaker.
- English texts agree with their counts ("1 root", "2 roots", "was" / "were"): the catalog uses a `{i?one~other}`
  marker that `L.F` resolves, and a test rejects a plural noun after a count without one.

### Audit fixes (Gemini findings verified by Claude)

- Closing the window while a scan starts from Settings no longer throws `ObjectDisposedException`.
- A sibling skipped inside a case-sensitive folder keeps its row; a drive root's name is never empty;
  collected application records stay readable when the read budget is exhausted; size and percent
  boundaries are consistent (1,024.00 KiB, 0.0%, 100.0%).
- A damaged profile file can be switched off with *Remember*; CSV files are written atomically and the
  header notes are independent of filters; refresh counters accumulate; changed-folder lookup uses a
  hash set; file standard information is read only when needed; the reference library checks cloud and
  recall attributes like the profile store.

### Platform

- The portable package includes .NET 11.0.1 (it was 11.0.0). `global.json` still selects SDK 11.0.100 or
  a later patch in that band.

### Tests

- New suites: Localization, LocalizationUi, Appearance (Normal) and AppearanceNative (Native). Local source
  runs passed 1,732 Normal and 213 Native checks (1,945 across 51 suites).

## 1.30.2 — 2026-12-12

This collects the local 1.30.0, 1.30.1 and 1.30.2 changes since 1.29.4. Those local
versions were not separate GitHub releases.

### Platform

- Move the app, tests and tools to .NET 11 (`net11.0-windows`). `global.json`
  selects SDK 11.0.100 (latest patch); the portable package includes .NET 11.0.0.
- Validation scripts pass `-NoTypeInformation` to `Export-Csv` only on Windows
  PowerShell 5.1; PowerShell 7 no longer prints obsolete-parameter warnings.

### Behavior

- Mouse wheel: 12 px per Windows scroll line, 36 px per notch at the default three
  lines (it was 24 px, about 0.6 row). The Windows lines-per-notch setting and page
  mode are still followed.
- Smallest window: while a scope warning is shown the page title is hidden, so the
  results table keeps more than three rows instead of about 1.5. The sidebar version
  card is hidden below 790 DIPs instead of being cut off.
- Choosing a Subst drive now says so (the old text mentioned links or a moved folder).
  Subst drives are still not scanned.

### Hardening and cleanup

- All assemblies load native libraries from System32 only
  (`DefaultDllImportSearchPaths`). Removed the unused `FileEntry.Extension`.

### Tests

- 12 new checks close gaps found by 27 additional mutations (difference sign, share
  label threshold, single SDK marker, cache/temporary filter, case-insensitive search,
  compact-reference path/size checks, reference-library removals) plus 6 for the items
  above. 1,609 Normal + 195 Native checks pass locally with SDK 11.0.101.

### Known limits (documented, unchanged)

- Exclusions ignore letter case, including inside case-sensitive folders.
- Scan time grows roughly with the square of folder depth; irrelevant for normal trees.
## 1.29.4 — 2026-11-23

This source/package update collects local changes since the last public release,
1.18.0. Local version increments between them were not separate GitHub releases.

### Corrections after source review

- Increase the comparison dialog's minimum height from 500 to 540 DIPs so
  compact layouts retain two table rows across Windows frame/font differences.
  Its default size and the existing layout assertion remain unchanged.

- Same-root, non-hard-linked duplicate file identities contribute once to count,
  logical size and top-K. The largest observation is retained as explicitly
  uncertain; this is not a claim about the current path or latest version.
- Cross-root movement removes stale index inputs as well as stale table entries.
  Unsafe observations remain qualified in both presentation and index metadata.
- Wholly unavailable scans cannot become references. Healthy roots in a partial
  multi-root scan remain eligible; failed review views explain missing trusted data.
- Remeasure from Settings first displays the old result table. Full-path search
  and review feedback cannot change the frozen replacement state.
- Reject case-insensitive duplicate/nested reference roots and impossible
  reliable parent/child size totals while preserving case-sensitive sibling paths.
- Known measurement-history limits bypass unnecessary selected scans and show
  their own fallback reason. Admission checks the old pool's minimum scratch
  cost. Details distinguish sub-second refresh times and older refreshed areas.

### Added

- Folder-level measurement references, compressed bounded storage, later-scan
  comparison and a recent-reference library.
- Reusable root/exclusion profiles, with explicit optional local remembering.
- A file-population view to distinguish many small files from a few large ones.
- Selected/open-folder refresh using a session-only 64/128 MiB metadata index;
  original-scope fallback reasons and transactional result replacement.
- Explicit refreshed/older/mixed measurement times in tables, details and CSV;
  mixed results cannot be treated as one fresh full reference.

### Changed and fixed

- Clear new-full-scan, remeasure-all and root-refresh actions and visible targets.
- More compact lists, smoother scrolling, and unknown sizes below measured values.
- A bounded initial top-K buffer reserve reduces temporary managed allocation
  in controlled comparisons. There is no general speedup or RAM-cap claim.
- Developer resource fixtures now follow the selected workloads. A many-files
  run no longer creates unused 32 GiB logical sparse files. Sparse-only runs
  omit the many-file tree, invalid filters fail before generation, and reused
  datasets must cover the requested cases. Summary counts use actual dataset records.
- Production-source Git attributes preserve exact input bytes so a fresh checkout
  can match the portable package's source manifest without line-ending conversion.
- Privacy documentation describes the actual saved reference fields: folder
  logical sizes and reliability, scope, measurement time and volume identifiers.

### Distribution and verification

- Independent expected-value accounting tests, adversarial path-prefix cases,
  resource-reservation guards and curated mutation examples. The latest
  local main-build and published-DLL runs each recorded 1,591 Normal + 195 Native
  = 1,786 passing checks across 47 suites, with no failures or skips.
  These are assertions, not 1,786 independent scenarios or a real-world accuracy score.
- Portable publishing targets Microsoft .NET 10.0.15 and SDK 10.0.404. Public
  documentation remains English; the application interface remains Turkish.

Reference/profile persistence is opt-in. Saved references, preference records and
exports can contain private paths. No networking or scanned-file cleanup commands
were added. See [privacy](docs/PRIVACY.md) and [release notes](docs/RELEASE-NOTES-1.29.4.md).

## 1.18.0

First GitHub release of YerelDisk. It uses the scan and classification code
from the local 1.18.0 application.

- Portable Windows x64 ZIP with the .NET runtime, SHA256 checksum, and license notices.
- WPF interface, multiple scan folders, exclusions, large files, and disk usage distribution.
- Experimental review candidates, other large areas, and explanations available through F6.
- Optional local installation records and path matches, with CSV inclusion off by default.
- A clean source and test repository, sample screenshots, and Windows CI.
- An earlier local verification pass completed 866 Normal checks with the
  existing Core. The 117 Native checks were outside that pass. The release notes
  report GitHub distribution checks separately from the earlier results.
- GitHub preparation passed 983 checks on a clean source copy and 983 checks
  in a separate run against the portable package DLLs (866 Normal and 117 Native).
  GitHub Windows CI also built the package and passed 866 Normal checks against
  its DLLs. The Native group was outside this first CI release run. Repeated
  checks count as repetitions of the same catalog, with independent review
  recorded separately.

Review candidates remain experimental. Current use and safe deletion are
unverified. [Usage guide and known measurement limits](docs/USAGE.md).
