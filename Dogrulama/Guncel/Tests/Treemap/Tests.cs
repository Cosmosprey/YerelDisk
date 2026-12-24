using System.Diagnostics;
using System.Globalization;
using YerelDisk;
using YerelDisk.Presentation;

// Gemini 1.32.0: pure math, bounds, non-overlap, honesty and bounded-scale checks for the squarified treemap.
internal static class TreemapTests
{
    static readonly List<string> log = [];
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }

    static int Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        try
        {
            Run().GetAwaiter().GetResult();
            log.Add($"ALL CHECKS PASSED ({log.Count})");
            File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); return 0;
        }
        catch (Exception ex) { log.Add("FAIL " + ex); File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(ex); return 1; }
    }

    static DistributionSegment Seg(string name, long bytes, DistributionGroup group = DistributionGroup.Folder)
        => new(name, bytes, null, "", group, group == DistributionGroup.Folder ? new FolderEntry(@"C:\root\" + name, null) { LogicalBytes = bytes } : null, group == DistributionGroup.Folder);

    static bool GeometryValid(IReadOnlyList<TreemapTile> tiles, double width, double height, out double maxRelError)
    {
        maxRelError = 0;
        double sumArea = 0;
        decimal sumBytes = 0;
        foreach (var t in tiles) sumBytes += t.Segment.Bytes;
        for (int i = 0; i < tiles.Count; i++)
        {
            var r = tiles[i].Rect;
            if (!double.IsFinite(r.X) || !double.IsFinite(r.Y) || !double.IsFinite(r.Width) || !double.IsFinite(r.Height)) return false;
            if (r.X < -1e-6 || r.Y < -1e-6 || r.Width < 0 || r.Height < 0) return false;
            if (r.X + r.Width > width + 1e-4 || r.Y + r.Height > height + 1e-4) return false;
            sumArea += r.Area;
            double expectedShare = (double)(tiles[i].Segment.Bytes / sumBytes);
            double actualShare = r.Area / (width * height);
            maxRelError = Math.Max(maxRelError, Math.Abs(actualShare - expectedShare));
            for (int j = i + 1; j < tiles.Count; j++)
            {
                var o = tiles[j].Rect;
                double ox = Math.Min(r.X + r.Width, o.X + o.Width) - Math.Max(r.X, o.X);
                double oy = Math.Min(r.Y + r.Height, o.Y + o.Height) - Math.Max(r.Y, o.Y);
                if (ox > 1e-4 && oy > 1e-4) return false;
            }
        }
        return Math.Abs(sumArea - width * height) <= Math.Max(1.0, width * height * 1e-4);
    }

    static async Task Run()
    {
        // 1. Degenerate inputs
        Check(TreemapLayout.Arrange([], 800, 600).Count == 0
            && TreemapLayout.Arrange([Seg("a", 100)], 0, 600).Count == 0
            && TreemapLayout.Arrange([Seg("a", 100)], 800, -1).Count == 0
            && TreemapLayout.Arrange([Seg("a", 100)], double.NaN, 600).Count == 0
            && TreemapLayout.Arrange([Seg("a", 100)], double.PositiveInfinity, 600).Count == 0
            && TreemapLayout.Arrange([Seg("zero", 0)], 800, 600).Count == 0,
            "Invalid dimensions and non-positive items produce an empty layout safely");

        // 2. Single segment fills exact bounds
        var single = TreemapLayout.Arrange([Seg("only", 500)], 640, 480);
        Check(single.Count == 1 && single[0].Rect == new TreemapRect(0, 0, 640, 480) && single[0].ColorIndex == 0,
            "Single segment fills the entire container with folder color index 0");

        // 3. Squarification quality on 4 equal tiles in a square
        var four = TreemapLayout.Arrange([Seg("a", 100), Seg("b", 100), Seg("c", 100), Seg("d", 100)], 400, 400);
        Check(four.Count == 4 && GeometryValid(four, 400, 400, out double fourErr) && fourErr < 1e-4
            && four.All(t => Math.Abs(t.Rect.Width - 200) < 1e-4 && Math.Abs(t.Rect.Height - 200) < 1e-4),
            "Four equal items in a square produce a 2x2 grid of squares instead of thin strips");

        // 4. Multiple aspect ratios: wide, tall, square with skewed weights
        var skewed = new[] { Seg("big", 6000), Seg("med1", 2000), Seg("med2", 1200), Seg("small1", 400), Seg("small2", 250), Seg("tiny", 100), Seg("direct", 50, DistributionGroup.Direct) };
        foreach (var (w, h) in new[] { (1200d, 600d), (500d, 900d), (700d, 700d) })
        {
            var laid = TreemapLayout.Arrange(skewed, w, h);
            Check(laid.Count == skewed.Length && GeometryValid(laid, w, h, out double err) && err < 1e-3,
                $"Squarified layout conserves area without overlap or overflow on {w}x{h}");
        }

        // 5. Extreme size ratios stay finite and inside bounds
        var extreme = TreemapLayout.Arrange([Seg("huge", 1_000_000_000_000_000L), Seg("byte", 1L), Seg("two", 2L)], 800, 400);
        Check(extreme.Count == 3 && GeometryValid(extreme, 800, 400, out _),
            "Extreme size ratios stay finite, non-negative, and inside container bounds");

        // 6. Color index rules for folders vs summary groups
        var mixed = TreemapLayout.Arrange([
            Seg("f1", 700), Seg("f2", 600), Seg("f3", 500), Seg("f4", 400), Seg("f5", 300), Seg("f6", 200), Seg("f7", 150),
            Seg("direct", 100, DistributionGroup.Direct), Seg("rem", 80, DistributionGroup.Remaining), Seg("out", 50, DistributionGroup.FilteredOut)
        ], 900, 600);
        Check(mixed.Single(t => t.Segment.Title == "f7").ColorIndex == 0
            && mixed.Single(t => t.Segment.Group == DistributionGroup.Direct).ColorIndex == -1
            && mixed.Single(t => t.Segment.Group == DistributionGroup.Remaining).ColorIndex == -2
            && mixed.Single(t => t.Segment.Group == DistributionGroup.FilteredOut).ColorIndex == -3,
            "Folder tiles cycle palette indices while Direct, Remaining and FilteredOut keep distinct neutral tones");

        // 7. TreemapModel.Create honesty: unknown, zero, excluded, direct, filtered, previous/unverified CanEnter
        var root = new FolderEntry(@"C:\root", null) { LogicalBytes = 1000, AllocatedBytes = 1000, FileCount = 10, ExcludedSubtrees = 2 };
        var a = new FolderEntry(@"C:\root\alpha", root) { LogicalBytes = 500, Measurement = MeasurementState.Measured };
        var b = new FolderEntry(@"C:\root\beta", root) { LogicalBytes = 200, Measurement = MeasurementState.Previous };
        var unk = new FolderEntry(@"C:\root\unknown", root) { LogicalBytes = 50, Measurement = MeasurementState.Unknown };
        var zero = new FolderEntry(@"C:\root\empty", root) { LogicalBytes = 0, Measurement = MeasurementState.Measured };
        root.Children.AddRange([a, b, unk, zero]);
        var scan = new ScanResult(root) { Folders = 5, ExcludedPaths = [@"C:\root\skip1", @"C:\root\skip2"] };

        var fullMap = TreemapModel.Create(scan, root, [a, b, unk, zero], false, CancellationToken.None);
        Check(fullMap.Segments.Count == 3
            && fullMap.Segments.Any(s => ReferenceEquals(s.Folder, a) && s.CanEnter)
            && fullMap.Segments.Any(s => ReferenceEquals(s.Folder, b) && !s.CanEnter)
            && fullMap.Segments.Any(s => s.Group == DistributionGroup.Direct && s.Bytes == 250)
            && !fullMap.Segments.Any(s => ReferenceEquals(s.Folder, unk) || ReferenceEquals(s.Folder, zero)),
            "TreemapModel excludes unknown/zero folders, marks Previous non-navigable, and isolates Direct files");
        Check(fullMap.Notice.Contains("1 klasörün boyutu bilinmiyor") && fullMap.Notice.Contains("1 klasör 0 bayt")
            && fullMap.Notice.Contains("2 yol hariç tutuldu") && fullMap.Notice.Contains("Bilinmeyen klasörlerden kalan"),
            "TreemapModel notice discloses unknown, zero, excluded and residual unknown bytes");

        var filteredMap = TreemapModel.Create(scan, root, [a], true, CancellationToken.None);
        Check(filteredMap.Segments.Any(s => s.Group == DistributionGroup.FilteredOut && s.Bytes == 200)
            && filteredMap.Segments.Single(s => ReferenceEquals(s.Folder, a)).Share is { } aShare && Math.Abs(aShare - 0.5) < 1e-6,
            "Filtered treemap keeps FilteredOut group and preserves the folder total as the share base");

        // 8. Unknown root & inconsistent totals
        var unkRoot = new FolderEntry(@"C:\unk", null) { Measurement = MeasurementState.Unknown };
        var unkMap = TreemapModel.Create(new ScanResult(unkRoot), unkRoot, [], false, CancellationToken.None);
        Check(unkMap.Segments.Count == 0 && unkMap.Caption.Contains("bilinmiyor") && unkMap.Notice.Contains("pozitif boyut yok"),
            "Unknown root produces no tiles and explains why shares are hidden");

        var badRoot = new FolderEntry(@"C:\bad", null) { LogicalBytes = 100 };
        var badChild = new FolderEntry(@"C:\bad\big", badRoot) { LogicalBytes = 200 };
        badRoot.Children.Add(badChild);
        var badMap = TreemapModel.Create(new ScanResult(badRoot), badRoot, [badChild], false, CancellationToken.None);
        Check(badMap.Notice.Contains("tutarsızlık") && badMap.Segments.All(s => s.Share == null && s.Group != DistributionGroup.Direct),
            "Inconsistent child totals suppress misleading shares and direct-file subtraction");

        // 9. Bounded 48-folder cap + 100,000 synthetic folder performance/memory check
        var bigRoot = new FolderEntry(@"C:\many", null);
        var manyVisible = new List<object>(100_000);
        for (int i = 1; i <= 100_000; i++)
        {
            var child = new FolderEntry($@"C:\many\f{i:D6}", bigRoot) { LogicalBytes = i };
            bigRoot.Children.Add(child);
            manyVisible.Add(child);
            bigRoot.LogicalBytes += i;
        }
        var watch = Stopwatch.StartNew();
        var bigMap = TreemapModel.Create(new ScanResult(bigRoot), bigRoot, manyVisible, false, CancellationToken.None);
        var bigTiles = TreemapLayout.Arrange(bigMap.Segments, 1280, 720);
        watch.Stop();
        Check(bigMap.Segments.Count(s => s.Group == DistributionGroup.Folder) == TreemapModel.FolderLimit
            && bigMap.Segments.Any(s => s.Group == DistributionGroup.Remaining && s.Title.Contains("99.952"))
            && GeometryValid(bigTiles, 1280, 720, out double bigErr) && bigErr < 1e-3,
            $"100,000 folders cap cleanly at {TreemapModel.FolderLimit} folder tiles + Remaining group ({watch.ElapsedMilliseconds} ms)");

        // 10. WorkspaceViewModel integration + CSV export
        using var model = new WorkspaceViewModel(new FakeService(new(scan, [])));
        model.Roots.Add(root.Path);
        await model.ScanAsync();
        Check(model.ShowTable && !model.IsTreemap && !model.IsDistribution, "Initial folder presentation is Table");
        await model.SetFolderPresentationAsync(FolderPresentation.Treemap);
        Check(model.IsTreemap && !model.ShowTable && !model.IsDistribution && !model.ShowMetrics && model.Treemap.Segments.Count == 3,
            "Switching to Treemap builds TreemapModel and hides table and summary metrics");
        var alphaSeg = model.Treemap.Segments.Single(s => ReferenceEquals(s.Folder, a));
        model.SelectTreemapSegment(alphaSeg);
        Check(ReferenceEquals(model.SelectedRow, a), "Selecting a treemap folder tile updates SelectedRow");
        var report = ReportSnapshot.Capture(model);
        Check(report.Metadata.Any(r => r[0] == "Görsel sunum" && r[1] == "Kutu haritası") && report.Items.Length == 4,
            "CSV export in Treemap mode records visual presentation and exports all filtered folder rows");
        await model.SetFolderPresentationAsync(FolderPresentation.Distribution);
        Check(model.IsDistribution && !model.IsTreemap && model.Distribution.Segments.Count == 3,
            "Switching from Treemap to Distribution builds Distribution cleanly");
        await model.SetFolderPresentationAsync(FolderPresentation.Table);
        Check(model.ShowTable && !model.IsVisualPresentation && model.ShowMetrics,
            "Switching back to Table restores table and metrics");

        // 11. Audit fixes: single-pass verification-skipped honesty across Treemap, Distribution, and RefreshIndex
        var spRoot = new FolderEntry(@"C:\sp", null) { LogicalBytes = 1000, Measurement = MeasurementState.Measured, ObservedId = 1 };
        var spChild = new FolderEntry(@"C:\sp\sub", spRoot) { LogicalBytes = 600, Measurement = MeasurementState.Measured, ObservedId = 2 };
        spRoot.Children.Add(spChild);
        var spScan = new ScanResult(spRoot) { VerificationSkipped = true, Folders = 2 };
        var spTreemap = TreemapModel.Create(spScan, spRoot, [spChild], false, CancellationToken.None);
        var spDist = SpaceDistribution.Create(spScan, spRoot, [spChild], false, CancellationToken.None);
        Check(spTreemap.Notice.Contains("doğrulanmış sayılmaz") && spDist.Notice.Contains("doğrulanmış sayılmaz"),
            "Single-pass scans disclose unverified freshness in both Treemap and SpaceDistribution notices");
        var spIdx = RefreshIndex.Capture([spScan], [new RefreshRoot(spRoot.Path, 1, 1, Guid.NewGuid())], [], 1 << 20);
        Check(spIdx?.State == RefreshIndexState.IncompleteScan,
            "RefreshIndex.Capture rejects single-pass unverified scan as IncompleteScan");
    }

    sealed class FakeService(ScanOutcome outcome) : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> paths) => paths.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token) => Task.FromResult(outcome);
    }
}
