# Current verification

Run `Kaynak/Dogrula.cmd` or `Kaynak/Dogrula.ps1` on Windows x64 with the selected
.NET SDK and WindowsDesktop references. Normal build/test package sources are
empty. User app startup does not run these developer tests.

```powershell
.\Kaynak\Dogrula.cmd
.\Kaynak\Dogrula.cmd -Native
.\Kaynak\Dogrula.cmd -All
.\Kaynak\Dogrula.cmd -All -List
.\Kaynak\Dogrula.cmd -All -KeepFixtures
```

The latest local main-build run recorded 2,491 Normal + 262 Native = 2,753 passing
assertions in 59 suites. Counts include related checks and theme/size repetitions;
they are not independent bug scenarios, an accuracy score or a coverage percentage.
The package must be verified against its own published DLLs as described in
[development](../../docs/DEVELOPMENT.md). Normal includes some real filesystem
fixtures; Native requires hard-link/junction/stream/ACL capabilities. Real user
C:/D: scans, installed-app inventories and arbitrary file contents are not the corpus.

## Catalog

The minimum column is the runner's floor; suites can legitimately report more.

| Suite | Group | Minimum checks | Scope |
|---|---|---:|---|
| AccountingOracle | Normal | 84 | Independent declared-value accounting, 64 seeded cases, alias/volume/unknown-allocation/top-K checks, cancellation and bounded reservations |
| SelectedRefresh | Normal | 76 | Session index preference, the note on whether a fast refresh is possible and all reasons against it, texts that depend on single pass, frozen result scope, personal notes inside and outside the refreshed folder, lease/commit/rollback, mixed times, CSV, native service flow |
| SelectedRefreshUi | Normal | 58 | The Settings note about a drive that no index budget can hold, actual controls and table cells, target labels, fallback reasons, locks, mixed-time details and theme/size checks |
| RefreshExecution | Normal | 45 | Real selected scans, cloned generations, top-K refill, cancellation, final identity checks, fallback, folders that keep changing and growth limits |
| RefreshExecutionNative | Native | 20 | Hard links, streams, junctions, multi-root replay, boundary moves and full-scan parity |
| RefreshPlanner | Normal | 52 | Two-stage decisions, scope/identity/index consistency, single-pass results as an unusable base, prefix siblings, cross-boundary IDs, budgets and OOM policy |
| RefreshPlannerNative | Native | 13 | Real alias creation, exclusions, multi-root scope, unknown junctions and root replacement |
| RefreshIndex | Normal | 56 | The counted size of an index and what rules out a fast refresh, opt-in defaults, immutable pages/slices, budgets, incomplete inputs, cancellation and long-name accounting |
| RefreshIndexNative | Native | 20 | Real metadata capture, links/streams, exclusions, parity, privacy boundaries and cancellation |
| Remeasure | Normal | 85 | Original-scope transaction, old result preservation, personal notes, cancellation, failures, which partial results may replace the shown one, query/report generations and native fixtures |
| RemeasureUi | Normal | 39 | Actual action, old rows/cards during replacement, controls, rollback, navigation and bindings |
| ScanProfiles | Normal | 77 | Bounded profiles, opt-in persistence, conflicts and multi-process merges, corrupt/locked storage |
| ScanProfilesUi | Normal | 42 | Profile editing/reuse, remember choice, conflict actions, themes and compact layouts |
| ScanProfilesNative | Native | 14 | Owned preference data, unchanged scan access, parent links, read-data ACLs and integrity |
| Population | Normal | 41 | Metadata-wide counts independent of top-K, empty files, type/owner bounds and synthetic allocation cases |
| PopulationUi | Normal | 22 | Selection/navigation summaries, F6, both tables, missing data, close/cancel and bindings |
| PopulationNative | Native | 10 | Real links, roots, exclusions, junctions, streams, repair and cancellation |
| CompactMeasurements | Normal | 39 | Legacy JSON, compressed format, long paths, corruption, read/write/expanded-size bounds and atomic writes |
| Comparison | Normal | 110 | Scopes, volume identity, folders that only one scan has seen, supported formats, deep trees, bounded writes and reference preferences |
| ComparisonUi | Normal | 136 | Save/open/recent references, differences navigation, newly and no longer seen folders, keyboard focus, spoken names, smallest window, partial/old/excluded boundaries, async races and errors |
| Inventory | Normal | 63 | Fake/shim local record provider, bounded fields/traversal, path clues, cancellation and CSV opt-in; no real inventory |
| InventoryUi | Normal | 27 | Explicit action, scopes/risks in table/F6, export choice, forgetting, generations and bindings |
| Filtering | Normal | 31 | Visible/hidden reasons, scope boundaries, i/I and ı/İ name search in both interface languages, clear filters, pending query races and report snapshots |
| FilteringUi | Normal | 27 | Actual controls/keys, footer, unsafe-row navigation guards, themes and bindings |
| ClassificationCorpus | Normal | 44 | Reviewable synthetic JSON scenarios; misleading contexts, shared stores, protection, unknown risks; not real-world accuracy |
| OtherAreas | Normal | 40 | Non-overlapping unknown subtrees, protected/recognized branches, direct-file boundaries, races and bounded large-tree presentation |
| OtherAreasUi | Normal | 30 | Compact/large themes, warnings, selection/F6/CSV, navigation and virtualization |
| ReviewGuidance | Normal | 31 | Candidate-specific first checks, risk types, incomplete/excluded evidence and F6/CSV agreement |
| ReviewTable | Normal | 58 | Purpose/signal/effect/first-step cells, uncertainty, compact risk text and virtualization |
| ReviewMetadata | Normal | 55 | Evidence outside top-K, repaired/moved/cancelled snapshots, risk fields and owner allocation bounds |
| ReviewMetadataUi | Normal | 26 | Usage uncertainty, F6/side details, report fields, theme/size checks |
| ReviewMetadataNative | Native | 6 | Alias names versus physical allocation, junction/ACL coverage and fixture data preservation |
| Distribution | Normal | 45 | Shares, groups, unknown/previous observations, search/CSV, navigation and bounded presentation |
| DistributionUi | Normal | 28 | Bars, scrolling, selection, navigation and return to table in both themes/sizes |
| Treemap | Normal | 24 | Squarified layout (areas, no overlap, bounds, extreme ratios), unknown/zero/excluded/filtered/inconsistent totals, single-pass wording and index rejection, 48-tile limit over 100,000 folders and CSV |
| TreemapUi | Normal | 28 | Tiles and usable height in both themes/sizes, what a screen reader is told about them, no needless redraw, click selection, double-click/Enter entry, guarded previous measurements, going up, live language switch of tiles, summary and cards, and bindings |
| NavigationUi | Normal | 50 | Keyboard focus, selection and scroll position after entering a folder, going up, sorting and opening from the comparison window, in the table and the treemap; focus outside the list is left alone |
| PlacementUi | Normal | 168 | Drawn lines between the headers of every table in both themes; widths of the details and the columns kept for the session, also with columns near their minimum in a 1536x824 window, room for the list in small and scaled windows; Sidebar pages reachable by mouse and keyboard in window sizes of 1920x1080 at 100%, 125%, 150% and 175% and 1366x768; main window maximized on small screens; every secondary window fitted to the work area |
| Exclusions | Normal | 61 | Path boundaries, roots, moves/repair/cancel, review scope, CSV and bounded setup |
| ExportUi | Normal | 43 | Saving the CSV report from the main window: notice, disabled button, closing meanwhile, file errors in the interface language; the error box in both themes, by keyboard and in the smallest window |
| AppearanceUi | Normal | 14 | Contrast of the main buttons in every state and both themes; title bars and text size of all windows; the language button that is off while something runs and says why |
| ScreenReaderUi | Normal | 37 | What Windows tells a screen reader: rows and cells of every list, symbol buttons, boxes and their choices, everything that takes the keyboard focus in every page and window, in both languages |
| ExclusionsUi | Normal | 82 | Actual scope editor, a path left in the box, folders that cover each other or are excluded, errors, summary and F6 across themes/sizes |
| ExclusionsNative | Native | 9 | Excluded links/junctions/ACL targets, physical totals and content preservation |
| Application | Normal | 96 | UI-independent scan/query/selection/report/cancel flows, CSV separator of Windows and names that must not become formulas for either separator, single-pass request, labels, CSV mode and comparison lock, and small real fixtures |
| Summary | Normal | 41 | Phase timing, local repair, cancellation, multi-root summary and report fields |
| FileIdentity | Normal | 62 | Files and folders without a usable 64-bit ID (0, and all bits set on ReFS) in totals, hard links, moved items, opening, index, planner and execution; real NTFS IDs stay strict; copied disks with equal serial numbers, two folders of one volume and unreadable volume GUIDs in merging and folder refresh |
| IdentityCapacity | Normal | 10 | Bounded identity reservation, growth, null/zero allocation and early stop |
| Review | Normal | 140 | Rule evidence, scope, SDK markers, type risks, filters/CSV and negative examples |
| ReviewUi | Normal | 19 | Long paths, themes, compact/large layouts, F6 and clues |
| SummaryUi | Normal | 42 | Single-pass setting, warning card and reset, warning visibility, size ordering, scroll arrows and small wheel events |
| Movement | Native | 20 | Cross-root moves/shrinkage, top-K refill and real hard links |
| Recovery | Native | 112 | Stable/changing trees, changes in a folder and below it, folders that never stop changing, stale listings (hard link, open file, extra stream), files that never open, single-pass open errors and multi-root totals, repair, cancellation, root/folder replacement, ACLs and aliases |
| Regression | Native | 17 | NTFS streams, hard links and root/descendant junction races |
| Errors | Native | 12 | Error priority, inaccessible roots, cancellation and multiple roots |
| Appearance | Normal | 35 | Language/theme preference file: no write at start-up, only the two values (no paths or scan data), merging of two windows, reset removes the file, corrupt/oversized/wrong content falls back to defaults untouched, locked file/missing folder/non-canonical path stay silent, a folder with the file's name is never replaced |
| AppearanceNative | Native | 9 | The same file against parent junctions, folder/junction masquerading, cloud/offline placeholders and read-data ACLs |
| Localization | Normal | 33 | Language catalog: placeholder and Turkish-letter checks, code/XAML to catalog parity in both directions (all XAML files), unwrapped Turkish text scan (ASCII-only Turkish words included), unchanged Turkish defaults, English percent/sort/plural forms, leading/trailing whitespace and file-dialog filter parity, count markers and plural agreement, the manual-deletion warning count, Windows language detection |
| LocalizationUi | Normal | 39 | TR / EN switch: model, session lists and event subscription are kept; English window, column headers, scope dialog and sidebar fit in two sizes; no Turkish text in any main view, dialog or CSV while English is selected; TR to EN to TR round trip of the seven choice lists and the personal-note box; language/theme saved on user change, read on restart, cleared by Restore defaults, real %LocalAppData% untouched |
## Evidence and limits

