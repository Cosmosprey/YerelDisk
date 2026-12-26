# Refreshing a folder safely

Three actions have different scopes:

| Action | Scope | Existing result |
|---|---|---|
| New full scan | Editable next-scan roots/exclusions | Cleared at start |
| Remeasure all | Original roots/exclusions of the current result | Preserved until validated replacement |
| Refresh folder | Selected folder, or open folder without a selection | Preserved until validated replacement |

At the result root, the folder action is labeled **Refresh whole scope** and
measures the complete original scope. Selecting 128 MiB does not make a root
refresh incremental. The target path is visible above the list.

Enable the session-only 64/128 MiB index before scanning to retain advisory
metadata. An absent or oversized index requires a full-scope measurement. After a
scan, Settings shows how large the index of that result is, also while the index is
off, and lists everything that rules out a fast refresh for it: an index larger than
the budget, too little working memory (256 MiB), folders that kept changing, and
files or folders without a complete, verified measurement. One such file anywhere in
the scope is enough. The size is counted, not estimated, and nothing is kept for it.

As a rough guide, 128 MiB is enough for about 320,000 files in 105,000 folders, if a
path has 112 characters on average (calculated from a generated tree). A system drive
is usually much larger; there every folder refresh measures the whole scope, whatever
the setting.

A selected refresh checks original roots, folder/disk identities, link relations,
old/fresh metadata, memory accounting and final publication conditions. An
unusable fast path can fall back to the original scope, with the actual reason
shown during progress and after completion. Identity uncertainty can instead
stop replacement and preserve the old result. Links/placeholders are not followed.

A drive in use rarely stands still, so *Remeasure all* and the full-scope fallback
accept a partial result when it names the folders that kept changing. The old
result stays when the place of a change is unknown, when a root is worse off than
before (nothing in it could be verified, or it is missing now), and always when a
root or disk identity changed. A root that was missing in both measurements does
not hold back the others. No refresh index is kept while a folder is changing.

A successful incremental refresh remeasures its target and rebuilds global totals,
risk evidence and top-K metadata in memory. Outside areas keep their older
observations. Changes outside the target need not appear until full remeasurement.
The banner, measurement cells, tooltips, F6 and CSV identify refreshed/older/mixed
times. One fresh-reference comparison is disabled until the complete scope is
remeasured. At most 64 refreshed-area time records are retained.

The native lease remains alive through analysis/query preparation and final
validation. Cancellation, stale tasks and failed validation must not publish a
partially prepared replacement. A current allocation failure does not authorize
a larger automatic scan. Memory accounting and scratch estimates are admission
policies, not exact process-memory caps. Opening, index retention and refresh
add no content reads or background filesystem watcher.
