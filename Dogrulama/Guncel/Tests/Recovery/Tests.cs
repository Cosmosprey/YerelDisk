using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using YerelDisk;
using YerelDisk.Presentation;

static class RecoveryTests
{
    static string output = "", fixtures = "";
    static int failures;
    static readonly List<string> log = [];
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }
    static string Dir(string name) { string path = Path.Combine(fixtures, name); Directory.CreateDirectory(path); return path; }
    static void Data(string directory, string name, int size) => File.WriteAllBytes(Path.Combine(directory, name), new byte[size]);
    static ScanResult Scan(string[] roots, Action<ScanProgress>? action = null, CancellationToken token = default, int limit = 100, int workers = 4)
        => VerifiedScan.Scan(roots, action == null ? null : new Progress(action), token, limit, workers);
    static int Main(string[] args)
    {
        output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        fixtures = Path.Combine(output, "fixtures-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(fixtures);
        foreach (Action test in new Action[] { Fingerprint, Stable, LockedFile, LockedFolder, SinglePassOpenErrorTest, ChangedParent, ChangingFolder, ChangingRoot, ChangingSubfolders, ChangingCancelled, ListingLag, EntryIdentity, MetadataStreamsAndFallback, RootClassification, LargeAddition, Growth, RankingAfterShrink, Persistent, PersistentChild, CancelValidation, CancelRetry, RootReplacement, JunctionReplacement, CaseSensitiveSiblings, HardLinks, DeniedRoot, FallbackObservation, LostChildAccess, MissingRoot, () => Presentation().GetAwaiter().GetResult(), Performance })
        {
            if (args.Length > 1 && !args[1].Split(',').Contains(test.Method.Name)) continue;
            try { test(); }
            catch (Exception ex) { failures++; log.Add("FAIL " + test.Method.Name + ": " + ex); }
            File.WriteAllLines(Path.Combine(output, "results.txt"), log);
        }
        log.Add($"RESULT PASS={log.Count(l => l.StartsWith("PASS "))}; Failures={failures}");
        File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); return failures == 0 ? 0 : 1;
    }
    static void Fingerprint()
    {
        var a = new NativeEntry("a.bin", 1, DateTime.MinValue, FileAttributes.Normal, 1);
        var b = new NativeEntry("b.bin", 2, DateTime.MinValue, FileAttributes.Normal, 2);
        DirectoryFingerprint first = default, reverse = default, changed = default;
        first.Add(a); first.Add(b); reverse.Add(b); reverse.Add(a); changed.Add(a); changed.Add(b with { Size = 9 });
        Check(first == reverse, "Metadata fingerprint ignores enumeration ordering");
        Check(first != changed, "Metadata fingerprint detects size change");
        DirectoryFingerprint directoryA = default, directoryB = default;
        directoryA.Add(a with { Attributes = FileAttributes.Directory }); directoryB.Add(a with { Attributes = FileAttributes.Directory, Modified = DateTime.Now });
        Check(directoryA == directoryB, "Directory timestamps are not a false change signal; directory content has its own fingerprint");
    }
    static void Stable()
    {
        string root = Dir("stable"), child = Path.Combine(root, "child"); Directory.CreateDirectory(child);
        Data(root, "a.bin", 31); Data(child, "b.bin", 12);
        var one = Scan([root], workers: 1); var four = Scan([root]);
        log.Add($"DIAG stable one: files={one.Root.FileCount}; bytes={one.Root.LogicalBytes}; retry={one.RetryCount}; needs={one.NeedsRetry}; state={one.Root.Measurement}; unsafe={one.UnverifiedPaths.Count}; issues={string.Join(" | ",one.Issues.Select(i=>i.Path+": "+i.Reason))}; history={string.Join(" | ",one.VerificationHistory)}");
        Check(one.Root.FileCount == 2 && one.Root.LogicalBytes == 43 && !one.HasUnverified && one.RetryCount == 0, "Stable tree completes without retries or uncertainty");
        Check(four.Root.LogicalBytes == one.Root.LogicalBytes && four.Root.AllocatedBytes == one.Root.AllocatedBytes, "One/four worker verified totals agree");
        Check(four.CanUsePath(Path.Combine(child, "b.bin")), "Validated paths remain actionable");
    }
    static void LargeAddition()
    {
        string root = Dir("addition"); Data(root, "small.bin", 17); bool done = false;
        var result = Scan([root], p => { if (!done && p.Current.Contains("Doğrulama: ")) { done = true; Data(root, "huge.bin", 8192); } }, limit: 1);
        Check(result.RetryCount == 1 && !result.NeedsRetry && !result.HasUnverified, "Change after first measurement is remeasured once and resolved");
        Check(result.Root.FileCount == 2 && result.Root.LogicalBytes == 8209, "Replacement attempt does not double count old totals");
        Check(result.Files.Count == 1 && result.Files[0].Name == "huge.bin" && result.Files[0].Size == 8192, "Newly added large file is not lost behind retention limit");
    }
    // Renames a file away while its folder is being listed and back before the next listing: the name, identity and listing stay the
    // same but every open fails with the same native error, like a system file that Windows keeps locked.
    static ScanResult ScanWithLostOpen(string root, int failures, bool verify = true)
    {
        string file = Path.Combine(root, "locked.bin"), away = Path.Combine(fixtures, "away-" + Path.GetFileName(root)); int reports = 0, failed = 0;
        void Hide() { if (failed < failures && File.Exists(file)) { failed++; File.Move(file, away); } }
        void Restore() { if (File.Exists(away)) File.Move(away, file); }
        var result = VerifiedScan.Scan([root], new Progress(p =>
        {
            if (p.Phase == ScanPhase.InitialScan) { if (++reports == 1) Thread.Sleep(250); else if (reports == 2) Hide(); }
            else if (p.Phase == ScanPhase.Refresh && p.Current.StartsWith("Değişen klasör")) Hide();
            else Restore();
        }), CancellationToken.None, 100, 1, verifyDirectories: verify);
        Restore(); Check(failed == failures, "Fixture made the open fail " + failures + " time(s)");
        return result;
    }
    static void LockedFile()
    {
        string root = Dir("locked"), child = Path.Combine(root, "child"); Directory.CreateDirectory(child); Data(child, "quiet.bin", 40); Data(root, "a.bin", 10); Data(root, "locked.bin", 500);
        var result = ScanWithLostOpen(root, 2);
        string file = Path.Combine(root, "locked.bin");
        Check(result.RetryCount == 1 && !result.NeedsRetry, "A file that fails to open twice in the same way is unmeasurable, not a change");
        Check(result.Root.Measurement == MeasurementState.Partial && result.Files.Single(f => f.Name == "locked.bin").Unverified && !result.CanUsePath(file)
            && result.Issues.Any(i => i.Path == file) && result.UnknownAllocation == 1, "The unmeasurable file stays visible as partial, unverified and warned");
        Check(result.CanUsePath(Path.Combine(child, "quiet.bin")) && result.Root.LogicalBytes == 550, "Its folder keeps the verified neighbours and the listed size");
        string once = Dir("locked-once"); Data(once, "a.bin", 10); Data(once, "locked.bin", 500);
        var recovered = ScanWithLostOpen(once, 1);
        Check(recovered.RetryCount == 1 && !recovered.NeedsRetry && !recovered.HasUnverified && recovered.Root.LogicalBytes == 510, "A file that opens on the second attempt is measured normally");
    }
    // The plan has one letter for each stage: scan, check, refresh, check, refresh, check. L holds root\box\locked open without
    // sharing, so that every other open fails with error 32; H hides it after its folder was listed, which gives error 2; O leaves it.
    static ScanResult ScanWithClosedFolder(string root, string plan, Action? eachRound = null)
    {
        string folder = Path.Combine(root, "box", "locked"), away = Path.Combine(fixtures, "away-" + Path.GetFileName(root)); int round = 0, refreshed = 0; Microsoft.Win32.SafeHandles.SafeFileHandle? held = null;
        Tree(root, @"box\a.bin", 10); Tree(root, @"box\locked\inner.bin", 500); Tree(root, @"box\quiet\x.bin", 40);
        void Set(int stage)
        {
            held?.Dispose(); held = null; if (Directory.Exists(away)) Directory.Move(away, folder);
            if (plan[stage] == 'H') Directory.Move(folder, away);
            for (int i = 0; plan[stage] == 'L'; i++)
            {
                held = CreateFileW(folder, 0x80000000, 0, 0, 3, 0x02000000, 0); if (!held.IsInvalid) break;
                if (i == 50) throw new Exception("Fixture could not lock the folder"); Thread.Sleep(20);
            }
        }
        Set(0);
        try
        {
            return VerifiedScan.Scan([root], new Progress(p =>
            {
                if (p.Current == "Doğrulama: " + root) { Set(2 * ++round - 1); eachRound?.Invoke(); }
                else if (p.Phase == ScanPhase.Refresh && p.Current == "Değişen klasör yeniden ölçülüyor · " + Path.Combine(root, "box") && refreshed < round) { refreshed = round; Set(2 * round); }
            }), CancellationToken.None, 100, 1);
        }
        finally { held?.Dispose(); if (Directory.Exists(away)) Directory.Move(away, folder); }
    }
    static void LockedFolder()
    {
        string root = Dir("locked-folder"), box = Path.Combine(root, "box"), folder = Path.Combine(box, "locked"); var result = ScanWithClosedFolder(root, "LLLLLL");
        Check(result.RetryCount == 2 && result.VerificationRounds == 3, "A folder that cannot be opened is tried again in every round");
        Check(!result.NeedsRetry && result.ChangingFolders.Count == 0 && !WorkspaceViewModel.ResultStatus(result).Contains("değişmeye"), "The same error in every attempt means that the folder is unmeasurable, not that its parent keeps changing");
        Check(Folder(result, folder).Measurement == MeasurementState.Unknown && result.Issues.Any(i => i.Path == folder) && !result.CanUsePath(folder) && Folder(result, box).Measurement == MeasurementState.Partial && result.Root.Measurement == MeasurementState.Partial && result.HasUnverified,
            "The unmeasurable folder stays visible as unknown and warned, and the folders above it stay partial");
        Check(Verified(result, Path.Combine(box, "a.bin")) && Verified(result, Path.Combine(box, "quiet", "x.bin")) && result.Root.LogicalBytes == 50 && result.Root.FileCount == 2, "Its neighbours are verified and its size is not made up");
        foreach (var (plan, retries) in new[] { ("LLOOOO", 1), ("LLLLOO", 2) })
        {
            var opened = ScanWithClosedFolder(Dir("locked-" + plan), plan);
            Check(opened.RetryCount == retries && !opened.NeedsRetry && !opened.HasUnverified && opened.Root.LogicalBytes == 550 && opened.IssueCount == 0, $"A folder whose lock ends is measured in refresh {retries}");
        }
        foreach (var (plan, label) in new[] { ("OLLLLL", "was read before"), ("LLOLLL", "was open in between"), ("LLLLHL", "fails in another way") })
        {
            string other = Dir("locked-" + plan); var changing = ScanWithClosedFolder(other, plan);
            Check(changing.NeedsRetry && changing.ChangingFolders.SetEquals([Path.Combine(other, "box")]) && !changing.CanUsePath(Path.Combine(other, "box", "locked")), $"A folder that {label} still counts as a change ({plan})");
        }
        string both = Dir("locked-and-changing"), busy = Path.Combine(both, "busy"); Tree(both, @"busy\log-0.bin", 1); int n = 0; var mixed = ScanWithClosedFolder(both, "LLLLLL", () => Data(busy, "log-" + ++n + ".bin", n));
        Check(mixed.NeedsRetry && mixed.ChangingFolders.SetEquals([busy]) && Folder(mixed, Path.Combine(both, "box", "locked")).Measurement == MeasurementState.Unknown, "Beside a folder that does change, only that one is counted");
    }
    static void SinglePassOpenErrorTest() => SinglePassOpenError().GetAwaiter().GetResult();
    static async Task SinglePassOpenError()
    {
        string root = Dir("single-pass-open"); Data(root, "a.bin", 10); Data(root, "locked.bin", 500);
        var first = VerifiedScan.Scan([root], null, CancellationToken.None, 100, 1, verifyDirectories: false);
        var next = ScanWithLostOpen(root, 1, verify: false);
        Check(next.VerificationSkipped && !next.NeedsRetry && next.Issues.All(i => !i.Reason.Contains("kontrol turundan")), "An open error in a single-pass scan never claims failed verification rounds");
        Check(next.Root.Measurement == MeasurementState.Partial && next.Files.Single(f => f.Name == "locked.bin").Unverified && next.Issues.Any(i => i.Path.EndsWith("locked.bin")) && !next.CanUsePath(Path.Combine(root, "locked.bin")),
            "The file that did not open stays partial, unverified and warned");
        var results = new Queue<ScanResult>([first, next]);
        using var model = new WorkspaceViewModel(new QueueService(results)); model.Roots.Add(root); model.SinglePass = true;
        await model.ScanAsync(); await model.RemeasureAsync();
        Check(ReferenceEquals(model.Scan, next) && !model.HasError, "Remeasuring in single-pass mode accepts a result with one unmeasured file");
    }
    sealed class QueueService(Queue<ScanResult> results) : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> roots) => roots.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token) => Task.FromResult(new ScanOutcome(results.Dequeue(), []));
    }
    static void ChangedParent()
    {
        string root = Dir("changed-parent"); Data(root, "a.bin", 10);
        foreach (string name in new[] { "busy", "gone", "swap" }.Concat(Enumerable.Range(0, 9).Select(i => "quiet" + i))) { Directory.CreateDirectory(Path.Combine(root, name)); Data(Path.Combine(root, name), "x.bin", 100); }
        bool changed = false;
        var result = Scan([root], p =>
        {
            if (changed || !p.Current.Contains("Doğrulama: " + root)) return;
            changed = true; Data(root, "new.bin", 5); Data(Path.Combine(root, "busy"), "late.bin", 7);
            Directory.Move(Path.Combine(root, "gone"), Path.Combine(fixtures, "changed-parent-gone")); Directory.Move(Path.Combine(root, "swap"), Path.Combine(fixtures, "changed-parent-swap"));
            Directory.CreateDirectory(Path.Combine(root, "swap")); Data(Path.Combine(root, "swap"), "other.bin", 3);
        });
        // The removed and the replaced folder cannot be opened, so 11 of 13 are checked.
        Check(result.VerificationHistory.First(h => h.StartsWith("Doğrulama 1:")).Contains(" 11/13 "), "A changed folder does not postpone the check of its subfolders to the next round");
        Check(result.RetryCount == 1 && result.VerificationRounds == 2 && !result.HasUnverified, "Changes in a folder and below it are found and remeasured in the same round");
        Check(result.Root.LogicalBytes == 10 + 5 + 100 + 7 + 3 + 9 * 100 && result.Root.Children.All(f => f.Name != "gone") && result.Files.Any(f => f.Path.EndsWith(@"swap\other.bin")) && !result.Files.Any(f => f.Path.EndsWith(@"swap\x.bin")),
            "A removed subfolder disappears and a replacement with the same name is measured as a new folder");
    }
    // Changes the tree at the start of every verification round, so the last round still finds a change.
    static ScanResult ScanWhileChanging(string[] roots, string root, Action<int> change, long index = 0)
    {
        int round = 0;
        var result = VerifiedScan.Scan(roots, new Progress(p => { if (p.Current == "Doğrulama: " + root) change(++round); }), CancellationToken.None, 100, 4, refreshIndexBudgetBytes: index);
        Check(round == 3 && result.NeedsRetry, "Fixture still changes in the third round: " + Path.GetFileName(root)); return result;
    }
    static FolderEntry Folder(ScanResult result, string path)
    {
        var pending = new Stack<FolderEntry>([result.Root]);
        while (pending.TryPop(out var next)) { if (next.Path == path) return next; foreach (var child in next.Children) pending.Push(child); }
        throw new Exception("Folder not in result: " + path);
    }
    static bool Verified(ScanResult result, string file) => result.CanUsePath(file) && !result.Files.Single(f => f.Path == file).Unverified;
    static bool Blocked(ScanResult result, string file) => !result.CanUsePath(file) && result.Files.Single(f => f.Path == file).Unverified;
    static string Tree(string root, string relative, int size) { string file = Path.Combine(root, relative); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllBytes(file, new byte[size]); return file; }
    static void ChangingFolder()
    {
        string root = Dir("changing"), healthy = Dir("changing-healthy"), busy = Path.Combine(root, "busy"); Data(healthy, "healthy.bin", 40);
        string old = Tree(root, @"busy\old.bin", 30), keep = Tree(root, @"busy\inner\keep.bin", 70), deep = Tree(root, @"busy\inner\deep\deep.bin", 5), quiet = Tree(root, @"quiet\x.bin", 200);
        var result = ScanWhileChanging([root], root, n => Data(busy, "log-" + n + ".bin", n), 4 << 20);
        Check(result.RetryCount == 2 && result.RefreshIndex is { Captured: false }, "A folder that changes in every round ends the scan after three rounds and without a refresh index");
        Check(Verified(result, keep) && Verified(result, deep) && Folder(result, Path.Combine(busy, "inner")).Measurement == MeasurementState.Measured, "Subfolders confirmed in the last round stay verified below a changing folder");
        Check(Folder(result, busy).Measurement == MeasurementState.Partial && Blocked(result, old) && Blocked(result, Path.Combine(busy, "log-1.bin")) && !result.CanUsePath(Path.Combine(busy, "log-3.bin")),
            "The changing folder is partial and its own files stay unverified and blocked");
        Check(Verified(result, quiet) && result.Root.Measurement == MeasurementState.Partial && result.Root.LogicalBytes == 30 + 70 + 5 + 200 + 1 + 2, "Totals keep the latest measurement and the scan stays explicitly partial");
        Check(result.ChangingFolders.SetEquals([busy]) && result.UnverifiedPaths.Count == 0 && result.Issues.Any(i => i.Path == busy) && result.Issues.Any(i => i.Reason.Contains("CSV raporunda")), "The result names the changing folder and warns about it instead of calling the whole scan unstable");
        var (status, report) = Shown(result);
        Check(status.Contains("1 klasör tarama sırasında değişmeye devam etti") && status.Contains("kısmi sonuç") && report.Contains("\"Son turda hâlâ değişen klasör\";\"" + busy + "\""), "Status and CSV say how many folders kept changing and which ones");
        var both = ScanWhileChanging([root, healthy], root, n => Data(busy, "again-" + n + ".bin", n));
        Check(Verified(both, keep) && Blocked(both, old) && Verified(both, Path.Combine(healthy, "healthy.bin")), "The place of a change survives the merge of several roots");
    }
    static (string Status, string Report) Shown(ScanResult result)
    {
        using var model = new WorkspaceViewModel(new FakeService(new(result, []))); model.Roots.Add(result.RootPaths[0]); model.ScanAsync().GetAwaiter().GetResult();
        using var writer = new StringWriter(); ReportSnapshot.Capture(model).Write(writer); return (model.Status, writer.ToString());
    }
    static void ChangingRoot()
    {
        string root = Dir("changing-root"), page = Tree(root, "page.bin", 50), file = Tree(root, @"a\x.bin", 10);
        var result = ScanWhileChanging([root], root, n => Data(root, "page.bin", 100 * n));
        Check(result.Root.Measurement == MeasurementState.Partial && result.CanUsePath(root) && Verified(result, file) && Blocked(result, page), "A changing file directly in the root leaves the confirmed folders below it verified");
        string flat = Dir("changing-flat"); Data(flat, "a.bin", 10); var nothing = ScanWhileChanging([flat], flat, n => Data(flat, "page.bin", 100 * n));
        Check(nothing.Root.Measurement == MeasurementState.Previous && Shown(nothing).Status.Contains("Kararlı ölçüm alınamadı") && nothing.Issues.Any(i => i.Reason.Contains("kararlı ölçüm alınamadı")), "A scan that could confirm nothing below its root is still reported as not stable");
    }
    static void ChangingSubfolders()
    {
        string root = Dir("changing-swap"), busy = Path.Combine(root, "busy"), keep = Tree(root, @"busy\inner\keep.bin", 70), gone = Tree(root, @"busy\gone\x.bin", 20), swap = Tree(root, @"busy\swap\x.bin", 25);
        // The third round has no reason of its own to look at these subfolders. Only opening them again because their parent changed
        // can show that they are not the same any more.
        var result = ScanWhileChanging([root], root, n =>
        {
            Data(busy, "log-" + n + ".bin", n); if (n != 3) return;
            Directory.Move(Path.Combine(busy, "gone"), Path.Combine(fixtures, "changing-gone")); Directory.Move(Path.Combine(busy, "swap"), Path.Combine(fixtures, "changing-swapped"));
            Tree(root, @"busy\swap\other.bin", 3); Tree(root, @"busy\late\new.bin", 4);
        });
        Check(Verified(result, keep), "A folder with the same identity stays usable beside replaced and removed ones");
        Check(Blocked(result, gone) && Blocked(result, swap) && !result.CanUsePath(Path.Combine(busy, "swap")) && !result.CanUsePath(Path.Combine(busy, "swap", "other.bin")) && !result.CanUsePath(Path.Combine(busy, "late")),
            "A subfolder removed, replaced or added in the last round is blocked");
        Check(result.Files.All(f => f.Name is not ("other.bin" or "new.bin")) && Folder(result, Path.Combine(busy, "swap")).Measurement == MeasurementState.Previous, "The replacement is never adopted; the old observation is marked as the previous one");
    }
    static void ChangingCancelled()
    {
        string root = Dir("changing-cancel"), busy = Path.Combine(root, "busy"), old = Tree(root, @"busy\old.bin", 30), keep = Tree(root, @"busy\inner\keep.bin", 70); using var cts = new CancellationTokenSource(); bool changed = false;
        var result = Scan([root], p =>
        {
            if (!changed && p.Current.Contains("Doğrulama: ")) { changed = true; Data(busy, "new.bin", 9); }
            if (p.Current.StartsWith("Değişen alanlar")) cts.Cancel();
        }, cts.Token);
        Check(result.Cancelled && Blocked(result, old) && Blocked(result, keep) && Folder(result, busy).Measurement == MeasurementState.Previous, "Stopping before a changed folder is measured again keeps everything below it blocked");
    }
    static long ListedSize(string directory, string name) { using var d = NativeDirectory.OpenRoot(directory); return d.Entries().Single(e => e.Name == name).Size; }
    // NTFS brings the size and date in a folder listing up to date when a handle to the file closes. The scan opens every file, so it
    // refreshes stale listings itself; that must not look like a change made by somebody else.
    static void ListingLag()
    {
        string links = Dir("lag-links"), target = Dir("lag-target"), file = Path.Combine(target, "f.bin"); Data(target, "f.bin", 100);
        Check(CreateHardLinkW(Path.Combine(links, "g.bin"), file, 0), "Listing-lag hard link created");
        using (var grow = new FileStream(file, FileMode.Append)) grow.Write(new byte[5000]);
        long before = ListedSize(links, "g.bin"); var linked = Scan([links]);
        log.Add($"DIAG listing lag: hard link listed {before} of 5100 bytes before the scan");
        Check(linked.RetryCount == 0 && !linked.HasUnverified && linked.Root.LogicalBytes == 5100, "A hard link grown through its other name is measured without a needless round");

        string open = Dir("lag-open"), logFile = Path.Combine(open, "log.bin"); File.WriteAllBytes(logFile, new byte[20]);
        using (var extra = new FileStream(logFile + ":extra", FileMode.Create, FileAccess.Write)) extra.Write(new byte[10_000]);
        using (var held = new FileStream(logFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        {
            held.Write(new byte[7000]); held.Flush(); before = ListedSize(open, "log.bin"); var streams = Scan([open]);
            log.Add($"DIAG listing lag: open file listed {before} of 7020 bytes before the scan");
            Check(streams.RetryCount == 0 && !streams.HasUnverified && streams.Root.LogicalBytes == 17_020 && streams.Files.Single().ExtraStreams == 1,
                "An open file with an extra stream is compared by its main stream only");
        }
        string busy = Dir("lag-writer"), quiet = Path.Combine(busy, "quiet"); Directory.CreateDirectory(quiet); Data(quiet, "x.bin", 10);
        using var stop = new CancellationTokenSource(); using var started = new ManualResetEventSlim();
        var writer = Task.Run(async () =>
        {
            using var s = new FileStream(Path.Combine(busy, "log.txt"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
            try { while (true) { s.Write(new byte[64]); s.Flush(); started.Set(); await Task.Delay(50, stop.Token); } } catch (OperationCanceledException) { }
        });
        started.Wait(); Thread.Sleep(150); var written = Scan([busy]); stop.Cancel(); writer.Wait();
        Check(!written.NeedsRetry && written.CanUsePath(Path.Combine(quiet, "x.bin")) && written.Root.FileCount == 2, "A program that keeps a file open and writes to it does not make its folder unstable");

        string refused = Dir("lag-refused"); Data(refused, "a.bin", 10); Data(refused, "locked.bin", 500); var unopened = ScanWithLostOpen(refused, 2);
        Check(unopened.VerificationRounds == 2 && !unopened.NeedsRetry && unopened.Files.Single(f => f.Name == "locked.bin").Size == 500, "A file that cannot be opened is compared by its listed values");
    }
    static void EntryIdentity()
    {
        string root = Dir("entry-identity"); Data(root, "file.bin", 7);
        using var directory = NativeDirectory.OpenRoot(root);
        using var handle = directory.OpenFile("file.bin");
        var identity = NativeMetadata.Identity(handle);
        var entry = new NativeEntry("file.bin", 7, DateTime.MinValue, FileAttributes.Normal, identity.Id == 1 ? 2UL : 1UL);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var frameType = typeof(ScanRun).GetNestedType("Frame", BindingFlags.NonPublic)!;
        foreach (bool recover in new[] { false, true })
        {
            var run = recover ? new ScanRun(root, null, CancellationToken.None, 10, [], new ScanPolicy(NativeMetadata.Identity(directory.Handle)))
                : new ScanRun(root, null, CancellationToken.None, 10, []);
            using var cancellation = new CancellationTokenSource(); typeof(ScanRun).GetField("stop", flags)!.SetValue(run, cancellation);
            var measuredResult = (ScanResult)typeof(ScanRun).GetField("result", flags)!.GetValue(run)!;
            var frame = Activator.CreateInstance(frameType, flags, null, [new ScanNode(measuredResult.Root, null, directory, "")], null)!;
            bool threw = false;
            try { typeof(ScanRun).GetMethod("Entry", flags)!.Invoke(run, [null, frame, entry, long.MaxValue]); }
            catch (TargetInvocationException ex) when (ex.InnerException is ScopeChangedException) { threw = true; }
            finally { ((IDisposable)frameType.GetProperty("Entries", flags)!.GetValue(frame)!).Dispose(); }
            if (!recover) Check(threw, "Strict low-level identity mismatch remains fatal");
            else
            {
                var result = (ScanResult)typeof(ScanRun).GetField("result", flags)!.GetValue(run)!;
                var retained = ((ScanNode)frameType.GetProperty("Node", flags)!.GetValue(frame)!).Files;
                Check(!threw && result.NeedsRetry && !result.ScopeChanged, "Recovering file identity mismatch queues remeasurement instead of stopping root");
                Check(retained.Single().Unverified && result.UnverifiedPaths.Contains(Path.Combine(root,"file.bin")), "Changed file's listing observation is explicitly unverified");
            }
        }
    }
    // Gemini 1.30.3 (Opt-1): verify NTFS FileStreamInfo fast path and FileStandardInfo fallback agree across edge file/folder types.
    static void MetadataStreamsAndFallback()
    {
        string root = Dir("metadata-streams");
        Data(root, "empty.bin", 0);
        Data(root, "resident.bin", 50);
        Data(root, "cluster.bin", 4096);
        string sparse = Path.Combine(root, "sparse.bin");
        using (var fs = new FileStream(sparse, FileMode.Create, FileAccess.ReadWrite))
        {
            if (!DeviceIoControl(fs.SafeFileHandle, 0x000900C4, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            fs.SetLength(2 * 1024 * 1024);
        }
        string withAds = Path.Combine(root, "ads.bin");
        File.WriteAllBytes(withAds, new byte[500]);
        using (var s1 = new FileStream(withAds + ":extra", FileMode.Create, FileAccess.Write)) s1.Write(new byte[10_000]);
        using (var s2 = new FileStream(withAds + ":zero", FileMode.Create, FileAccess.Write)) { }
        string emptyDir = Path.Combine(root, "empty-dir"); Directory.CreateDirectory(emptyDir);
        string adsDir = Path.Combine(root, "ads-dir"); Directory.CreateDirectory(adsDir);
        using (var ds = new FileStream(adsDir + ":dir-extra", FileMode.Create, FileAccess.Write)) ds.Write(new byte[8192]);

        using var dir = NativeDirectory.OpenRoot(root);
        FileMetadata ReadFile(string name, bool streams) { using var h = dir.OpenFile(name); return NativeMetadata.Read(h, streams); }
        FileMetadata ReadDir(string name, bool streams) { using var d = dir.OpenDirectory(name, null); return NativeMetadata.Read(d.Handle, streams); }

        var emptyOn = ReadFile("empty.bin", true); var emptyOff = ReadFile("empty.bin", false);
        var resOn = ReadFile("resident.bin", true); var resOff = ReadFile("resident.bin", false);
        var cluOn = ReadFile("cluster.bin", true); var cluOff = ReadFile("cluster.bin", false);
        var spOn = ReadFile("sparse.bin", true); var spOff = ReadFile("sparse.bin", false);
        var adsOn = ReadFile("ads.bin", true); var adsOff = ReadFile("ads.bin", false);
        Check(emptyOn is { Size: 0, Allocated: 0, StreamsKnown: true } && emptyOff is { Size: 0, Allocated: 0, StreamsKnown: true }
            && resOn.Size == 50 && resOn.Allocated == resOff.Allocated && resOn.StreamsKnown
            && cluOn is { Size: 4096, Allocated: 4096, StreamsKnown: true } && cluOff is { Size: 4096, Allocated: 4096, StreamsKnown: true }
            && spOn is { Size: 2 * 1024 * 1024, Allocated: 0, StreamsKnown: true } && spOff is { Size: 2 * 1024 * 1024, Allocated: 0, StreamsKnown: true }
            && adsOn is { Size: 10_500, ExtraStreams: 2, ExtraStreamBytes: 10_000, StreamsKnown: true } && adsOff is { Size: 500, ExtraStreams: 0, StreamsKnown: true },
            "NativeMetadata.Read agrees between FileStreamInfo fast path and FileStandardInfo fallback across empty, resident, cluster, sparse and ADS files");

        var eDirOn = ReadDir("empty-dir", true); var eDirOff = ReadDir("empty-dir", false);
        var aDirOn = ReadDir("ads-dir", true); var aDirOff = ReadDir("ads-dir", false);
        Check(eDirOn is { Size: 0, Allocated: 0, ExtraStreams: 0, StreamsKnown: true }
            && eDirOff is { Size: 0, Allocated: 0, ExtraStreams: 0, StreamsKnown: true }
            && aDirOn is { Size: 8192, ExtraStreams: 1, ExtraStreamBytes: 8192, StreamsKnown: true } && aDirOn.Allocated >= 8192
            && aDirOff is { Size: 0, Allocated: 0, ExtraStreams: 0, StreamsKnown: true },
            "NativeMetadata.Read handles empty directories and directory alternate streams without FileStandardInfo overhead");
    }
    static void Growth()
    {
        string root = Dir("growth"); Data(root, "growing.bin", 20); bool done = false;
        var result = Scan([root], p => { if (!done && p.Current.Contains("Doğrulama: ")) { done = true; Data(root, "growing.bin", 16000); } });
        Check(result.RetryCount == 1 && result.Root.LogicalBytes == 16000 && result.Files[0].Size == 16000, "Existing file growth after measurement is detected and replaced");
    }
    static void RootClassification()
    {
        string root = Dir("root-classification"); Data(root,"old.bin",7);
        using var pin=NativeDirectory.OpenRoot(root);
        var run=new ScanRun(root,null,CancellationToken.None,10,[],new ScanPolicy(NativeMetadata.Identity(pin.Handle)));
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        typeof(ScanRun).GetField("anchor",flags)!.SetValue(run,pin);
        Directory.Move(root,root+"-old");Directory.CreateDirectory(root);Data(root,"new.bin",100);
        Exception? failure=null;
        try{typeof(ScanRun).GetMethod("VerifyAnchor",flags)!.Invoke(run,null);}
        catch(TargetInvocationException ex){failure=ex.InnerException;}
        Check(failure is RootScopeChangedException,"Real root replacement is classified separately from retryable descendant scope changes");
        using var current = NativeDirectory.OpenRoot(root);
        var wrong = NativeMetadata.Identity(current.Handle); wrong.Id ^= 1UL;
        var rejected = new ScanRun(root,null,CancellationToken.None,10,[],new ScanPolicy(wrong));
        var rejectedResult=rejected.Execute(1);
        var opened=(NativeDirectory)typeof(ScanRun).GetField("anchor",flags)!.GetValue(rejected)!;
        Check(rejectedResult.ScopeChanged && opened.Handle.IsClosed,"Root rejected before first enumeration releases its native handle immediately");
    }
    static void RankingAfterShrink()
    {
        string first = Dir("ranking-a"), second = Dir("ranking-b"); Data(first, "shrinks.bin", 9000); Data(second, "winner.bin", 8000); bool done = false;
        var result = Scan([first, second], p => { if (!done && p.Current.Contains("Doğrulama: " + first)) { done = true; Data(first, "shrinks.bin", 10); } }, limit: 1);
        Check(result.RetryCount == 1 && result.Root.LogicalBytes == 8010 && result.Root.FileCount == 2, "Only changed root is replaced in multi-root totals");
        Check(result.Files.Single().Name == "winner.bin", "Top-K recovers the healthy root's file when former winner shrinks");
        Check(result.VerificationHistory.Count(h => h.StartsWith(second + " ·")) == 1, "Healthy selected root is not needlessly rescanned");
    }
    static void Persistent()
    {
        string root = Dir("persistent"); Data(root, "original.bin", 30); int changes = 0;
        var watch = Stopwatch.StartNew();
        var result = Scan([root], p => { if (p.Current.Contains("Doğrulama: " + root)) Data(root, "change-" + (++changes) + ".bin", changes); });
        Check(changes == 3 && result.RetryCount == 2 && result.NeedsRetry && watch.Elapsed < TimeSpan.FromSeconds(15), "Persistent churn stops after exactly three bounded attempts");
        Check(result.Root.Measurement == MeasurementState.Previous && result.HasUnverified && result.Files.All(f => f.Unverified), "Unresolved observation is explicitly stale in folders and files");
        Check(!result.CanUsePath(result.Files[0].Path), "Unresolved observation cannot open stale paths");
    }
    static void CancelValidation()
    {
        string root = Dir("cancel-validation"); Data(root, "file.bin", 17); using var cts = new CancellationTokenSource();
        var result = Scan([root], p => { if (p.Current.Contains("Doğrulama: ")) cts.Cancel(); }, cts.Token);
        Check(result.Cancelled && !result.ScopeChanged && result.RetryCount == 0, "Cancel during validation stays a cancellation, never a scope error");
    }
    static void PersistentChild()
    {
        string root = Dir("persistent-child"), child = Path.Combine(root, "busy"); Directory.CreateDirectory(child);
        Data(root, "healthy-large.bin", 9000); Data(child, "initial.bin", 30); int changes = 0;
        var result = Scan([root], p => { if (p.Current.Contains("Doğrulama: " + root)) Data(child, "change-" + (++changes) + ".bin", changes); });
        Check(result.NeedsRetry && result.RetryCount == 2 && result.Root.Measurement == MeasurementState.Partial, "Unstable child keeps the aggregate explicitly partial after bounded retries");
        Check(result.CanUsePath(Path.Combine(root, "healthy-large.bin")) && !result.Files.Single(f => f.Name == "healthy-large.bin").Unverified, "Unstable child does not disable a validated sibling file");
        Check(!result.CanUsePath(Path.Combine(child, "initial.bin")) && result.Files.Where(f => f.Path.StartsWith(child + "\\")).All(f => f.Unverified), "Only the unstable branch's observed files remain stale and blocked");
    }
    static void CancelRetry()
    {
        string root = Dir("cancel-retry"); Data(root, "file.bin", 17); using var cts = new CancellationTokenSource(); bool changed = false;
        var result = Scan([root], p =>
        {
            if (!changed && p.Current.Contains("Doğrulama: ")) { changed = true; Data(root, "new.bin", 99); }
            if (p.Current.StartsWith("Değişen alanlar")) cts.Cancel();
        }, cts.Token);
        Check(result.Cancelled && result.RetryCount == 0 && result.HasUnverified, "Cancellation interrupts retry wait without silently accepting incomplete validation");
    }
    static void RootReplacement()
    {
        string root = Dir("root-race"), healthy = Dir("root-race-healthy"); Data(root, "old.bin", 17); Data(healthy, "healthy.bin", 29); bool swapped = false;
        var result = Scan([root, healthy], p =>
        {
            if (!swapped && p.Current.Contains("Doğrulama: " + root))
            { swapped = true; Directory.Move(root, root + "-old"); Directory.CreateDirectory(root); Data(root, "replacement-canary.bin", 50000); }
        });
        Check(result.ScopeChanged && !result.Files.Any(f => f.Name == "replacement-canary.bin"), "Replaced selected root is never adopted or traversed");
        Check(result.Files.Any(f => f.Name == "healthy.bin") && result.CanUsePath(Path.Combine(healthy, "healthy.bin")), "Independent healthy root still completes and remains actionable");
        Check(!result.CanUsePath(Path.Combine(root, "old.bin")), "Changed root paths stay blocked even with healthy roots present");
    }
    static void JunctionReplacement()
    {
        string root = Dir("junction"), child = Path.Combine(root, "child"), outside = Dir("junction-outside"); Directory.CreateDirectory(child); Data(child, "old.bin", 17); Data(outside, "outside-canary.bin", 60000); bool swapped = false;
        var result = Scan([root], p =>
        {
            if (!swapped && p.Current.Contains("Doğrulama: " + root))
            {
                swapped = true; Directory.Move(child, Path.Combine(root, "moved"));
                var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                start.ArgumentList.Add("-NoProfile"); start.ArgumentList.Add("-Command"); start.ArgumentList.Add("New-Item -ItemType Junction -Path '" + child.Replace("'", "''") + "' -Target '" + outside.Replace("'", "''") + "' | Out-Null");
                using var process = Process.Start(start)!; process.WaitForExit(); if (process.ExitCode != 0) throw new Exception(process.StandardError.ReadToEnd());
            }
        });
        Check(result.RetryCount == 1 && !result.Files.Any(f => f.Name == "outside-canary.bin"), "Retry never follows a replacement junction outside the selected scope");
        Check(result.Root.Children.Single(f => f.Path == child).Measurement == MeasurementState.Unknown, "Skipped junction appears as an unknown-size folder, not an empty folder");
        Check(result.Root.Children.Single(f => f.Path == child).LastObservedBytes == 17, "Unknown replacement retains the prior observed size without treating it as current");
        Check(result.CanUsePath(Path.Combine(root, "moved", "old.bin")) && !result.CanUsePath(child), "Only unverified junction path is blocked after successful restabilization");
    }
    // Gemini 1.30.3 (K2): case-sensitive siblings keep distinct Unknown rows and preserve LastObservedBytes on the skipped sibling.
    static void CaseSensitiveSiblings()
    {
        // Always-run engine check (independent of fsutil availability): UnknownChild matches with Ordinal and returns the target child.
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        string unitRoot = Dir("cs-unit");
        var run = new ScanRun(unitRoot, null, CancellationToken.None, 10, []);
        var parent = new FolderEntry(unitRoot, null);
        var upper = new FolderEntry(Path.Combine(unitRoot, "DATA"), parent) { LogicalBytes = 300 };
        parent.Children.Add(upper);
        var unknownChild = typeof(ScanRun).GetMethod("UnknownChild", flags)!;
        object? returned = unknownChild.Invoke(run, [parent, Path.Combine(unitRoot, "data")]);
        var lower = parent.Children.SingleOrDefault(c => c.Name == "data");
        Check(parent.Children.Count == 2 && lower is { Measurement: MeasurementState.Unknown }
            && ReferenceEquals(returned, lower) && ReferenceEquals(unknownChild.Invoke(run, [parent, Path.Combine(unitRoot, "data")]), lower),
            "UnknownChild uses Ordinal path comparison and returns the skipped sibling entry");

        static string Long(string p) => p.StartsWith(@"\\?\", StringComparison.Ordinal) ? p : @"\\?\" + p;
        static bool EnableCaseSensitive(string dir, out string msg)
        {
            var start = new ProcessStartInfo("fsutil.exe", $"file setCaseSensitiveInfo \"{dir}\" enable")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var process = Process.Start(start)!;
            msg = (process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd()).Trim();
            process.WaitForExit(20000);
            if (process.ExitCode != 0) return false;
            string probeLower = Long(Path.Combine(dir, ".cs-probe")), probeUpper = Long(Path.Combine(dir, ".cs-PROBE"));
            Directory.CreateDirectory(probeLower); Directory.CreateDirectory(probeUpper);
            bool enabled = Directory.EnumerateFileSystemEntries(Long(dir)).Count() == 2;
            if (Directory.Exists(probeLower)) Directory.Delete(probeLower);
            if (Directory.Exists(probeUpper)) Directory.Delete(probeUpper);
            return enabled;
        }
        foreach (var (variant, healthy, skipped) in new[] { ("cs-1", "data", "DATA"), ("cs-2", "DATA", "data") })
        {
            string root = Dir(variant);
            if (!EnableCaseSensitive(root, out string msg)) { log.Add("INFO CaseSensitiveSiblings: fsutil unavailable: " + msg); return; }
            string healthyDir = Long(Path.Combine(root, healthy));
            string skippedDir = Long(Path.Combine(root, skipped));
            Directory.CreateDirectory(healthyDir);
            File.WriteAllBytes(Path.Combine(healthyDir, "f.bin"), new byte[300]);
            Directory.CreateDirectory(skippedDir);
            File.SetAttributes(skippedDir, FileAttributes.Directory | FileAttributes.Offline);
            try
            {
                var result = Scan([root]);
                var skippedRow = result.Root.Children.SingleOrDefault(c => c.Name == skipped);
                var healthyRow = result.Root.Children.SingleOrDefault(c => c.Name == healthy);
                Check(skippedRow is { Measurement: MeasurementState.Unknown } && healthyRow is { LogicalBytes: 300 },
                    $"Case-sensitive sibling keeps skipped '{skipped}' row alongside healthy '{healthy}'");
            }
            finally { File.SetAttributes(skippedDir, FileAttributes.Directory); }
        }
        string refreshRoot = Dir("cs-refresh");
        if (!EnableCaseSensitive(refreshRoot, out string refreshMsg)) { log.Add("INFO CaseSensitiveSiblings refresh: fsutil unavailable: " + refreshMsg); return; }
        string upperDir = Long(Path.Combine(refreshRoot, "DATA"));
        string lowerDir = Long(Path.Combine(refreshRoot, "data"));
        string otherDir = Long(Path.Combine(refreshRoot, "zzz"));
        Directory.CreateDirectory(upperDir); File.WriteAllBytes(Path.Combine(upperDir, "a.bin"), new byte[300]);
        Directory.CreateDirectory(lowerDir); File.WriteAllBytes(Path.Combine(lowerDir, "b.bin"), new byte[500]);
        Directory.CreateDirectory(otherDir); File.WriteAllBytes(Path.Combine(otherDir, "c.bin"), new byte[100]);
        bool marked = false;
        try
        {
            var refreshed = Scan([refreshRoot], p =>
            {
                if (!marked && p.Current.Contains("Doğrulama: " + refreshRoot))
                { marked = true; File.SetAttributes(lowerDir, FileAttributes.Directory | FileAttributes.Offline); }
            });
            var skippedRow = refreshed.Root.Children.SingleOrDefault(c => c.Name == "data");
            var healthyRow = refreshed.Root.Children.SingleOrDefault(c => c.Name == "DATA");
            var otherRow = refreshed.Root.Children.SingleOrDefault(c => c.Name == "zzz");
            Check(refreshed.RetryCount >= 1 && skippedRow is { Measurement: MeasurementState.Unknown, LastObservedBytes: 500 }
                && healthyRow is { LogicalBytes: 300, LastObservedBytes: null } && otherRow is { LastObservedBytes: null },
                "Refresh preserves LastObservedBytes on the skipped case-sensitive sibling without corrupting neighbors");
        }
        finally { File.SetAttributes(lowerDir, FileAttributes.Directory); }
    }
    static void HardLinks()
    {
        string first = Dir("links-a"), second = Dir("links-b"); Data(first, "original.bin", 8192);
        Check(CreateHardLinkW(Path.Combine(second, "alias.bin"), Path.Combine(first, "original.bin"), 0), "Hard-link fixture created");
        bool changed = false;
        var result = Scan([first, second], p => { if (!changed && p.Current.Contains("Doğrulama: " + first)) { changed = true; Data(first, "extra.bin", 5000); } });
        var baseline = MultiScan.ScanConfigured([first, second], null, CancellationToken.None, 100, 4);
        Check(result.Root.LogicalBytes == baseline.Root.LogicalBytes && result.Root.AllocatedBytes == baseline.Root.AllocatedBytes && result.HardLinkAliases == baseline.HardLinkAliases, "Root replacement reconciles cross-root hard links without double allocation");
        Check(result.Root.Children.Sum(f => f.AllocatedBytes) == result.Root.AllocatedBytes, "Reconciled root physical totals equal sum of child roots");
        bool sawVerification = false;
        var singlePass = VerifiedScan.Scan([first, second], new Progress(p => { if (p.Phase == ScanPhase.Verification) sawVerification = true; }),
            CancellationToken.None, 100, 4, refreshIndexBudgetBytes: 1 << 20, verifyDirectories: false);
        Check(singlePass.VerificationSkipped && !sawVerification && singlePass.VerificationRounds == 0 && singlePass.VerifiedFolders == 0 && singlePass.RefreshIndex == null,
            "Multi-root single-pass scan skips verification phase and refresh index capture");
        Check(singlePass.Root.LogicalBytes == baseline.Root.LogicalBytes && singlePass.Root.AllocatedBytes == baseline.Root.AllocatedBytes && singlePass.HardLinkAliases == baseline.HardLinkAliases,
            "Multi-root single-pass scan preserves exact logical totals and cross-root hard-link deduplication");
    }
    static Action DenyListing(string path)
    {
        var directory = new DirectoryInfo(path); string original = FileSystemAclExtensions.GetAccessControl(directory).GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        var changed = FileSystemAclExtensions.GetAccessControl(directory);
        changed.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny));
        FileSystemAclExtensions.SetAccessControl(directory, changed);
        return () =>
        {
            var restored = new DirectorySecurity(); restored.SetSecurityDescriptorSddlForm(original, AccessControlSections.Access);
            FileSystemAclExtensions.SetAccessControl(directory, restored);
        };
    }
    static void DeniedRoot()
    {
        string root = Dir("denied"), healthy = Dir("denied-healthy"); Data(root, "private.bin", 1000); Data(healthy, "healthy.bin", 29);
        Action restore = DenyListing(root);
        try
        {
            var result = Scan([root, healthy]);
            Check(result.Root.Children.Single(f => f.Path == root).Measurement == MeasurementState.Unknown, "Unreadable root is represented as unknown size");
            Check(result.RetryCount == 0 && result.Files.Any(f => f.Name == "healthy.bin"), "Permanent access denial is not retried and does not stop other roots");
        }
        finally { restore(); }
        Check(Directory.GetFiles(root).Length == 1, "Denied root ACL restored without changing its data");
    }
    static void FallbackObservation()
    {
        string root = Dir("fallback"); Data(root, "large-observed.bin", 9000); bool changed = false; Action? restore = null;
        try
        {
            var result = Scan([root], p =>
            {
                if (!changed && p.Current.Contains("Doğrulama: ")) { changed = true; Data(root, "new.bin", 1); }
                if (restore == null && p.Current.StartsWith("Değişen alanlar")) restore = DenyListing(root);
            });
            Check(result.Files.Any(f => f.Name == "large-observed.bin") && result.Root.LogicalBytes >= 9000, "Failed replacement preserves an observed large file rather than publishing zero");
            Check(result.Root.Measurement == MeasurementState.Previous && !result.CanUsePath(Path.Combine(root, "large-observed.bin")), "Preserved observation is stale and nonactionable");
        }
        finally { restore?.Invoke(); }
    }
    static async Task Presentation()
    {
        var root = new FolderEntry("Seçilen klasörler (2)", null) { Measurement = MeasurementState.Partial };
        var bad = new FolderEntry(@"C:\bad", root) { Measurement = MeasurementState.Unknown };
        var good = new FolderEntry(@"C:\good", root) { LogicalBytes = 9000, AllocatedBytes = 12288, FileCount = 1 };
        root.Children.AddRange([bad, good]);
        var result = new ScanResult(root) { ScopeChanged = true }; result.RootPaths.Clear(); result.RootPaths.AddRange([bad.Path, good.Path]); result.UnverifiedPaths.Add(bad.Path);
        result.Files.Add(new(@"C:\good\large.bin", 9000, 12288, DateTime.MinValue, false, ""));
        using var model = new WorkspaceViewModel(new FakeService(new(result, []))); model.Roots.Add(@"C:\fake"); await model.ScanAsync();
        Check(RowValues.Text(bad, "Size") == "Boyut bilinmiyor" && RowValues.Text(bad, "Count") == "Bilinmiyor" && RowValues.AllocatedOf(bad) == null, "Unknown folder has no fake zero size/count/allocation");
        // Claude 1.21.1: since 1.20.2 unmeasured sizes stay last in both directions (DEGISIKLIKLER);
        // the scope warning band is what keeps the unknown folder visible. This Native check still
        // expected the pre-1.20.2 order because only Normal suites ran for 1.20.2–1.21.0.
        Check(ReferenceEquals(model.Rows[^1], bad) && ReferenceEquals(model.Rows[0], good) && model.ShowScopeNotice
            && model.ScopeNotice.Contains("1 doğrulanamayan konum"), "Unknown folder stays last while the scope warning reports it");
        using (var writer = new StringWriter())
        {
            ReportSnapshot.Capture(model).Write(writer);
            Check(writer.ToString().Contains("\"bad\";\"\";\"\";\"\";") && writer.ToString().Contains("Boyut bilinmiyor"), "CSV keeps unknown folder byte/count fields empty and states uncertainty");
        }
        await model.SetViewAsync(WorkspaceView.Files); model.SelectedRow = model.Rows[0];
        Check(model.CanUseSelection && model.Details.Path == @"C:\good\large.bin", "Healthy-root selection stays usable beside a changed root");
        Check(model.ShowScopeNotice && model.ScanActionLabel == "Yeni tam tarama" && model.ScanActionHint.Contains("yalnız doğrulama yapmaz"), "Unverified scope keeps its warning without disguising a full scan as verification");
        var safety = new ScanResult(new FolderEntry(@"C:\data", null)); safety.UnverifiedPaths.Add(@"C:\data");
        Check(!safety.CanUsePath(@"C:\data\x") && safety.CanUsePath(@"C:\data10\x"), "Unsafe path matching respects component boundaries");
        safety.UnverifiedPaths.Clear(); safety.UnverifiedPaths.Add(@"C:\");
        Check(!safety.CanUsePath(@"C:\any\file") && safety.CanUsePath(@"D:\any\file"), "Drive-root uncertainty blocks only that drive");
        var stale = new ScanResult(new FolderEntry(@"C:\stale", null) { Measurement = MeasurementState.Previous, LogicalBytes = 9000 }) { NeedsRetry = true, RetryCount = 2 };
        stale.UnverifiedPaths.Add(stale.Root.Path); stale.Files.Add(new(@"C:\stale\large.bin", 9000, 12288, DateTime.MinValue, false, "", Unverified: true));
        using var staleModel = new WorkspaceViewModel(new FakeService(new(stale, []))); staleModel.Roots.Add(stale.Root.Path); await staleModel.ScanAsync(); await staleModel.SetViewAsync(WorkspaceView.Files); staleModel.SelectedRow = staleModel.Rows[0];
        Check(!staleModel.CanUseSelection && staleModel.Details.Sections[0].Caution && staleModel.Status.Contains("Kararlı ölçüm alınamadı"), "Stale file has visible caution and disabled actions");
        Check(RowValues.Text(stale.Root, "Size").Contains("son ölçüm") && RowValues.Text(stale.Files[0], "Size").Contains("doğrulanamadı"), "Folder/file rows distinguish previous observations");
        using var staleWriter = new StringWriter(); ReportSnapshot.Capture(staleModel).Write(staleWriter);
        Check(staleWriter.ToString().Contains("Doğrulanamadı") && staleWriter.ToString().Contains("Yeniden ölçüm sayısı"), "CSV retains stale state and revalidation metadata");
    }
    static void LostChildAccess()
    {
        string root = Dir("lost-access"), child = Path.Combine(root, "child"); Directory.CreateDirectory(child); Data(child, "observed.bin", 9000);
        Action? restore = null;
        try
        {
            var result = Scan([root], p => { if (restore == null && p.Current.Contains("Doğrulama: " + root)) restore = DenyListing(child); });
            log.Add($"DIAG lost-child: retry={result.RetryCount}; state={result.Root.Measurement}; files={result.Files.Count}; unsafe={result.UnverifiedPaths.Count}; child={result.Root.Children.Single().Measurement}; previous={result.Root.Children.Single().LastObservedBytes}; issues={string.Join(" | ",result.Issues.Select(i=>i.Reason))}");
            Check(result.RetryCount == 0 && result.HasUnverified, "Permanent child access loss is explicit without pointless retries");
            Check(result.Files.Single().Unverified && result.Root.Children.Single().Measurement == MeasurementState.Previous, "Observed descendants of an unverifiable folder are labelled stale, not measured-current");
            Check(!result.CanUsePath(result.Files.Single().Path), "Validation-time child access loss blocks descendant path actions");
        }
        finally { restore?.Invoke(); }
    }
    static void MissingRoot()
    {
        string root = Path.Combine(fixtures, "missing"), good = Dir("missing-healthy"); Data(good, "healthy.bin", 70);
        var result = Scan([root, good]);
        Check(result.Files.Any(f => f.Name == "healthy.bin") && result.Root.Children.Single(f => f.Path == root).Measurement == MeasurementState.Unknown, "Root disappearing before start is shown as unknown while other roots complete");
        Check(!result.CanUsePath(root) && result.CanUsePath(Path.Combine(good, "healthy.bin")), "Missing root does not disable the healthy root's paths");
    }
    static void Performance()
    {
        string root = Dir("bench");
        for (int d = 0; d < 240; d++) { string child = Path.Combine(root, "d" + d); Directory.CreateDirectory(child); for (int f = 0; f < 50; f++) Data(child, f + ".bin", f + 1); }
        var watch = Stopwatch.StartNew(); var strict = MultiScan.ScanConfigured([root], null, CancellationToken.None, 100, 4); long strictMs = watch.ElapsedMilliseconds;
        watch.Restart(); var verified = Scan([root], limit: 100); long verifiedMs = watch.ElapsedMilliseconds;
        Check(verified.Root.FileCount == 12000 && verified.Root.LogicalBytes == strict.Root.LogicalBytes && verified.Root.AllocatedBytes == strict.Root.AllocatedBytes && verified.RetryCount == 0, "12k-file validation preserves totals without spurious retry");
        log.Add($"MEASURE warm sequential 12k files: strict_ms={strictMs}; verified_ms={verifiedMs}; retained=100; not a cold-disk benchmark");
    }
    sealed class FakeService(ScanOutcome outcome) : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> roots) => roots.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token) => Task.FromResult(outcome);
    }
    sealed class Progress(Action<ScanProgress> action) : IProgress<ScanProgress> { public void Report(ScanProgress value) => action(value); }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateHardLinkW(string name, string existing, nint security);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle device, uint code, IntPtr inBuf, int inSize, IntPtr outBuf, int outSize, out int returned, IntPtr overlapped);
}
