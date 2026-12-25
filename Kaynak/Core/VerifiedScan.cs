using System.Diagnostics;

namespace YerelDisk;

// Pin selected roots, then merge completed session snapshots. ScanRun performs
// bounded directory repairs before rebuilding totals/top-K from all observations.
internal static class VerifiedScan
{
    internal const int MaxAttempts = 3;

    internal static ScanResult Scan(IEnumerable<string> paths, IProgress<ScanProgress>? progress,
        CancellationToken token, int fileLimit, int workers, IEnumerable<string>? excludedPaths = null, long refreshIndexBudgetBytes = 0,
        IReadOnlyList<RefreshRoot>? expectedRoots = null, bool verifyDirectories = true)
    {
        RefreshIndex.ValidateBudget(refreshIndexBudgetBytes);
        if (fileLimit < 1 || workers is < 0 or > 16) throw new ArgumentOutOfRangeException(nameof(fileLimit));
        string[] roots = MultiScan.NormalizeRootPaths(paths);
        if (expectedRoots != null && !roots.SequenceEqual(expectedRoots.Select(root => root.Path), StringComparer.Ordinal))
            throw new ArgumentException(L.T("Beklenen kök kimliklerinin kapsamı eşleşmiyor."), nameof(expectedRoots));
        var exclusions = ScanExclusions.Create(roots, excludedPaths);
        var states = roots.Select(path => new RootState(path)).ToArray();
        var watch = Stopwatch.StartNew();
        try
        {
            foreach (var state in states)
            {
                if (token.IsCancellationRequested) break;
                Measure(state);
            }
            foreach (var state in states)
            {
                state.Result ??= Missing(state.Path, L.T("Taranmadı: tarama durduruldu."), cancelled: true);
                if (state.Pin != null && !state.Blocked)
                {
                    try { CheckLocalDrive(state.Path); state.Pin.VerifyBinding(state.Path); state.Pin.EnsureRootLocation(); }
                    catch (Exception ex) when (ex is ScopeChangedException || DiskScanner.IsFileError(ex)) { Block(state, ex.Message); }
                }
                var result = state.Result;
                result.RetainedFileLimit = fileLimit;
                result.ExcludedPaths = exclusions.Paths;

                if (result.NeedsRetry)
                {
                    if (result.UnverifiedPaths.Count == 0 && result.ChangedFolders.Count == 0) MarkPrevious(result);
                    else if (result.Root.Measurement == MeasurementState.Measured) result.Root.Measurement = MeasurementState.Partial;
                    AddIssue(result, state.Path, token.IsCancellationRequested
                        ? L.T("Yeniden doğrulama kullanıcı tarafından durduruldu; son ölçümün güncelliği doğrulanamadı.")
                        : result.ChangesLocated && result.CanUsePath(state.Path) ? L.F("{0:N0} klasör {1} kontrol turunun sonuncusunda da değişiyordu. Bu klasörlerin ölçümü kısmidir; yolları CSV raporunda yazar.", result.ChangingFolders.Count, result.VerificationRounds)
                        : L.F("{0} kontrol turundan sonra kararlı ölçüm alınamadı. Son ölçüm gösteriliyor; yeniden doğrulayın.", result.RetryCount + 1));
                }
                result.Cancelled |= token.IsCancellationRequested;
                MarkUnsafeRecords(result);
            }
            var combined = Merge(states, fileLimit, watch.Elapsed, exclusions, verifyDirectories ? refreshIndexBudgetBytes : 0, token);
            if (combined.RefreshIndex?.State == RefreshIndexState.Cancelled) combined.Cancelled = true;
            combined.RootVolumeIds = states.Where(state => !state.Blocked && state.VolumeId.HasValue)
                .ToDictionary(state => state.Path, state => state.VolumeId!.Value, StringComparer.Ordinal);
            exclusions.ApplyTo(combined);
            FileHints.Apply(combined);
            combined.Elapsed = watch.Elapsed;
            progress?.Report(new(combined.Root.FileCount, combined.Folders, combined.Root.LogicalBytes,
                combined.IssueCount, L.T("Sonuç hazırlanıyor"), watch.Elapsed, ScanPhase.Finalizing));
            return combined;
        }
        finally { foreach (var state in states) state.Pin?.Dispose(); }

        void Measure(RootState state)
        {
            try
            {
                CheckLocalDrive(state.Path);
                if (state.Pin == null)
                {
                    state.Pin = NativeDirectory.OpenRoot(state.Path, false);
                    state.Identity = NativeMetadata.Identity(state.Pin.Handle);
                    state.VolumeId = state.Pin.TryGetVolumeId();
                }
                if (expectedRoots != null)
                {
                    var expected = expectedRoots.Single(root => root.Path == state.Path);
                    if (!FileIdentity.IsKnown(expected.Id) || expected.VolumeId is null || expected.VolumeId == Guid.Empty
                        || state.Identity != (expected.Volume, expected.Id) || state.VolumeId != expected.VolumeId)
                        throw new RootScopeChangedException(L.T("Beklenen kök kimliği değişti; yeni hedef taranmadı."));
                }
                state.Pin.VerifyBinding(state.Path); state.Pin.EnsureRootLocation();

                long otherFiles = states.Where(s => !ReferenceEquals(s, state)).Sum(s => s.Result?.Root.FileCount ?? 0);
                long otherBytes = states.Where(s => !ReferenceEquals(s, state)).Sum(s => s.Result?.Root.LogicalBytes ?? 0);
                long otherFolders = states.Where(s => !ReferenceEquals(s, state)).Sum(s => s.Result?.Folders ?? 0);
                long otherIssues = states.Where(s => !ReferenceEquals(s, state)).Sum(s => s.Result?.IssueCount ?? 0);
                var forward = new ForwardProgress(p => progress?.Report(new(otherFiles + p.Files, otherFolders + p.Folders,
                    otherBytes + p.Bytes, otherIssues + p.Issues, p.Current, watch.Elapsed, p.Phase)));
                var next = new ScanRun(state.Path, forward, token, fileLimit, [], new ScanPolicy(state.Identity, verifyDirectories), exclusions, verifyDirectories && refreshIndexBudgetBytes > 0).Execute(workers);
                next.RetainedFileLimit = fileLimit;
                state.Result = next;
                if (next.ScopeChanged || next.Failed) MarkPrevious(next);
                if (next.Failed && !next.ScopeChanged && next.Root.Measurement == MeasurementState.Unknown) next.UnmeasuredRoots.Add(state.Path);
                else next.RootLost = next.Failed || next.ScopeChanged;
                state.Blocked = next.ScopeChanged;
                state.History.Add(verifyDirectories
                    ? L.F("{0} · ilk tarama; {1} hedefli yenileme: ", state.Path, next.RetryCount) +
                        (next.ScopeChanged ? L.T("Kök kimliği doğrulanamadı; yeni hedef izlenmedi.") : next.NeedsRetry ? L.T("Değişiklik algılandı. ") + string.Join(" | ", next.Issues.Take(3).Select(i => i.Path + ": " + i.Reason)) : next.HasUnverified ? L.T("Ölçülemeyen alanlar var.") : L.T("Değişiklik algılanmadı."))
                    : L.F("{0} · tek geçişli tarama: ", state.Path) +
                        (next.ScopeChanged ? L.T("Kök kimliği doğrulanamadı; yeni hedef izlenmedi.") : next.HasUnverified ? L.T("Ölçülemeyen alanlar var; doğrulama adımı atlandı.") : L.T("Doğrulama adımı kullanıcı tercihiyle atlandı.")));
            }
            catch (Exception ex) when (ex is ScopeChangedException || DiskScanner.IsFileError(ex)) { Block(state, ex.Message, unmeasured: ex is not ScopeChangedException); }
        }
    }

