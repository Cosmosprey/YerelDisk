# Usage and measurement limits

Version 1.29.4 rejects references with no reliable folder measurements and
case-insensitive duplicate/nested roots. Healthy measured areas of partial scans
can still be compared. During filesystem changes, repeated single-link identities
are counted once within a root using the largest uncertain observation; that
representative is not proof of the latest size or a currently usable path.

The interface is available in Turkish and English: the **TR / EN** button in the sidebar switches
the language (only while no scan, refresh or remeasure is running; results, selection and
session lists are kept). The first start follows the Windows display language, and the chosen
language and the light/dark theme are remembered (see [privacy](PRIVACY.md)). Texts that were
already stored in a result, such as scan warnings, keep the language they were written in until
the next measurement. The English names below describe the corresponding actions.

## Scan and browse

1. Choose one or more local folders. To avoid a complete C: scan, select folders
   such as Program Files, Program Files (x86) and ProgramData individually.
   Exclude unwanted branches in the same scope dialog.
2. **New full scan** uses the configured next-scan roots/exclusions and clears the
   old result when it starts. Stop can leave explicitly partial results.
3. Browse folders by double-click/Enter; go up with Alt+Up. Opening a folder moves
   the keyboard focus to its first row without selecting it; going up selects the
   folder you left. In the treemap, Space selects the focused tile. Ctrl+F searches the
   current view; Esc or the clear button clears the search. F6 opens details.
4. **Save CSV** exports visible rows in their applied filter/sort order. Opening
   a location shows it in Explorer without executing the selected file.

The cells of a CSV report are separated by the list separator of the Windows region
settings, because that is where Excel splits a file: a semicolon on a Turkish Windows,
usually a comma on an English one. The language of the application does not change it.
A program that expects another one can be told so when it imports the file.

A cell never starts with `=`, `+`, `-` or `@`, and neither does the text right after a
`;`, `,` or `"` inside it: an apostrophe is put in front, so that a spreadsheet does not
calculate a file name. A file that is really called `a,=1.txt` therefore appears as
`a,'=1.txt` in the report, also in its path. Such names are rare; names with a space
after the comma, like `Report, -draft.txt`, are not changed. Remove the apostrophe
before you use such a path elsewhere.

Verification and bounded repair run over a live filesystem. This is neither an
atomic snapshot nor continuous monitoring. Watch status and warning labels.
Unknown/partial/previous measurements are not zero-sized or empty folders.
A folder that still changes in the last round is partial and its own files stay
unverified. Subfolders confirmed in that round stay usable. The status shows how
many folders kept changing; the CSV report lists them. A file or folder that another
program keeps locked is tried again. If it never opens, it is shown as not measured,
with a warning, and does not count as a change.

### Single-pass scan

A normal scan has two parts: it measures every folder, then it checks all of them again
and measures those that changed in between. **Settings → Single-pass fast scan** leaves
out the second part. The result is there sooner, but changes during the scan can go
unnoticed.

- The status, F6 and the CSV report say that the result was not verified.
- Such a result cannot be saved as a reference or compared with one, and it cannot be
  the base of a fast folder refresh. Refreshing a folder always verifies: it measures
  the whole scope once and prepares the index if it can.
- **Remeasure all** follows the setting as well.
- The setting is off at every start.

## Views

- **Folders:** measured logical/allocated sizes, table, file-population summary,
  and distribution of the 12 largest matching subfolders plus remaining groups.
  Distribution percentages use the current folder's measured logical total.
- **Treemap** (in Folders, next to the table and the distribution): the 48 largest
  matching subfolders of the open folder as tiles. The area of a tile is the percentage
  that it shows. All other matching folders, folders outside the search, and the files
  directly in the open folder have one tile each. What was seen of folders whose size is
  unknown is one grey tile; the folders themselves may be larger. Empty and excluded
  folders have no tile; the text below names their number. Click or Space selects a tile
  and shows its details, double-click or Enter opens the folder, Alt+Up goes back. The
  tiles show logical sizes, not space that can be freed.
- **Large files:** the largest K retained files, independent of the open folder.
  It is a limited set, not a listing of every scanned file.
- **Review candidates / Rule matches:** purpose/risk clues, removal effects and
  a suggested first check. Personal assessment notes are kept in memory only. They
  survive **Remeasure all** and a folder refresh as long as the path is still a
  candidate in the new result; refreshing one folder does not change the notes in
  other folders. A note whose path is no longer a candidate is dropped. **New full
  scan** and closing the application delete all notes; a CSV report keeps a copy.
- **Other large areas:** measurable, non-overlapping subtrees without a recognized
  purpose. Direct files in roots/split ancestors are inspected through Large files.
