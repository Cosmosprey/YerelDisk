using System.Reflection;
using YerelDisk;

// Which file IDs identify a file. The unusual IDs cannot be produced on NTFS, so they are put into prepared observations; the
// directory and file checks use real handles.
static class FileIdentityTests
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    // 0: the file system has no ID. All bits set: ReFS could not express its 128-bit ID in 64 bits (MS-FSCC 2.1.9).
    static readonly ulong[] NoIdentity = [0, ulong.MaxValue];
    static readonly List<string> log = [];
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }

    static int Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]), fixtures = Directory.CreateDirectory(Path.Combine(output, "own-fixtures")).FullName;
        int failures = 0;
        foreach (Action test in new Action[] { Counting, HardLinks, UncertainSharing, MovedFolders, () => OpeningFolders(fixtures), () => OpeningFiles(fixtures), Index, Planner, Execution,
            CopiedDisk, SameVolume, UnknownVolume, CopiedDiskRefresh, () => RealSameVolume(fixtures) })
        {
            if (args.Length > 1 && !args[1].Split(',').Contains(test.Method.Name)) continue;
            try { test(); } catch (Exception ex) { failures++; log.Add("FAIL " + ex); }
        }
        log.Add(failures == 0 ? $"ALL CHECKS PASSED ({log.Count(line => line.StartsWith("PASS "))})" : $"{failures} failures");
        File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); return failures == 0 ? 0 : 1;
    }
    static string Name(ulong id) => id == 0 ? "0" : "0xFFFFFFFFFFFFFFFF";
    static FileObservation Observed(string name, long size, ulong id, bool linked = false, uint volume = 1) => new(name, size, 4096, DateTime.MinValue, volume, id, linked, 0, 0, false, "");

    // Totals of two folders whose files were observed as given.
    static (ScanResult Scan, FolderEntry[] Folders, int Stale) Count(params FileObservation[][] files)
    {
        var root = new FolderEntry(@"C:\kimlik", null); var folders = files.Select((_, i) => new FolderEntry(root.Path + @"\k" + i, root)).ToArray(); root.Children.AddRange(folders);
        var scan = new ScanResult(root); int stale = 0;
        ObservationAggregate.Apply(scan, folders.Select((folder, i) => new ObservationOwner(folder, default, files[i], files[i].Length)).ToArray(), 10, 0, (_, _) => stale++);
        return (scan, folders, stale);
    }

    static void Counting()
    {
        var sizes = Enumerable.Range(0, 1001).Select(i => 999L + i).ToArray();
        foreach (ulong none in NoIdentity)
        {
            var (scan, folders, stale) = Count(sizes[..500].Select((size, i) => Observed("a" + i, size, none)).ToArray(), sizes[500..].Select((size, i) => Observed("b" + i, size, none)).ToArray());
            Check(folders.Sum(f => f.FileCount) == 1001 && folders.Sum(f => f.LogicalBytes) == sizes.Sum() && folders.Sum(f => f.AllocatedBytes) == 1001 * 4096, $"1,001 files with the ID {Name(none)} are 1,001 files");
            Check(stale == 0 && scan.FileCandidates!.Count() == 1001 && scan.Files.All(file => !file.Unverified && !file.HardLinked), $"None of them is taken for a moved file ({Name(none)})");
        }
        var known = Count([Observed("eski", 10, 42)], [Observed("yeni", 10, 42)]);
        Check(known.Stale == 2 && known.Folders.Sum(f => f.FileCount) == 1, "Two single-link files with the same real ID are still one moved file");
    }

    static void HardLinks()
    {
        foreach (ulong none in NoIdentity)
        {
            var (scan, folders, stale) = Count([Observed("a", 5000, none, linked: true)], [Observed("b", 5000, none, linked: true), Observed("c", 7000, none, linked: true)]);
            Check(scan.HardLinkAliases == 0 && stale == 0 && scan.PhysicalLinks.Count == 0 && folders.Sum(f => f.AllocatedBytes) == 3 * 4096 && folders.Sum(f => f.LogicalBytes) == 17_000, $"Hard links without an ID are not matched with each other ({Name(none)})");
            Check(scan.Files.All(file => file.HardLinked), $"They keep the mark that they share their data ({Name(none)})");
        }
        var known = Count([Observed("a", 5000, 42, linked: true)], [Observed("b", 5000, 42, linked: true)]);
        Check(known.Scan.HardLinkAliases == 1 && known.Folders.Sum(f => f.AllocatedBytes) == 4096, "Hard links with a real ID are counted once");
    }

    static ScanRun Run(string root, out ScanResult result, NativeDirectory? directory = null)
    {
        var run = new ScanRun(root, null, CancellationToken.None, 10, [], new ScanPolicy(directory == null ? (1, 1) : NativeMetadata.Identity(directory.Handle)));
        result = (ScanResult)typeof(ScanRun).GetField("result", Flags)!.GetValue(run)!; typeof(ScanRun).GetField("stop", Flags)!.SetValue(run, new CancellationTokenSource()); return run;
    }
    static T Field<T>(ScanRun run, string name) => (T)typeof(ScanRun).GetField(name, Flags)!.GetValue(run)!;

    // Without an ID nobody can tell whether another name of a hard-linked file was counted already, so the allocated total is not exact.
    static void UncertainSharing()
    {
        (long Unknown, string Label)[] Measure(ulong id) => new[] { true, false }.Select(linked =>
        {
            var run = Run(@"C:\kimlik", out var result); var node = new ScanNode(result.Root, null, null, "") { Enumerated = true, OwnStreams = new(0, 0, 1, 1, 1, FileAttributes.Directory, 0, 0, true, "") };
            node.Files.Add(Observed("a", 10, id, linked)); Field<List<ScanNode>>(run, "nodes").Add(node); typeof(ScanRun).GetMethod("RebuildDiagnostics", Flags)!.Invoke(run, null);
            return (result.UnknownAllocation, linked ? "hard link" : "single");
        }).ToArray();
        foreach (ulong none in NoIdentity) Check(Measure(none) is [(1, _), (0, _)], $"A hard link without an ID counts as an incomplete measurement of the allocated space, a file with one name does not ({Name(none)})");
        Check(Measure(42) is [(0, _), (0, _)], "With a real ID the measurement is complete");
    }

    // After a folder was measured again, the places that still list the same folder or file are checked too.
    static void MovedFolders()
    {
        List<ScanNode> Sources(ulong folderId, ulong fileId)
        {
            var run = Run(@"C:\kimlik", out var result); var root = new ScanNode(result.Root, null, null, ""); var nodes = Field<List<ScanNode>>(run, "nodes"); nodes.Add(root);
            foreach (string name in new[] { "yeni", "eski" })
            {
                var folder = new FolderEntry(result.Root.Path + "\\" + name, result.Root) { ObservedId = folderId }; result.Root.Children.Add(folder);
                var node = new ScanNode(folder, root, null, name); node.Files.Add(Observed("dosya", 10, fileId)); root.Children.Add(node); nodes.Add(node);
            }
            Field<System.Collections.Concurrent.ConcurrentDictionary<string, byte>>(run, "refreshedPaths")[result.Root.Path + @"\yeni"] = 0;
            return (List<ScanNode>)typeof(ScanRun).GetMethod("MovedAwaySources", Flags)!.Invoke(run, null)!;
        }
        foreach (ulong none in NoIdentity) Check(Sources(none, none).Count == 0, $"Folders and files without an ID are not taken for moved ones ({Name(none)})");
        Check(Sources(42, 0).Count == 1 && Sources(0, 42).Count == 1, "A folder or a file with a real ID that is listed twice is");
    }

    static void OpeningFolders(string fixtures)
    {
        string root = Path.Combine(fixtures, "klasör"); Directory.CreateDirectory(Path.Combine(root, "alt")); Directory.CreateDirectory(Path.Combine(root, "başka"));
        using var parent = NativeDirectory.OpenRoot(root); ulong own, other;
        using (var directory = parent.OpenDirectory("alt", null)) own = NativeMetadata.Identity(directory.Handle).Id;
        using (var directory = parent.OpenDirectory("başka", null)) other = NativeMetadata.Identity(directory.Handle).Id;
        bool Opens(ulong? expected) { try { using var directory = parent.OpenDirectory("alt", expected); return true; } catch (ScopeChangedException) { return false; } }
        Check(own != 0 && own != ulong.MaxValue && own != other && Opens(own), "A folder with the listed ID is opened");
        Check(!Opens(other) && !Opens(own + 1) && !Opens(1) && !Opens(ulong.MaxValue - 1), "A folder with another ID than the listed one is refused");
        foreach (ulong none in NoIdentity) Check(Opens(none), $"A folder that was listed without an ID is opened by its name ({Name(none)})");
    }

    static void OpeningFiles(string fixtures)
    {
        string root = Directory.CreateDirectory(Path.Combine(fixtures, "dosya")).FullName; File.WriteAllBytes(Path.Combine(root, "a.bin"), new byte[7]);
        using var directory = NativeDirectory.OpenRoot(root); ulong own; using (var file = directory.OpenFile("a.bin")) own = NativeMetadata.Identity(file).Id;
        (FileObservation File, ScanResult Result) Measure(ulong listed)
        {
            var run = Run(root, out var result, directory); var type = typeof(ScanRun).GetNestedType("Frame", BindingFlags.NonPublic)!; var node = new ScanNode(result.Root, null, directory, "");
            var frame = Activator.CreateInstance(type, Flags, null, [node], null)!;
            try { typeof(ScanRun).GetMethod("Entry", Flags)!.Invoke(run, [null, frame, new NativeEntry("a.bin", 7, DateTime.MinValue, FileAttributes.Normal, listed), long.MaxValue]); }
            finally { ((IDisposable)type.GetProperty("Entries", Flags)!.GetValue(frame)!).Dispose(); }
            return (node.Files.Single(), result);
        }
        foreach (ulong none in NoIdentity)
        {
            var (file, result) = Measure(none);
            Check(!file.Unverified && file.Id == own && file.Allocated.HasValue && !result.NeedsRetry && result.IssueCount == 0, $"A file that was listed without an ID is measured without a warning ({Name(none)})");
        }
        var replaced = Measure(own + 1);
        Check(replaced.File.Unverified && replaced.Result.NeedsRetry, "A file with another ID than the listed one stays unverified");
    }

    static void Index()
    {
        foreach (ulong none in NoIdentity)
        {
            var root = Fixture.Old(configure: (r, _, _) => r.ObservedId = none);
            Check(root.Scan.RefreshIndex!.State == RefreshIndexState.IdentityUnavailable, $"A root without an ID has no index for a folder refresh ({Name(none)})");
            var file = Fixture.Old(outside: none);
            Check(file.Scan.RefreshIndex is { Captured: true, HasUncertainty: true }, $"A file without an ID makes the index uncertain ({Name(none)})");
        }
        Check(Fixture.Old().Scan.RefreshIndex is { Captured: true, HasUncertainty: false }, "Real IDs leave it certain");
    }

    static void Planner()
    {
        foreach (ulong none in NoIdentity)
        {
            Check(Fixture.Plan(Fixture.Old(outside: none)) is { Action: RefreshAction.MeasureScope, Reason: RefreshReason.UnsafeEvidence }, $"A file without an ID anywhere means that everything is measured ({Name(none)})");
            Check(Fixture.Plan(Fixture.Old(inside: none)) is { Action: RefreshAction.MeasureScope, Reason: RefreshReason.UnsafeEvidence }, $"Also if it is in the selected folder ({Name(none)})");
            Check(Fixture.Plan(Fixture.Old(), Fixture.Fresh(fileId: none)) is { Action: RefreshAction.MeasureScope, Reason: RefreshReason.FreshUncertain }, $"Also if only the new measurement has it ({Name(none)})");
            Check(Fixture.Plan(Fixture.Old(configure: (_, a, _) => a.ObservedId = none)) is { Action: RefreshAction.MeasureScope, Reason: RefreshReason.SelectedUncertain }, $"A selected folder without an ID is not refreshed alone ({Name(none)})");
            var live = Fixture.Old(); live.Live[0] = live.Live[0] with { Id = none };
            Check(Fixture.Plan(live) is { Action: RefreshAction.KeepPrevious, Reason: RefreshReason.RootIdentityUnavailable }, $"A root without an ID keeps the old result ({Name(none)})");
            var before = Fixture.Old(); before.Scan.Root.ObservedId = none; before.Live[0] = before.Live[0] with { Id = none };
            Check(Fixture.Plan(before) is { Action: RefreshAction.KeepPrevious, Reason: RefreshReason.RootIdentityUnavailable }, $"Two missing IDs do not prove the same root ({Name(none)})");
        }
    }

    // A disk that was copied sector by sector has the serial number and the file IDs of the original. Only the volume GUID differs.
    static readonly Guid First = Guid.Parse("6b957104-63e5-48ba-84c9-e299aa9a89d0"), Second = Guid.Parse("0f0ed7fd-6d5e-4d0c-9d5c-3a5f2f1f7a11");
    const long Budget = 1024 * 1024;

    // Two finished root scans, merged by the same code as in a real scan of several roots. Each root has the folders a and b.
    static ScanResult Merge((string Path, uint Serial, Guid? Volume, FileObservation[] A, FileObservation[] B)[] roots, long budget = Budget)
    {
        var type = typeof(VerifiedScan).GetNestedType("RootState", BindingFlags.NonPublic)!; var states = Array.CreateInstance(type, roots.Length);
        for (int i = 0; i < roots.Length; i++)
        {
            var (path, serial, volume, a, b) = roots[i]; var root = new FolderEntry(path, null) { ObservedId = 10 };
            var folders = new[] { root, new FolderEntry(path + @"\a", root) { ObservedId = 20 }, new FolderEntry(path + @"\b", root) { ObservedId = 30 } }; root.Children.AddRange(folders[1..]);
            var scan = new ScanResult(root) { Folders = 3 }; FileObservation[][] files = [[], a, b];
            FileMetadata Own(FolderEntry folder) => new(0, 0, 1, serial, folder.ObservedId, FileAttributes.Directory, 0, 0, true, "");
            ObservationAggregate.Apply(scan, folders.Select((folder, k) => new ObservationOwner(folder, Own(folder), files[k], files[k].Length)).ToArray(), 100, 0, (_, _) => throw new Exception("Stale within one root"));
            foreach (var child in root.Children) { root.LogicalBytes += child.LogicalBytes; root.AllocatedBytes += child.AllocatedBytes; root.FileCount += child.FileCount; }
            scan.RefreshDirectoryCandidates = folders.Select(f => (f, new RefreshDirectoryData(f.Path, f.Parent?.Path, f.ObservedId, Own(f), default, f.Measurement, true, f.LogicalBytes, f.AllocatedBytes, f.FileCount, f.IssueCount)));
            var state = Activator.CreateInstance(type, Flags, null, [path], null)!;
            type.GetField("Identity", Flags)!.SetValue(state, (serial, 10UL)); type.GetField("VolumeId", Flags)!.SetValue(state, volume); type.GetField("Result", Flags)!.SetValue(state, scan); states.SetValue(state, i);
        }
        var merged = (ScanResult)typeof(VerifiedScan).GetMethod("Merge", Flags)!.Invoke(null, [states, 100, TimeSpan.Zero, ScanExclusions.None, budget, CancellationToken.None])!;
        merged.RootVolumeIds = roots.Where(root => root.Volume.HasValue).ToDictionary(root => root.Path, root => root.Volume!.Value); return merged;
    }
    static string Totals(ScanResult scan) => string.Join(" | ", scan.Root.Children.Append(scan.Root).Select(f => $"{f.FileCount}/{f.LogicalBytes}/{f.AllocatedBytes}/{f.Measurement}")) + $" aliases {scan.HardLinkAliases} issues {scan.IssueCount} unverified {scan.UnverifiedPaths.Count} files {scan.Files.Count(f => !f.Unverified)}";
    // Ordinary files and one pair of hard links inside the root.
    static (FileObservation[] A, FileObservation[] B) Content(uint serial) => (
        [Observed("1", 1000, 101, volume: serial), Observed("2", 2000, 102, volume: serial), Observed("ad", 3000, 103, true, serial)],
        [Observed("4", 4000, 104, volume: serial), Observed("takma", 3000, 103, true, serial)]);
    static (string, uint, Guid?, FileObservation[], FileObservation[]) Disk(string path, uint serial, Guid? volume) => (path, serial, volume, Content(serial).A, Content(serial).B);

    static void CopiedDisk()
    {
        string expected = Totals(Merge([Disk(@"X:\", 7, First), Disk(@"Y:\", 8, Second)])); log.Add("Ayrı seri numarası: " + expected);
        string copied = Totals(Merge([Disk(@"X:\", 7, First), Disk(@"Y:\", 7, Second)])); log.Add("Klon: " + copied);
        Check(copied == expected && expected.Contains("aliases 2 issues 0 unverified 0 files 10"), "A copied disk gives the same totals as an unrelated disk with the same content, without a warning");
        string three = Totals(Merge([Disk(@"X:\", 7, First), Disk(@"Y:\", 7, Second), Disk(@"Z:\", 9, Guid.Parse("aa0ed7fd-6d5e-4d0c-9d5c-3a5f2f1f7a11"))]));
        Check(three.Contains("aliases 3 issues 0 unverified 0 files 15"), "A third disk with a serial of its own does not change that");
    }

    // Two selected folders of one volume, for example C:\A and C:\B.
    static (string, uint, Guid?, FileObservation[], FileObservation[])[] Shared(Guid? first, Guid? second) => [
        (@"C:\A", 7, first, [Observed("ad", 5000, 201, true, 7), Observed("tek", 1000, 202, volume: 7)], []),
        (@"C:\B", 7, second, [Observed("takma", 5000, 201, true, 7)], [Observed("başka", 2000, 203, volume: 7)])];
    static void SameVolume()
    {
        var merged = Merge(Shared(First, First));
        Check(merged.HardLinkAliases == 1 && merged.Root.AllocatedBytes == 3 * 4096 && merged.Root.LogicalBytes == 13_000 && merged.IssueCount == 0, "Hard links between two selected folders of one volume are counted once");
        Check(merged.Files.Count(file => file.HardLinked) == 2, "Both names are marked as shared");
        var moved = Merge([(@"C:\A", 7, First, [Observed("eski", 5000, 301, volume: 7)], []), (@"C:\B", 7, First, [Observed("yeni", 5000, 301, volume: 7)], [])]);
        Check(moved.Root.FileCount == 1 && moved.IssueCount == 1, "A file that moved from one selected folder to the other is still counted once");
    }

    static void UnknownVolume()
    {
        string today = Totals(Merge(Shared(First, First)));
        foreach (var (first, second) in new (Guid?, Guid?)[] { (null, null), (First, null), (null, First) })
            Check(Totals(Merge(Shared(first, second), 0)) == today, $"Without a readable GUID the serial number decides as before ({(first == null ? "-" : "GUID")}, {(second == null ? "-" : "GUID")})");
    }

    // Refreshing one folder of a copied disk: the plan, the fresh measurement and the rebuilt result.
    static void CopiedDiskRefresh()
    {
        RefreshRoot[] Live(ScanResult scan) => scan.RootPaths.Select(path => new RefreshRoot(path, 7, 10, scan.RootVolumeIds![path])).ToArray();
        var old = Merge([Disk(@"X:\", 7, First), Disk(@"Y:\", 7, Second)]);
        Check(old.RefreshIndex is { Captured: true, HasUncertainty: false }, "The result with a copied disk has a complete index");
        foreach (int disk in new[] { 0, 1 })
        {
            // Without the pair of hard links, which goes through both folders and would ask for a full scan on any disk.
            var plain = Merge([(@"X:\", 7, First, [Observed("1", 1000, 101, volume: 7)], [Observed("4", 4000, 104, volume: 7)]), (@"Y:\", 7, Second, [Observed("1", 1000, 101, volume: 7)], [Observed("4", 4000, 104, volume: 7)])]);
            var selected = plain.Root.Children[disk].Children[1]; var live = Live(plain); var limits = new RefreshMemoryLimits(Budget, 4 * Budget, 64 * 1024);
            var plan = RefreshPlanner.Evaluate(plain, selected, live, limits); Check(plan is { Action: RefreshAction.MeasureSelected }, $"The same IDs on the other disk do not ask for a full scan (disk {disk + 1}: {plan.Reason})");
            var root = new FolderEntry(selected.Path, null) { ObservedId = 30 }; var fresh = Fixture.Seal(root, [(root, Observed("4", 4500, 104, volume: 7)), (root, Observed("5", 500, 105, volume: 7))], [], Budget, 7, disk == 0 ? First : Second);
            plan = RefreshPlanner.Evaluate(plain, selected, live, limits, fresh.RefreshIndex); Check(plan is { Action: RefreshAction.MergeSelected }, $"Neither does the new measurement (disk {disk + 1}: {plan.Reason})");
            var next = RefreshRebuild.Build(plain, fresh, plan, live, 100, RefreshRebuild.DefaultScratchBudget, DateTimeOffset.UtcNow, default); var changed = next.Root.Children[disk]; var other = next.Root.Children[1 - disk];
            Check(changed.FileCount == 3 && changed.LogicalBytes == 6000 && other.FileCount == 2 && other.LogicalBytes == 5000 && next.Root.AllocatedBytes == 5 * 4096 && next.HardLinkAliases == 0 && next.IssueCount == 0, $"The rebuilt result has both disks in full (disk {disk + 1})");
            Check(next.RefreshIndex is { Captured: true } && RefreshPlanner.Evaluate(next, next.Root.Children[1 - disk].Children[0], live, limits).Action == RefreshAction.MeasureSelected, $"The next folder can be refreshed as well (disk {disk + 1})");
        }
        var sharedOld = Merge(Shared(First, First)); var target = sharedOld.Root.Children[0].Children[0];
        Check(RefreshPlanner.Evaluate(sharedOld, target, Live(sharedOld), Fixture.Limits) is { Action: RefreshAction.MeasureScope, Reason: RefreshReason.SharedOutside }, "A hard link into the other selected folder of the same volume still asks for a full scan");
    }

    // The same on a real NTFS volume, whose GUID can be read.
    static void RealSameVolume(string fixtures)
    {
        string a = Directory.CreateDirectory(Path.Combine(fixtures, "iki-kök", "A", "alt")).Parent!.FullName, b = Directory.CreateDirectory(Path.Combine(fixtures, "iki-kök", "B")).FullName;
        File.WriteAllBytes(Path.Combine(a, "alt", "ad.bin"), new byte[20_000]); File.WriteAllBytes(Path.Combine(b, "tek.bin"), new byte[9_000]);
        if (!CreateHardLinkW(Path.Combine(b, "takma.bin"), Path.Combine(a, "alt", "ad.bin"), 0)) throw new System.ComponentModel.Win32Exception();
        var scan = VerifiedScan.Scan([a, b], null, default, 10, 2, null, 4 * Budget); long one = scan.Files.First(file => file.Name == "ad.bin").Allocated!.Value, single = scan.Files.First(file => file.Name == "tek.bin").Allocated!.Value;
        Check(scan.RootVolumeIds!.Values.Distinct().Count() == 1 && scan.HardLinkAliases == 1 && scan.Root.AllocatedBytes == one + single && scan.Root.FileCount == 3 && scan.IssueCount == 0, "Real hard links between two selected folders are counted once");
        using var refresh = RefreshExecution.Prepare(scan, scan.Root.Children[0].Children[0], 10, 2, new RefreshMemoryLimits(4 * Budget, 16 * Budget, 64 * 1024));
        Check(refresh is { Action: RefreshAction.MeasureScope, Reason: RefreshReason.SharedOutside } && refresh.ValidateForCommit().Root.AllocatedBytes == one + single, "Refreshing one of them measures everything and keeps the total");
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern bool CreateHardLinkW(string alias, string original, nint security);

    static void Execution()
    {
        foreach (ulong none in NoIdentity)
        {
            var tree = Fixture.Old(); tree.Scan.Root.ObservedId = none;
            using var refused = RefreshExecution.Prepare(tree.Scan, tree.Selected, 1, 1, Fixture.Limits);
            Check(refused is { PreparedResult: null, Reason: RefreshReason.RootIdentityUnavailable } && refused.Error.Length == 0, $"A folder refresh stops before it opens a root whose old ID is missing ({Name(none)})");
        }
    }
}