    static void CheckLocalDrive(string path)
    {
        if (new DriveInfo(Path.GetPathRoot(path)!).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram))
            throw new IOException(L.T("Yerel sürücü kullanılamıyor veya desteklenmiyor; ağ / yeni hedef izlenmedi."));
    }

    static void Block(RootState state, string reason, bool unmeasured = false)
    {
        state.Blocked = true;
        if (state.Result != null || !unmeasured) (state.Result ??= Missing(state.Path, reason)).RootLost = true;
        else { state.Result = Missing(state.Path, reason); state.Result.UnmeasuredRoots.Add(state.Path); }
        state.Result.ScopeChanged = true; state.Result.NeedsRetry = false;
        MarkPrevious(state.Result);
        AddIssue(state.Result, state.Path, L.T("Kök yeniden doğrulanamadı; yeni hedef taranmadı. ") + reason);
    }
    static ScanResult Missing(string path, string reason, bool cancelled = false)
    {
        var result = new ScanResult(new FolderEntry(path, null) { Measurement = MeasurementState.Unknown }) { Cancelled = cancelled, Failed = !cancelled, Folders = 1 };
        result.UnverifiedPaths.Add(path); AddIssue(result, path, reason); return result;
    }
    static void AddIssue(ScanResult result, string path, string reason)
    {
        result.IssueCount++; result.Root.IssueCount++;
        if (result.Issues.Count < ScanResult.IssueLimit) result.Issues.Add(new(path, reason));
    }
    static void MarkPrevious(ScanResult result)
    {
        result.UnverifiedPaths.Add(result.Root.Path);
        var pending = new Stack<FolderEntry>(); pending.Push(result.Root);
        while (pending.TryPop(out var folder))
        {
            if (folder.Measurement != MeasurementState.Unknown) folder.Measurement = MeasurementState.Previous;
            foreach (var child in folder.Children) pending.Push(child);
        }
        if (result.Root.FileCount == 0 && result.Root.LogicalBytes == 0) result.Root.Measurement = MeasurementState.Unknown;
        for (int i = 0; i < result.Files.Count; i++) result.Files[i] = result.Files[i] with { Unverified = true };
    }

    static void MarkUnsafeRecords(ScanResult result)
    {
        if (!result.HasUnverified) return;
        var safeDirectories = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<FolderEntry>(); pending.Push(result.Root);
        while (pending.TryPop(out var folder))
        {
            // The files directly in a changed folder are not verified, although the folder itself and its confirmed subfolders are usable.
            bool safe = result.CanUsePath(folder.Path); safeDirectories[folder.Path.TrimEnd('\\')] = safe && !result.ChangedFolders.Contains(folder.Path);
            if (!safe && folder.Measurement != MeasurementState.Unknown) folder.Measurement = MeasurementState.Previous;
            foreach (var child in folder.Children) pending.Push(child);
        }
        for (int i = 0; i < result.Files.Count; i++)
        {
            var file = result.Files[i];
            string parent = Path.GetDirectoryName(file.Path)?.TrimEnd('\\') ?? "";
            if (!file.Unverified && (result.UnverifiedPaths.Contains(file.Path)
                || (safeDirectories.TryGetValue(parent, out bool safe) ? !safe : !result.CanUsePath(file.Path))))
                result.Files[i] = file with { Unverified = true };
        }
        if (result.FileCandidates is { } candidates)
            result.FileCandidates = candidates.Select(item => (item.Owner,
                item.File with { Unverified = item.File.Unverified
                    || (safeDirectories.TryGetValue(item.Owner.Path.TrimEnd('\\'), out bool safe) && !safe)
                    || (result.UnverifiedPaths.Count != 0 && result.UnverifiedPaths.Contains(Path.Combine(item.Owner.Path, item.File.Name))) }));
    }

    static ScanResult Merge(RootState[] states, int fileLimit, TimeSpan elapsed, ScanExclusions exclusions, long refreshIndexBudgetBytes, CancellationToken token)
    {
        var scope = states.Select(state => new RefreshRoot(state.Path, state.Identity.Volume, state.Identity.Id, state.VolumeId));
        RefreshIndex? CaptureIndex() => refreshIndexBudgetBytes == 0 ? null
            : RefreshIndex.Capture(states.Select(state => state.Result!), scope, exclusions.Paths, refreshIndexBudgetBytes, token);
        RefreshNeed? CountIndex() => RefreshIndex.Measure(states.Select(state => state.Result!), scope, exclusions.Paths, token);
        if (states.Length == 1)
        {
            var single = states[0].Result!;
            single.RefreshIndex = CaptureIndex();
            single.RefreshNeed = CountIndex();
            single.ObservedEvidence = ObservedFileEvidence.Capture([single], exclusions);
            single.PhysicalLinks.Clear(); single.PhysicalLinks.TrimExcess(); single.FileCandidates = null; single.RefreshDirectoryCandidates = null; single.Elapsed = elapsed;
            single.VerificationHistory.AddRange(states[0].History);
            return single;
        }
        var seenLinks = new Dictionary<FileKey, LinkAllocation>(
            IdentityCapacity.ForRoots(states.Select(state => state.Result!)));
        uint[] copies = FileKey.CopyNumbers(states.Select(state => (state.Identity.Volume, state.VolumeId)).ToArray());
        var sharedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stalePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var refill = new HashSet<ScanResult>();
        foreach (var (state, copy) in states.Zip(copies))
        {
            var part = state.Result!;
            foreach (var link in part.PhysicalLinks)
            {
                var key = link.Key with { Copy = copy };
                if (seenLinks.TryAdd(key, link.Value)) continue;
                var first = seenLinks[key];
                // Claude 1.9.1: roots are measured one after another. A file with one link at both
                // observations was moved after the earlier root finished; that observation is stale.
                // Remove it from the earlier root's totals and list, and mark that folder unverified.
                if (!first.Linked && !link.Value.Linked && first.Name != null)
                {
                    string stale = Path.Combine(first.Owner.Path, first.Name);
                    stalePaths.Add(stale);
                    var earlier = states.Select(s => s.Result!).First(r => Contains(r.Root, first.Owner));
                    refill.Add(earlier);
                    for (FolderEntry? folder = first.Owner; folder != null; folder = folder.Parent)
                    {
                        folder.LogicalBytes -= first.Size; folder.AllocatedBytes -= first.Bytes; folder.FileCount--;
                        if (folder.Measurement == MeasurementState.Measured) folder.Measurement = MeasurementState.Partial;
                    }
                    earlier.UnverifiedPaths.Add(first.Owner.Path);
                    AddIssue(earlier, stale, L.T("Ölçüm doğrulanamadı: bu dosya kökün taranmasından sonra başka bir seçili köke taşınmış görünüyor; bu konum toplamdan çıkarıldı."));
                    seenLinks[key] = link.Value;
                    continue;
                }
                if (first.Name != null) sharedPaths.Add(Path.Combine(first.Owner.Path, first.Name));
                if (link.Value.Name != null) sharedPaths.Add(Path.Combine(link.Value.Owner.Path, link.Value.Name));
                part.HardLinkAliases++;
                for (FolderEntry? folder = link.Value.Owner; folder != null; folder = folder.Parent)
                    folder.AllocatedBytes -= link.Value.Bytes;
            }
            part.PhysicalLinks.Clear(); part.PhysicalLinks.TrimExcess();
            part.VerificationHistory.AddRange(state.History);
        }
        foreach (var part in refill) RefillCandidates(part, stalePaths, fileLimit);
        var observedEvidence = ObservedFileEvidence.Capture(states.Select(state => state.Result!), exclusions);
        var refreshIndex = CaptureIndex();
        var refreshNeed = CountIndex();
        foreach (var state in states) { state.Result!.FileCandidates = null; state.Result.RefreshDirectoryCandidates = null; }
        var combined = new ScanResult(new FolderEntry(L.F("Seçilen klasörler ({0})", states.Length), null)) { RetainedFileLimit = fileLimit, Elapsed = elapsed };
        combined.ObservedEvidence = observedEvidence;
        combined.RefreshIndex = refreshIndex;
        combined.RefreshNeed = refreshNeed;
        if (states.Any(s => s.Result!.Timings != null))
            combined.Timings = new(
                TimeSpan.FromTicks(states.Sum(s => s.Result!.Timings?.InitialScan.Ticks ?? 0)),
                TimeSpan.FromTicks(states.Sum(s => s.Result!.Timings?.Verification.Ticks ?? 0)),
                TimeSpan.FromTicks(states.Sum(s => s.Result!.Timings?.Refresh.Ticks ?? 0)));
        combined.RootPaths.Clear(); combined.RootPaths.AddRange(states.Select(s => s.Path));
        foreach (var state in states)
        {
            var part = state.Result!;
            part.Root.Parent = combined.Root; combined.Root.Children.Add(part.Root);
            combined.Root.LogicalBytes += part.Root.LogicalBytes; combined.Root.AllocatedBytes += part.Root.AllocatedBytes;
            combined.Root.FileCount += part.Root.FileCount; combined.Root.IssueCount += part.Root.IssueCount;
            combined.Folders += part.Folders; combined.IssueCount += part.IssueCount;
            combined.UnknownAllocation += part.UnknownAllocation; combined.HardLinkAliases += part.HardLinkAliases;
            combined.Workers = Math.Max(combined.Workers, part.Workers);
            combined.Failed |= part.Failed; combined.Cancelled |= part.Cancelled; combined.ScopeChanged |= part.ScopeChanged;
            combined.VerificationSkipped |= part.VerificationSkipped;
            combined.NeedsRetry |= part.NeedsRetry; combined.RetryCount += part.RetryCount;
            combined.RefreshedFolders += part.RefreshedFolders; combined.VerifiedFolders += part.VerifiedFolders;
            combined.VerificationRounds += part.VerificationRounds;
            combined.ChangedFolders.UnionWith(part.ChangedFolders); combined.ConfirmedFolders.UnionWith(part.ConfirmedFolders);
            combined.ChangingFolders.UnionWith(part.ChangingFolders); combined.UnmeasuredRoots.UnionWith(part.UnmeasuredRoots); combined.RootLost |= part.RootLost;
            combined.UnverifiedPaths.UnionWith(part.UnverifiedPaths); combined.VerificationHistory.AddRange(part.VerificationHistory);
            combined.Issues.AddRange(part.Issues.Take(ScanResult.IssueLimit - combined.Issues.Count));
            if (part.Root.Measurement != MeasurementState.Measured) combined.Root.Measurement = MeasurementState.Partial;
        }
        combined.Files = states.SelectMany(s => s.Result!.Files).Where(file => !stalePaths.Contains(file.Path))
            .Select(file => sharedPaths.Contains(file.Path) ? file with { HardLinked = true } : file).OrderByDescending(f => f.Size)
            .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).Take(fileLimit).ToList();
        return combined;
    }
    static void RefillCandidates(ScanResult part, HashSet<string> stalePaths, int limit)
    {
        if (part.FileCandidates == null) return;
        var candidates = part.FileCandidates;
        part.FileCandidates = candidates.Where(item => !stalePaths.Contains(Path.Combine(item.Owner.Path, item.File.Name)))
            .Select(item => (item.Owner, item.File with { Unverified = item.File.Unverified || !part.CanUsePath(Path.Combine(item.Owner.Path, item.File.Name)) }));
        var heap = new PriorityQueue<FileEntry, long>();
        foreach (var (owner, file) in part.FileCandidates)
        {
            if (heap.Count == limit && heap.TryPeek(out _, out long floor) && file.Size <= floor) continue;
            string path = Path.Combine(owner.Path, file.Name);
            if (stalePaths.Contains(path)) continue;
            var entry = new FileEntry(path, file.Size, file.Allocated, file.Modified, file.HardLinked, file.Note,
                file.ExtraStreams, file.ExtraStreamBytes, file.Unverified || !part.CanUsePath(path));
            if (heap.Count == limit) heap.Dequeue();
            heap.Enqueue(entry, entry.Size);
        }
        part.Files = heap.UnorderedItems.Select(item => item.Element).OrderByDescending(file => file.Size)
            .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }
    static bool Contains(FolderEntry root, FolderEntry folder)
    {
        for (FolderEntry? current = folder; current != null; current = current.Parent) if (ReferenceEquals(current, root)) return true;
        return false;
    }
    sealed class RootState(string path)
    {
        internal string Path { get; } = path;
        internal NativeDirectory? Pin;
        internal (uint Volume, ulong Id) Identity;
        internal Guid? VolumeId;
        internal ScanResult? Result;

        internal bool Blocked;
        internal List<string> History { get; } = [];
    }
    sealed class ForwardProgress(Action<ScanProgress> report) : IProgress<ScanProgress>
    { public void Report(ScanProgress value) => report(value); }
}
