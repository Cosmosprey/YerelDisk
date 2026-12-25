namespace YerelDisk.Presentation;

// One replacement transaction for both full-scope and selected refreshes.
internal sealed partial class WorkspaceViewModel
{
    bool remeasuring;
    public bool IsRemeasuring => remeasuring;
    public bool CanRemeasure => !disposed && !busy && !refreshing && !Inventory.IsBusy && scan is { RootPaths.Count: > 0 };
    public string RemeasureHint => remeasuring
        ? L.T("Yeni ölçüm hazırlanıyor; listede ve kartlarda eski sonuç gösteriliyor. İptalde eski sonuç korunur.")
        : scan == null ? L.T("Önce bir tarama yapın.")
        : Inventory.IsBusy ? L.T("Uygulama kayıtlarının incelemesi bitince yeniden ölçebilirsiniz.")
        : L.T("Sonucun kendi köklerini ve hariç yollarını yeniden ölçer; sonraki tarama için seçtiğiniz yollar değişmez. Yeni sonuç hazır olana kadar eski ölçüm korunur.\n")
            + L.F("Ölçülecek: {0} kök · {1} hariç yol\n", scan.RootPaths.Count, scan.ExcludedPaths.Count) + string.Join("\n", scan.RootPaths.Take(3))
            + (scan.RootPaths.Count > 3 ? L.T("\nDiğer kökler de bu sonucun kapsamındadır.") : "")
            + (singlePass ? L.T("\nTek geçiş açık: yeni ölçüm doğrulanmaz ve referans karşılaştırmasında kullanılamaz.") : "");