- **Warnings:** access errors, missing measurements and unverified locations.

An included parent can contain excluded descendants. Its total covers the scanned
portion; the excluded branch has no measured contents. Review the scope in F6.

## Folder measurements and comparison

After a completed, compatible full measurement, open **Scan difference**, save
that measurement as a reference, then scan the same scope later and open the
reference to compare. The reference stores folder measurements and scope, not
file contents or a complete per-file history. Compressed `.yereldisk` files are
bounded and integrity-checked; older supported JSON references can also be read.
Compression and checksums provide no encryption or authenticity guarantee.

**Largest differences** ranks only verified differences: both measurements know the
size, or the parent folder was read completely and proves that the folder did not
exist. A system drive is almost never read completely. User profiles, for example,
hold junctions that are not followed. Folders that only one of the two scans has seen
in such places are therefore listed on their own:

- **Newly seen:** in the latest measurement, not seen in the reference.
- **No longer seen:** in the reference, not seen in the latest measurement.

Their absence in the other scan could not be verified, so no difference is shown. A
folder may have been there and not have been read. A moved folder can be in both
lists. The lists hold folders of at least 100 MiB, the 20 largest of each; the number
and the total cover all of them. Only the topmost folder is listed. If that folder
was itself read only in part, the measured folders inside it are listed instead. A
folder is left out if its size is unknown, if the names differ only by letter case or
if the other scan could not read its parent folder at all.

Keep reference files in an ordinary local folder. A cloud folder such as OneDrive is
refused, because the app does not go through links and cloud folders; on many
computers Documents and the desktop are in OneDrive. Downloads usually is not.

The reference library shows up to 10 recent entries and can remember a default
save folder. Removing a recent entry only changes the list. Reference files have
no automatic expiration or deletion; manage them separately. Profiles hold up to
20 root/exclusion combinations. Both libraries start session-only; opt into
Remember if you want local persistence. [Stored data](PRIVACY.md).

## Remeasure and refresh

**Remeasure all** uses the current result's original roots and exclusions, keeps
old results visible during preparation, and replaces them only after validation.
Cancellation or failure preserves the old measurement. Editable next-scan paths
are separate. [Selected-folder behavior and fallback](REFRESH.md).

Worker, list and in-memory index options explain their costs in Settings. More
workers do not guarantee a speedup. Auto or 4–6 workers is a reasonable comparison
starting point for a directory-rich SSD workload; test the same scope on your
hardware. The optional 64/128 MiB index is session-only and defaults off. This is
an index accounting budget, not a process-RAM limit. After a scan, Settings says
whether a folder of this result can be refreshed quickly at all, and otherwise why
not. A whole system drive normally does not fit the highest budget.

## Known limits

- Logical size, measured allocated space and recoverable space are different.
  Hard links, sparse files, compression, extra streams and partial coverage matter.
- Reparse points, including some OneDrive/CompactOS/WOF files, may be skipped;
  Windows-folder totals can therefore be incomplete.
- Network/UNC/device roots are rejected. Subst drives are not scanned (the app says
  so; choose the real folder path instead) and short 8.3 names may be rejected by
  canonical-location checks.
- On ReFS (for example a Dev Drive) Windows cannot give every file a 64-bit ID. Hard links
  among such files are not recognized: each name adds the allocated space again, and the
  files count as incomplete measurements. A folder refresh measures the whole scope there.
  This was tested with simulated IDs, not on a real ReFS volume.
- A disk copied sector by sector has the serial number and the file IDs of the original.
  Both can be scanned together: their volume GUIDs tell them apart. If Windows does not
  return the GUID of one of them, equal files still count only once and the earlier disk
  shows warnings and too small a total. This was tested with simulated disks only.
- Exclusions ignore letter case. Inside Windows case-sensitive folders (for example WSL
  style) a sibling that differs only by case is excluded too; check the totals there.
- Very deep folder trees (hundreds of levels) scan slowly; time grows roughly with the
  square of the depth.
- Concurrent changes and unavailable paths can leave warnings or incomplete data.
  No observed warning is a promise that every possible file was measured.
- Mixed-time results cannot be saved or compared as one fresh full reference;
  remeasure the full scope first.
- A comparison does not point out a folder that both scans have seen, that grew or
  shrank, and that was read only in part, such as `Documents` with its junctions. It
  counts as not comparable. Its fully read subfolders are compared as usual; files
  directly in it are not. Open it from **Selected roots** to look at them.
- Real hardware, cloud providers, unusual filesystems, physical DPI/multi-monitor
  setups and long-running stress have limited verification. The supported release
  target is Windows 11 x64; the unsigned package has no automatic updater.
