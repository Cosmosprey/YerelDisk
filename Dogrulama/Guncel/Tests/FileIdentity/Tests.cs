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
        foreach (Action test in new Action[] { Counting, HardLinks, UncertainSharing, MovedFolders, () => OpeningFolders(fixtures), () => OpeningFiles(fixtures), Index, Planner, Execution })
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