    public Task RemeasureAsync()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (busy) return CurrentScan;
        if (!CanRemeasure) return Task.CompletedTask;
        CurrentScan = RunRemeasureAsync();
        return CurrentScan;
    }

    async Task RunRemeasureAsync(FolderEntry? refreshTarget = null)
    {
        var previous = scan!;
        // Capture scope from the RESULT, never the editable next-scan lists.
        var request = new ScanRequest(previous.RootPaths, workers, fileLimit, previous.ExcludedPaths, RefreshIndexBudget, verifyDirectories: !singlePass);
        var previousMeasuredAt = MeasurementCompletedAt;
        var previousIndexState = previous.RefreshIndex?.State;
        // "No index" and "not enough verified information" do not say what was wrong with the old result; its first obstacle does.
        string? obstacle = RefreshOutlook.Obstacles(previous, refreshCacheMiB, fileLimit).FirstOrDefault();
        string Explain(RefreshReason reason) => reason is RefreshReason.MissingIndex or RefreshReason.UnsafeEvidence && obstacle != null
            ? obstacle : FullRefreshExplanation(reason, previousIndexState, previous.VerificationSkipped);
        string fullRefreshExplanation = "";
        IPreparedRefresh? refreshLease = null;
        var previousView = view;
        var targetView = view == WorkspaceView.Settings ? WorkspaceView.Folders : view;
        string? selectedPath = SelectedPath;
        Type? selectedType = selection?.GetType();
        var query = new ViewQuery(targetView, folder, search.Trim(), fullPath, reviewMinimum, reviewKind, sortKey, descending, targetView == WorkspaceView.Review && reviewCollection == 1);
        bool chart = targetView == WorkspaceView.Folders && presentation == FolderPresentation.Distribution;
        bool map = targetView == WorkspaceView.Folders && presentation == FolderPresentation.Treemap;
        CancelRefresh();
        var source = new CancellationTokenSource();
        scanCancellation = source;
        int version = ++scanVersion;
        busy = remeasuring = true; error = ""; savedReport = null;
        status = refreshTarget == null ? L.T("Tüm mevcut kapsam yeniden ölçülüyor · Eski sonuç gösteriliyor.")
            : L.T("Klasör yenileniyor · Hedef: ") + refreshTarget.Path + L.T(" · Eski sonuç gösteriliyor.");
        NotifyAll();
        var progress = new Progress<ScanProgress>(p =>
        {
            if (disposed || !remeasuring || source.IsCancellationRequested || version != scanVersion) return;
            if (p.FullRefreshReason is { } reason) fullRefreshExplanation = Explain(reason);
            string operation = fullRefreshExplanation.Length == 0 ? L.T("Yeniden ölçülüyor") : L.T("Tüm mevcut kapsam ölçülüyor · Neden: ") + fullRefreshExplanation;
            status = L.F("{0} · {1} · {2} · {3:N0} dosya · Eski sonuç gösteriliyor · {4}", operation, ScanSummary.PhaseName(p.Phase), ScanSummary.Duration(p.Elapsed), p.Files, p.Current);
            Notify(nameof(Status));
        });
        try
        {
            var completed = refreshTarget == null ? await scanService.ScanAsync(request, progress, source.Token)
                : (refreshLease = await refreshService.PrepareAsync(previous, refreshTarget, request, progress, source.Token)).Outcome;
            source.Token.ThrowIfCancellationRequested();
            if (disposed || version != scanVersion || !ReferenceEquals(scan, previous)) return;

            ValidateReplacement(previous, request, completed.Scan);
            var measuredAt = DateTimeOffset.UtcNow;
            var prepared = await Task.Run(() =>
            {
                var currentFolder = FindReplacementFolder(completed.Scan, query.Folder, source.Token);
                var currentQuery = query with { Folder = currentFolder };
                var filtered = ResultQuery.Execute(completed.Scan, completed.Candidates, currentQuery, source.Token);
                var distribution = chart ? SpaceDistribution.Create(completed.Scan, currentFolder, filtered.Rows, currentQuery.Search.Length > 0, source.Token) : SpaceDistribution.Empty;
                var treemap = map ? TreemapModel.Create(completed.Scan, currentFolder, filtered.Rows, currentQuery.Search.Length > 0, source.Token) : TreemapModel.Empty;
                var summary = ScanSummary.Create(completed.Scan);
                object? selected = filtered.Rows.FirstOrDefault(row => row.GetType() == selectedType && string.Equals(RowValues.PathOf(row), selectedPath, StringComparison.Ordinal));
                return (Folder: currentFolder, Filtered: filtered, Distribution: distribution, Treemap: treemap, Summary: summary, Selection: selected);
            }, source.Token);
            source.Token.ThrowIfCancellationRequested();
            if (disposed || version != scanVersion || !ReferenceEquals(scan, previous)) return;

            // The native lease remains open through query/summary preparation.
            refreshLease?.ValidateForCommit(source.Token);
            source.Token.ThrowIfCancellationRequested();
            if (disposed || version != scanVersion || !ReferenceEquals(scan, previous)) return;

            // Everything is ready before publishing any of the new generation.
            scan = completed.Scan; folder = prepared.Folder; candidates = completed.Candidates;
            rows = prepared.Filtered.Rows; MaximumVisibleSize = prepared.Filtered.Maximum;
            selection = prepared.Selection; preferredSelection = null; details = null;
            view = targetView; search = prepared.Filtered.Query.Search;
            AppliedQuery = prepared.Filtered.Query; AppliedSearch = prepared.Filtered.Query.Search; AppliedCounts = prepared.Filtered.Counts;
            unrecognizedAreas = prepared.Filtered.Areas; Distribution = prepared.Distribution; Treemap = prepared.Treemap; Summary = prepared.Summary;
            KeepNotes(); viewStates.Clear(); reviewStates.Clear();
            MeasurementCompletedAt = scan.HasMixedMeasurementTimes ? previousMeasuredAt : measuredAt;
            LogicalSize = scan.Root.Measurement == MeasurementState.Unknown ? L.T("Bilinmiyor") : PresentationText.Size(scan.Root.LogicalBytes);
            AllocatedSize = scan.Root.Measurement == MeasurementState.Unknown ? L.T("Bilinmiyor") : PresentationText.Size(scan.Root.AllocatedBytes);
            FileCount = scan.Root.Measurement == MeasurementState.Unknown ? L.T("Bilinmiyor") : scan.Root.FileCount.ToString("N0");
            RefreshDecisionNotice = refreshTarget == null ? "" : scan.HasMixedMeasurementTimes
                ? L.T("Yalnız hedef klasör ölçüldü: ") + refreshTarget.Path
                : L.T("Tüm mevcut kapsam ölçüldü · Neden: ") + Explain(refreshLease!.Reason);
            status = scan.HasMixedMeasurementTimes ? L.T("Klasör yenilendi · Karma ölçüm; dış alanlar önceki ölçümünü korur · ") + refreshTarget!.Path
                : L.F("Yeniden ölçüldü · {0}{1} · {2:N2} sn · {3:N0} klasör · {4:N0} uyarı", (refreshTarget == null ? "" : RefreshDecisionNotice + " · "), ResultStatus(scan), scan.Elapsed.TotalSeconds, scan.Folders, scan.IssueCount);
            Inventory.Bind(scan); // Drops old hints only after the replacement succeeded.
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        { if (!disposed) status = L.T("Yeniden ölçüm durduruldu · Eski sonuç ve ölçüm zamanı korundu; güncel ölçüm değildir."); }
        catch (Exception ex)
        {
            if (!disposed)
            {
                ShowError(L.T("Yeniden ölçüm uygulanmadı. ") + ex.Message);
                status = L.T("Yeniden ölçüm tamamlanamadı · Eski sonuç ve ölçüm zamanı korundu; güncel ölçüm değildir.");
            }
        }
        finally
        {
            refreshLease?.Dispose();
            // No query rebuild on rollback: keep the exact old rows, selection,
            // reports and inventory state instead of mixing generations.
            if (ReferenceEquals(scan, previous)) view = previousView;
            busy = remeasuring = false;
            if (ReferenceEquals(scanCancellation, source)) scanCancellation = null;
            source.Dispose();
            if (!disposed) NotifyAll();
        }
    }

    // A personal note belongs to a path and lives as long as that path is a candidate. The rest of the candidates is not measured
    // again when a single folder is refreshed, but it is part of the new result, so its notes stay as well.
    void KeepNotes()
    {
        if (feedback.Count == 0) return;
        var present = candidates.Select(candidate => candidate.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string path in feedback.Keys.Where(path => !present.Contains(path)).ToArray()) feedback.Remove(path);
    }

    static void ValidateReplacement(ScanResult previous, ScanRequest request, ScanResult next)
    {
        if (ReferenceEquals(previous, next)) throw new InvalidDataException(L.T("Tarama hizmeti ayrı bir sonuç üretmedi."));
        if (next.Cancelled) throw new IOException(L.T("Yeni ölçüm durdurulmuş veya tamamlanmamış."));
        if (next.RefreshIndex?.State == RefreshIndexState.AllocationFailed)
            throw new OutOfMemoryException(L.T("İndeks için bellek ayrılamadı. Önceki sonuç korundu."));
        if (!ReplacementRules.Allows(previous, next)) throw new IOException(L.T("Kök veya kararlı ölçüm doğrulanamadı. Önceki sonuç değiştirilmedi."));
        if (!request.Roots.ToHashSet(StringComparer.Ordinal).SetEquals(next.RootPaths)
            || !request.Exclusions.ToHashSet(StringComparer.Ordinal).SetEquals(next.ExcludedPaths))
            throw new InvalidDataException(L.T("Yeni ölçümün kapsamı önceki kapsamla eşleşmiyor."));
        foreach (var root in request.Roots)
        {
            if (previous.RootVolumeIds?.TryGetValue(root, out var volume) == true
                && (next.RootVolumeIds?.TryGetValue(root, out var current) != true || current != volume))
                throw new IOException(L.T("Bir kökün disk kimliği değişti veya doğrulanamadı."));
            var before = ReplacementRules.RootFolder(previous, root); var after = ReplacementRules.RootFolder(next, root);
            if (before != null && FileIdentity.IsKnown(before.ObservedId) && before.ObservedId != after?.ObservedId)
                throw new IOException(L.T("Bir kök klasörün kimliği değişti veya doğrulanamadı."));
        }
        // Ordinary inaccessible descendants remain explicitly partial, just as
        // on a normal C: scan; they are not a fatal root/transaction failure.
    }
    static FolderEntry FindReplacementFolder(ScanResult result, FolderEntry? previous, CancellationToken token)
    {
        var wanted = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var p = previous; p != null; p = p.Parent) wanted.TryAdd(p.Path, wanted.Count);
        FolderEntry best = result.Root; int bestRank = int.MaxValue;
        var todo = new Stack<FolderEntry>(); todo.Push(result.Root);
        while (todo.TryPop(out var next))
        {
            token.ThrowIfCancellationRequested();
            if (wanted.TryGetValue(next.Path, out int rank) && rank < bestRank)
            {
                if (rank == 0) return next;
                best = next; bestRank = rank;
            }
            foreach (var child in next.Children) todo.Push(child);
        }
        return best;
    }
}
