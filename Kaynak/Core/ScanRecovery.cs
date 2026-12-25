namespace YerelDisk;

internal sealed partial class ScanRun
{
    void RequestRetry(FolderEntry folder, bool onlyClosed = false)
    {
        lock (issueLock)
        {
            if (nodeMap.TryGetValue(folder, out var node) && node.Invalid && node.Parent != null) folder = node.Parent.Folder;
            (onlyClosed ? foldersWithClosedChildren : retryFolders).Add(folder.Path); result.NeedsRetry = true;
        }
    }
    List<ScanNode> ActiveNodes()
    {
        var active = new List<ScanNode>(); var pending = new Stack<ScanNode>(); pending.Push(nodes[0]);
        while (pending.TryPop(out var node)) { active.Add(node); foreach (var child in node.Children) pending.Push(child); }
        return active;
    }
    void PruneNodes()
    {
        if (nodes.Count == 0) return;
        var active = ActiveNodes(); nodes.Clear(); nodes.AddRange(active); nodeMap.Clear();
        foreach (var node in active) nodeMap[node.Folder] = node;
    }
    void VerifyDirectories()
    {
        HashSet<string>? recheckPaths = null;
        for (validationPass = 1; validationPass <= VerifiedScan.MaxAttempts; validationPass++)
        {
            if (stop.IsCancellationRequested) break;
            BeginPhase(ScanPhase.Verification);
            result.VerificationRounds = validationPass;
            var active = ActiveNodes();
            validationSelection = recheckPaths == null ? null : active.Where(node => !node.ValidationVisited || recheckPaths.Contains(node.Folder.Path)).ToHashSet();
            validationTotal = validationSelection?.Count ?? active.Count; validationDone = 0;
            foreach (var node in validationSelection ?? active.AsEnumerable()) ForgetValidation(node);
            storedIssues = active.Sum(node => node.ScanIssues.Count + node.ValidationIssues.Count);
            validating = true;
            VerifyAnchor(); Report(L.T("Doğrulama: ") + result.Root.Path, force: true);
            RunDirectoryPass(ValidateDirectory);
            validating = false;
            if (stop.IsCancellationRequested) break;
            VerifyAnchor();
            bool last = validationPass == VerifiedScan.MaxAttempts;
            string[] changed; lock (issueLock) changed = (last ? retryFolders : retryFolders.Union(foldersWithClosedChildren, StringComparer.OrdinalIgnoreCase)).ToArray();
            result.NeedsRetry = changed.Length != 0;
            result.VerificationHistory.Add(L.F("Doğrulama {0}: {1:N0}/{2:N0} klasör; {3:N0} değişen alan.", validationPass, validationDone, validationTotal, changed.Length));
            if (last) result.ChangingFolders.UnionWith(changed);
            if (changed.Length == 0 || last) break;
            BeginPhase(ScanPhase.Refresh);
            result.VerificationHistory.Add(L.F("Hedefli yenileme {0}: ", validationPass) + string.Join(" | ", changed.Take(12)));
            Report(L.F("Değişen alanlar yeniden ölçülecek · {0:N0} klasör · {1}/{2}", changed.Length, validationPass + 1, VerifiedScan.MaxAttempts), force: true);
            if (stop.Token.WaitHandle.WaitOne(validationPass * 250)) break;
            // Gemini 1.30.3: avoid O(|active| * |changed|) linear scan on array during refresh targeting.
            var changedSet = new HashSet<string>(changed, StringComparer.OrdinalIgnoreCase);
            var dirty = active.Where(n => changedSet.Contains(n.Folder.Path)).ToHashSet();
            var navigation = new HashSet<ScanNode>();
            foreach (var node in dirty) for (ScanNode? current = node; current != null; current = current.Parent) navigation.Add(current);
            lock (issueLock) { retryFolders.Clear(); foldersWithClosedChildren.Clear(); result.NeedsRetry = false; }
            result.RetryCount++;
            refreshedPaths.Clear();
            VerifyAnchor();
            RunDirectoryPass((node, directory) =>
            {
                if (dirty.Contains(node) || !node.Enumerated)
                {
                    var fresh = RefreshDirectory(node, directory);
                    return node.Children.Where(child => fresh.Contains(child) || navigation.Contains(child));
                }
                return node.Children.Where(navigation.Contains);
            });
            PruneNodes();
            recheckPaths = navigation.Select(node => node.Folder.Path).Concat(refreshedPaths.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // Claude 1.9.1: an item moved out of an already checked folder is seen only at its
            // destination. Re-check the source too, so it is refreshed instead of counted twice.
            foreach (var source in MovedAwaySources())
                for (ScanNode? current = source; current != null; current = current.Parent) recheckPaths.Add(current.Folder.Path);
        }
        validating = false;
        if (token.IsCancellationRequested) result.Cancelled = true;
    }
    // Claude 1.9.1: folders that still hold a directory or a single-link file now observed in a
    // freshly refreshed folder. Hard links (Links > 1 when observed) are legitimate and skipped.
    List<ScanNode> MovedAwaySources()
    {
        var refreshed = nodes.Where(node => refreshedPaths.ContainsKey(node.Folder.Path)).ToHashSet();
        var directories = new HashSet<ulong>(); var files = new HashSet<(uint Volume, ulong Id)>();
        foreach (var node in refreshed)
        {
            if (FileIdentity.IsKnown(node.Folder.ObservedId)) directories.Add(node.Folder.ObservedId);
            foreach (var file in node.Files) if (FileIdentity.IsKnown(file.Id) && !file.HardLinked) files.Add((file.Volume, file.Id));
        }
        var sources = new List<ScanNode>();
        if (refreshed.Count == 0) return sources;
        foreach (var node in nodes)
        {
            if (refreshed.Contains(node)) continue;
            if (directories.Contains(node.Folder.ObservedId)) sources.Add(node.Parent ?? node);
            else if (files.Count > 0 && node.Files.Any(file => FileIdentity.IsKnown(file.Id) && !file.HardLinked && files.Contains((file.Volume, file.Id)))) sources.Add(node);
        }
        return sources;
    }
    void RunDirectoryPass(Func<ScanNode, NativeDirectory, IEnumerable<ScanNode>> visit)
    {
        // Re-open enumeration rights for every pass. Reusing the original open
        // handle would keep its old ACL grant after the user revoked listing.
        using var directory = NativeDirectory.OpenRoot(result.Root.Path);
        if (NativeMetadata.Identity(directory.Handle) != NativeMetadata.Identity(anchor.Handle))
            throw new RootScopeChangedException(L.T("Seçilen kökün kimliği değişti; yeni hedef izlenmedi."));
        new DirectoryPass(directory, nodes[0], workerCount, stop.Token, (node, opened) => { node.WasOpen = true; return visit(node, opened); }, UnavailableDirectory, Fail).Execute();
    }
    IEnumerable<ScanNode> ValidateDirectory(ScanNode node, NativeDirectory directory)
    {
        Interlocked.Increment(ref validationDone); Interlocked.Increment(ref result.VerifiedFolders);
        node.ValidationVisited = true;
        if (!node.Enumerated || InvalidAncestor(node)) return [];
        try
        {
            ValidationTick(node, directory);
            var own = NativeMetadata.Read(directory.Handle, namedStreams);
            if (own.Size != node.OwnStreams.Size || own.Allocated != node.OwnStreams.Allocated
                || own.ExtraStreams != node.OwnStreams.ExtraStreams || own.StreamsKnown != node.OwnStreams.StreamsKnown)
                return ListChanged(node, L.T("Klasörün kendi veri akışları değişti."));
            DirectoryFingerprint observed = default; int count = 0;
            foreach (var entry in directory.Entries())
            {
                if ((++count & 255) == 0) { stop.Token.ThrowIfCancellationRequested(); ValidationTick(node, directory); }
                if (!excluded.SkipsEntry(node.Folder.Path, entry.Name)) observed.Add(entry);
            }
            // Constructor + worker ticks check location; the lease verifies the
            // parent-relative binding after the whole subtree, before closing.
            if (!node.SameList(observed)) return ListChanged(node, L.T("Klasörün dosya listesi / üstverisi ilk ölçümden sonra değişti."));
            node.Confirmed = true;
            return validationSelection == null ? node.Children : node.Children.Where(validationSelection.Contains);
        }
        catch (RootScopeChangedException) { throw; }
        catch (ScopeChangedException) when (node.Parent == null) { throw; }
        catch (Exception ex) when (ex is ScopeChangedException || DiskScanner.IsFileError(ex))
        { UnavailableDirectory(node, ex); return []; }
    }
    // A folder whose own list changed still leads to its subfolders in the same round. Each of them is opened relative to its parent
    // and must have the identity from the first pass, so a removed or replaced subfolder is reported instead of followed. Waiting
    // for the next round left whole quiet branches unchecked for that long and gave them more time to change.
    // All direct subfolders are opened, also those checked in an earlier round: the change may be that one of them is gone.
    IEnumerable<ScanNode> ListChanged(ScanNode node, string reason)
    {
        node.ListChanged = node.Confirmed = true;
        RequestRetry(node.Folder); node.Folder.Measurement = MeasurementState.Partial;
        Issue(node.Folder, node.Folder.Path, L.T("Ölçüm doğrulanamadı: ") + reason);
        if (validationSelection == null) return node.Children;
        foreach (var child in node.Children.Where(child => !validationSelection.Contains(child)))
        {
            lock (issueLock) { storedIssues -= child.ValidationIssues.Count; ForgetValidation(child); }
            Interlocked.Increment(ref validationTotal);
        }
        return node.Children;
    }
    static void ForgetValidation(ScanNode node)
    {
        node.ValidationIssues.Clear(); node.ValidationIssueCount = 0; node.ValidationUnsafe.Clear();
        node.ListChanged = node.Confirmed = false; node.Folder.Measurement = node.ScanMeasurement;
    }
    void ValidationTick(ScanNode node, NativeDirectory directory)
    {
        if (watch.ElapsedMilliseconds - Interlocked.Read(ref lastReport) < 200) return;
        if (Report(L.F("Doğrulama {0}/{1} · {2:N0}/{3:N0} klasör · {4}", validationPass, VerifiedScan.MaxAttempts, Interlocked.Read(ref validationDone), validationTotal, node.Folder.Path)))
        {
            VerifyAnchor();
            if (node.Parent == null) directory.EnsureRootLocation(); else directory.EnsureLocation();
        }
    }
    void UnavailableDirectory(ScanNode node, Exception error)
    {
        node.ValidationVisited = true; node.Confirmed = false;
        bool retry = error is ScopeChangedException || ShouldRetry(error);
        if (node.Parent == null && !retry) result.Failed = true;
        // Binding loss requires re-reading its parent's name/identity list. Access
        // denial remains a visible previous observation without a pointless retry.
        if (retry)
        {
            node.Invalid = true;
            RequestRetry(node.Parent?.Folder ?? node.Folder, node.Parent != null && ClosedInEveryAttempt(node.Parent, node.Name, node.Folder.ObservedId, error, node.WasOpen));
        }
        Uncertain(node.Folder, node.Folder.Path, error.Message, false);
        if (node.Files.Count == 0 && node.Children.Count == 0 && node.OwnStreams.Size == 0)
            node.Folder.Measurement = MeasurementState.Unknown;
        if (!validating) node.ScanMeasurement = node.Folder.Measurement;
    }
    HashSet<ScanNode> RefreshDirectory(ScanNode node, NativeDirectory directory)
    {
        var temporaryFolder = new FolderEntry(node.Folder.Path, node.Folder.Parent) { ObservedId = node.Folder.ObservedId };
        var temporary = new ScanNode(temporaryFolder, node.Parent, directory, node.Name) { IsRefresh = true };
        nodeMap[temporaryFolder] = temporary;
        var previous = node.Children.ToDictionary(child => child.Name, StringComparer.Ordinal);
        var fresh = new HashSet<ScanNode>();
        try
        {
            VerifyAnchor();
            temporary.OwnStreams = NativeMetadata.Read(directory.Handle, namedStreams);
            temporaryFolder.OwnStreams = temporary.OwnStreams.ExtraStreams;
            temporaryFolder.OwnStreamBytes = temporary.OwnStreams.ExtraStreamBytes;
            temporaryFolder.LogicalBytes = temporary.OwnStreams.Size;
            temporaryFolder.AllocatedBytes = temporary.OwnStreams.Allocated;
            if (!temporary.OwnStreams.StreamsKnown)
            { temporaryFolder.Measurement = MeasurementState.Partial; Issue(temporaryFolder, temporaryFolder.Path, L.T("Klasörün kendi veri akışları ölçülemedi: ") + temporary.OwnStreams.StreamError); }
            var frame = new Frame(temporary) { PreviousOpenErrors = node.OpenErrors }; long localTick = -1000;
            try
            {
                foreach (var entry in directory.Entries())
                {
                    stop.Token.ThrowIfCancellationRequested();
                    if (excluded.SkipsEntry(node.Folder.Path, entry.Name)) continue;
                    if (Tick(ref localTick))
                    {
                        if (Report(L.F("Değişen klasör yeniden ölçülüyor · {0}", temporaryFolder.Path))) VerifyAnchor();
                    }
                    if ((entry.Attributes & FileAttributes.Directory) == 0) { Entry(null!, frame, entry, ref localTick); frame.Record(entry); continue; }
                    frame.Record(entry);
                    string path = Path.Combine(node.Folder.Path, entry.Name);
                    if ((entry.Attributes & (FileAttributes.ReparsePoint | CloudFlags)) != 0)
                    {
                        // Gemini 1.30.3: assign LastObservedBytes to the returned skipped child instead of Children[^1].
                        var skipped = UnknownChild(temporaryFolder, path); Issue(temporaryFolder, path, L.T("Klasör bağlantısı / bulut yer tutucusu; izlenmedi."));
                        if (previous.TryGetValue(entry.Name, out var old)) skipped.LastObservedBytes = ObservedSize(old.Folder);
                        continue;
                    }
                    if (previous.TryGetValue(entry.Name, out var child) && !child.Invalid && child.Folder.ObservedId == entry.Id)
                    { temporary.Children.Add(child); temporaryFolder.Children.Add(child.Folder); }
                    else
                    {
                        var folder = new FolderEntry(path, node.Folder) { ObservedId = entry.Id, Measurement = MeasurementState.Unknown };
                        child = new(folder, node, null, entry.Name) { ScanMeasurement = MeasurementState.Unknown };
                        temporary.Children.Add(child); temporaryFolder.Children.Add(folder); fresh.Add(child);
                        nodeMap[folder] = child;
                    }
                }
            }
            finally { frame.Entries.Dispose(); }
            if (node.Parent == null) directory.EnsureRootLocation(); else directory.EnsureLocation();
            Interlocked.Add(ref files, temporary.Files.Count - node.Files.Count);
            Interlocked.Add(ref bytes, temporaryFolder.LogicalBytes - node.Folder.LogicalBytes);
            node.OpenErrors = temporary.OpenErrors;
            node.Files = temporary.Files; node.Children = temporary.Children; node.OwnStreams = temporary.OwnStreams;
            frame.StoreFingerprint(node); node.Enumerated = true; node.Invalid = false;
            node.ScanIssues = temporary.ScanIssues; node.ScanUnsafe = temporary.ScanUnsafe;
            node.ScanIssueCount = temporary.ScanIssueCount;
            node.ScanMeasurement = temporaryFolder.Measurement; node.Folder.Measurement = temporaryFolder.Measurement;
            node.Folder.LogicalBytes = temporaryFolder.LogicalBytes; node.Folder.AllocatedBytes = temporaryFolder.AllocatedBytes;
            node.Folder.FileCount = temporaryFolder.FileCount; node.Folder.OwnStreams = temporaryFolder.OwnStreams;
            node.Folder.OwnStreamBytes = temporaryFolder.OwnStreamBytes;
            node.Folder.Children.Clear(); node.Folder.Children.AddRange(temporaryFolder.Children);
            foreach (var child in node.Folder.Children) child.Parent = node.Folder;
            node.ValidationVisited = false; refreshedPaths[node.Folder.Path] = 0;
            Interlocked.Increment(ref result.RefreshedFolders);
            return fresh;
        }
        catch (RootScopeChangedException) { throw; }
        catch (ScopeChangedException) when (node.Parent == null) { throw; }
        catch (Exception ex) when (ex is ScopeChangedException || DiskScanner.IsFileError(ex))
        { UnavailableDirectory(node, ex); return []; }
        finally { nodeMap.TryRemove(temporaryFolder, out _); }
    }
    static long? ObservedSize(FolderEntry folder)
    {
        if (folder.Measurement == MeasurementState.Unknown) return folder.LastObservedBytes;
        long sum = 0; var pending = new Stack<FolderEntry>(); pending.Push(folder);
        while (pending.TryPop(out var child)) { sum += child.LogicalBytes; foreach (var next in child.Children) pending.Push(next); }
        return sum;
    }
    void RebuildDiagnostics()
    {
        if (nodes.Count == 0) return;
        result.Issues.Clear(); result.UnverifiedPaths.Clear(); result.IssueCount = 0; result.UnknownAllocation = 0;
        foreach (var node in nodes)
        {
            node.Folder.IssueCount = node.ScanIssueCount + node.ValidationIssueCount;
            result.IssueCount += node.Folder.IssueCount;
            result.Issues.AddRange(node.ScanIssues.Concat(node.ValidationIssues).Take(ScanResult.IssueLimit - result.Issues.Count));
            result.UnverifiedPaths.UnionWith(node.ScanUnsafe); result.UnverifiedPaths.UnionWith(node.ValidationUnsafe);
            if (!node.OwnStreams.StreamsKnown) result.UnknownAllocation++;
            result.UnknownAllocation += node.Files.Count(file => file.Unverified || !file.Allocated.HasValue || FileIdentity.SharingUnknown(file.HardLinked, file.Id));
        }
    }
    // A folder whose list changed is blocked together with everything below it, unless the last round ended normally and confirmed
    // some of its subfolders: then only its own files and its other entries stay blocked. Children come before parents, because a
    // subfolder that ends up blocked confirms nothing for the folder above it.
    void MarkChangedFolders()
    {
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            var node = nodes[i]; string path = node.Folder.Path;
            if (!node.ListChanged) continue;
            var confirmed = result.ChangingFolders.Count == 0 || node.Invalid || node.ScanUnsafe.Contains(path) ? []
                : node.Children.Where(child => child.Confirmed && !result.UnverifiedPaths.Contains(child.Folder.Path)).ToList();
            if (confirmed.Count == 0) { result.UnverifiedPaths.Add(path); continue; }
            result.ChangedFolders.Add(path);
            result.ConfirmedFolders.UnionWith(confirmed.Select(child => child.Folder.Path));
        }
    }
    void StaleDuplicate(FolderEntry owner, string? name)
    {
        string path = name == null ? owner.Path : Path.Combine(owner.Path, name);
        if (result.UnverifiedPaths.Contains(path)) return;
        if (owner.Measurement == MeasurementState.Measured) owner.Measurement = MeasurementState.Partial;
        RememberUnsafe(owner, path);
        Issue(owner, path, L.T("Ölçüm doğrulanamadı: aynı dosya başka bir konumda da görüldü; doğrulama sırasında taşınmış olabilir."));
    }
    void AggregateObservations()
        => ObservationAggregate.Apply(result, nodes.Select(node => new ObservationOwner(node.Folder,
            node.OwnStreams, node.Files, node.Files.Count)), fileLimit, IdentityCapacity.ForObservations(nodes), StaleDuplicate);
}