Each run has isolated product/test outputs, source and test-support manifests,
actual DLL dependency checks, raw results and summary JSON/CSV. A source or test
set change during the run invalidates it. A catalog/README mismatch and 17 result
classification counterexamples are checked before tests. Framework-dependent
source tests build a product; `-PublishedProductDirectory` checks a source-matching
self-contained package without rebuilding its DLLs.

PASS requires a successful process, expected ending marker, enough real PASS
records and no error/skip records. Exit 1 means failure or infrastructure error.
Exit 2 reports missing environment capabilities or skipped checks and is not an
all-pass result. Only the selected suites passing yields exit 0; omitted suites
are listed separately. An ACL restoration failure is an infrastructure failure.

Successful owned fixture trees are moved to the Recycle Bin when available.
Failed/skipped/incomplete fixtures stay for diagnosis; no permanent-delete
fallback exists. `fixture-cleanup.csv` records outcomes. Run logs, images,
manifests and build outputs remain local. `-KeepFixtures` also keeps successful
inputs. Empty the Recycle Bin separately if you want to release that space.

The 12,000-file recovery example checks accounting parity, not a speed guarantee.
Synthetic reference expectations reduce shared-implementation blind spots but
cannot prove every path/race correct. UI tests use actual WPF controls and
synthetic metadata, with limited themes/sizes; physical touchpads, DPI/monitor
combinations, long sessions, cold-cache disks and cloud providers need separate
validation. The classification corpus does not measure real-world safe-deletion
accuracy. Historical local audits and personal run reports are not included.

## Optional developer tools

PowerShell 7: `Dogrulama/Guncel/Mutasyon/Run.ps1` checks eleven curated semantic
faults in separate source copies, after an unchanged baseline passes. A mapped
expected assertion must reject each fault; a crash, build error or timeout does
not count. [Mutation scope](Mutasyon/README.md). It is not run automatically on
every Normal test and does not establish a general mutation coverage percentage.

`Dogrulama/Olcum-Araci/Run.ps1` measures controlled workloads separately. Build a
developer product first. [Resource measurement method](../Olcum-Araci/README.md).
Do not publish `Kosular`, `Mutasyon-Kosular`, `Olcum-Kosular`, preferences,
references or raw personal run evidence with source or release assets.
