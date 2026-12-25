using System.Globalization;
using System.Reflection;
using System.Text;
using YerelDisk;
using YerelDisk.Presentation;

internal static class ApplicationTests
{
    static readonly List<string> log = [];
    static void Check(bool condition, string name) { if (!condition) throw new Exception(name); log.Add("PASS " + name); }
    static void Throws<T>(Action action, string name) where T : Exception
    {
        try { action(); } catch (T) { Check(true, name); return; }
        throw new Exception(name);
    }
    static async Task<int> Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        try
        {
            Boundaries();
            DriveLetters(output);
            await Workflow();
            await UserFlow();
            await Lifetime();
            await Separators(output);
            await Native(output);
            // Claude 1.30.2 (CA5392): native libraries are loaded from System32 only.
            Check(typeof(DiskScanner).Assembly.GetCustomAttribute<System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute>()?.Paths == System.Runtime.InteropServices.DllImportSearchPath.System32
                && typeof(WorkspaceViewModel).Assembly.GetCustomAttribute<System.Runtime.InteropServices.DefaultDllImportSearchPathsAttribute>()?.Paths == System.Runtime.InteropServices.DllImportSearchPath.System32,
                "Core and Application load native libraries from System32 only");
            log.Add($"ALL CHECKS PASSED ({log.Count})");
            File.WriteAllLines(Path.Combine(output, "results.txt"), log);
            Console.WriteLine(log[^1]); return 0;
        }
        catch (Exception ex) { log.Add("FAIL " + ex); File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(ex); return 1; }
    }
    static void Boundaries()
    {
        foreach (Assembly assembly in new[] { typeof(DiskScanner).Assembly, typeof(WorkspaceViewModel).Assembly })
        {
            string[] names = assembly.GetReferencedAssemblies().Select(a => a.Name ?? "").ToArray();
            Check(!names.Any(n => n is "PresentationFramework" or "PresentationCore" or "System.Windows.Forms" or "WindowsBase"), assembly.GetName().Name + " has no desktop UI dependency");
            Check(!names.Any(n => n.StartsWith("System.Net", StringComparison.Ordinal)), assembly.GetName().Name + " has no direct network dependency");
        }
        Check(typeof(DiskScanner).Assembly != typeof(WorkspaceViewModel).Assembly, "Engine and application state compile independently");
        Check(typeof(DiskScanner).Assembly.GetType("YerelDisk.PresentationText") == null && typeof(DiskScanner).Assembly.GetType("YerelDisk.ReviewText") == null, "Core does not contain formatting reporting or Explorer preparation");
        string[] roots = [@"C:\first"];
        var request = new ScanRequest(roots, 4, 100000); roots[0] = @"C:\changed";
        Check(request.Roots[0] == @"C:\first" && request.Workers == 4 && request.FileLimit == 100000, "Scan request snapshots mutable caller input");
        Throws<ArgumentOutOfRangeException>(() => new ScanRequest([@"C:\x"], 17, 1), "Worker count rejects invalid requests");
        Throws<ArgumentOutOfRangeException>(() => new ScanRequest([@"C:\x"], 1, 0), "File limit rejects invalid requests");
        Throws<ArgumentException>(() => new ScanRequest([], 1, 1), "Empty root request rejected");
        // Gemini 1.30.3 (K7): binary unit promotion prevents 1.024,00 KiB / MiB rounding artifacts.
        Check(PresentationText.Size(1_048_570) == "1.023,99 KiB" && PresentationText.Size(1_048_571) == "1,00 MiB"
            && PresentationText.Size(1_048_575) == "1,00 MiB" && PresentationText.Size(1_073_741_823) == "1,00 GiB"
            && PresentationText.Size(1023) == "1.023 B", "Size formatting promotes rounding boundaries to the next binary unit");
    }
    static ScanOutcome Example(bool scopeChanged = false)
    {
        var root = new FolderEntry(@"C:\demo", null) { LogicalBytes = 111, AllocatedBytes = 4096, FileCount = 3, OwnStreams = 2, OwnStreamBytes = 73 };
        var child = new FolderEntry(@"C:\demo\reports", root) { LogicalBytes = 111, FileCount = 3 };
        root.Children.Add(child);
        var result = new ScanResult(root) { Workers = 4, ScopeChanged = scopeChanged };
        result.Files.AddRange([
            new(@"C:\demo\small.bin", 2, null, DateTime.MinValue, false, "Örnek"),
            new(@"C:\demo\big.bin", 100, 4096, DateTime.MinValue, false, "Örnek"),
            new(@"C:\demo\=formula.bin", 9, 4096, DateTime.MinValue, false, "Örnek")]);
        var candidates = new List<ReviewCandidate>
        {
            new(@"C:\demo\Package Cache", 100000000, 100000000, 8, "Kurulum verileri", "Bilinen konum", "PACKAGE-CACHE", "Bilinen konum.", "Elle silmeyin.", false, ReviewKind.Protected),
            new(@"C:\demo\.gradle\caches", 20000000, 20000000, 4, "Önbellek", "Bilinen konum", "GRADLE-CACHES", "Bilinen konum.", "Kullanımı doğrulayın.", false, ReviewKind.Cache)
        };
        return new(result, candidates);
    }
    static async Task Workflow()
    {
        var outcome = Example(); var fake = new FakeService { Handler = (_, _) => Task.FromResult(outcome) };
        using var model = new WorkspaceViewModel(fake); model.Roots.Add(@"C:\demo");
        await model.ScanAsync();
        Check(model.Scan == outcome.Scan && model.Rows.Count == 1 && model.AppliedQuery?.View == WorkspaceView.Folders, "Completed scan produces an applied folder view without a window");
        using (var writer = new StringWriter())
        {
            model.FullFolderPath = true; // Intent changes before the list has been refreshed.
            ReportSnapshot.Capture(model).Write(writer);
            Check(writer.ToString().Contains("Klasör adı") && !writer.ToString().Contains("Tam yol"), "CSV records applied folder policy rather than a pending setting");
            Check(writer.ToString().Contains("kendi ek akışları") && writer.ToString().Contains("73"), "Folder CSV includes its own alternate streams");
        }
        await model.SetViewAsync(WorkspaceView.Files);
        Check(((FileEntry)model.Rows[0]).Size == 100 && ((FileEntry)model.Rows[^1]).Size == 2, "File sizes sorted numerically");
        model.SelectedRow = model.Rows[1]; object selected = model.SelectedRow;
        await model.SortAsync("Name");
        Check(ReferenceEquals(model.SelectedRow, selected), "Sorting preserves the selected data object");
        model.Search = "small"; Task stale = model.RefreshAsync(true);
        model.Search = "big"; Task latest = model.RefreshAsync(); await Task.WhenAll(stale, latest);
        Check(model.Rows.Count == 1 && ((FileEntry)model.Rows[0]).Name == "big.bin" && model.AppliedSearch == "big", "Latest query wins over a delayed older search");
        Check(model.SelectedRow == null && !model.CanUseSelection, "Filtering a selection away disables path actions");
        model.Search = ""; await model.RefreshAsync();
        var snapshot = ReportSnapshot.Capture(model);
        await model.SetViewAsync(WorkspaceView.Review); model.ReviewMinimum = 0; await model.RefreshAsync();
        using (var writer = new StringWriter()) { snapshot.Write(writer); Check(writer.ToString().Contains("big.bin") && writer.ToString().Contains("\"'=formula.bin\"") && !writer.ToString().Contains("GRADLE-CACHES"), "Report snapshot survives later navigation and protects formulas"); }
        model.ReviewKindFilter = 3; // Again, this intent is not yet applied.
        using (var writer = new StringWriter()) { ReportSnapshot.Capture(model).Write(writer); Check(writer.ToString().Contains("Tüm türler") && writer.ToString().Contains("GRADLE-CACHES"), "Review CSV metadata and rows use the same applied filter"); }
        await model.RefreshAsync();
        Check(model.Rows.Count == 1 && ((ReviewCandidate)model.Rows[0]).Kind == ReviewKind.Protected, "Explicit protected kind survives the new query layer");
        model.SelectedRow = model.Rows[0];
        Check(model.FullDetails.Contains("Neyi bilmiyoruz?") && model.FullDetails.Contains("Elle silmeyin"), "Shared review explanation preserves risk and uncertainty");
        Check(model.SortDescription.Contains("Boyut") && !model.SortDescription.Contains("Size"), "Report sort labels are user-facing Turkish");
        fake.Handler = (_, _) => Task.FromResult(Example(true));
        await model.ScanAsync();
        Check(model.Rows.Count == 0 && !model.CanUseSelection && model.Status.Contains("Kapsam değişti"), "Scope change hides review rows and blocks path actions");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Throws<OperationCanceledException>(() => ResultQuery.Execute(outcome.Scan, outcome.Candidates, new(WorkspaceView.Files, null, "", false, 0, 0, "Size", true), cancelled.Token), "Already-cancelled query does not enumerate results");
        Check(outcome.Scan.Files[0].Name == "small.bin", "Sorting never mutates engine result order");
    }
    static async Task UserFlow()
    {
        var outcome = Example();
        var fake = new FakeService { Handler = (_, _) => Task.FromResult(outcome) };
        using var model = new WorkspaceViewModel(fake); model.Roots.Add(@"C:\demo"); await model.ScanAsync();
        model.Search = "reports"; await model.RefreshAsync(); model.SelectedRow = model.Rows[0];
        var savedFolder = model.SelectedRow; await model.SortAsync("Name");
        await model.SetViewAsync(WorkspaceView.Files);
        Check(model.Search == "" && model.RowCount == 3, "File view starts with its own search rather than inheriting the folder filter");
        model.Search = "big"; await model.RefreshAsync(); model.SelectedRow = model.Rows[0]; var savedFile = model.SelectedRow;
        await model.SortAsync("Name");
        await model.SetViewAsync(WorkspaceView.Review);
        Check(model.Search == "" && model.RowCount == 2, "Review view does not inherit the file search");
        model.SelectedRow = model.Rows.OfType<ReviewCandidate>().Single(c => c.Kind == ReviewKind.Protected);
        var candidate = (ReviewCandidate)model.SelectedRow;
        var details = model.Details;
        Check(details.Sections[0].Caution && details.Sections[0].Text == ReviewText.Explain(candidate).Consequence, "First candidate section preserves the complete shared consequence text");
        Check(details.Sections.Any(s => s.Text == ReviewText.Explain(candidate).Purpose) && details.Sections.Any(s => s.Text == ReviewText.Explain(candidate).Unknown), "Structured details preserve purpose and uncertainty");
        Check(ReferenceEquals(details, model.Details), "Repeated detail reads reuse one selection model");
        model.Feedback = "Tutacağım";
        Check(!ReferenceEquals(details, model.Details) && model.FullDetails.Contains("Tutacağım"), "Session feedback refreshes the full copyable explanation");
        await model.SetViewAsync(WorkspaceView.Files);
        Check(model.Search == "big" && model.SortKey == "Name" && ReferenceEquals(model.SelectedRow, savedFile), "Returning to file view restores its filter sort and selected record");
        await model.SetViewAsync(WorkspaceView.Folders);
        Check(model.Search == "reports" && ReferenceEquals(model.SelectedRow, savedFolder), "Returning to folders restores its independent filter and selection");
        await model.EnterAsync((FolderEntry)savedFolder!);
        Check(model.Search == "" && model.CanGoUp && model.FolderPath.EndsWith("reports"), "Entering a folder clears the parent-name filter");
        await model.GoUpAsync(); Check(model.Search == "" && model.RowCount == 1, "Going up restores unfiltered children");
        Check(model.SelectedRow is FolderEntry { Name: "reports" }, "Going up selects the folder that was left");
        string previousPath = model.FolderPath;
        await model.EnterAsync(new FolderEntry(@"C:\outside", null));
        Check(model.FolderPath == previousPath, "An unrelated folder cannot be entered through stale input");
        await model.SetViewAsync(WorkspaceView.Files);
        await model.EnterAsync(outcome.Scan.Root.Children[0]);
        Check(model.View == WorkspaceView.Files, "File view does not perform folder navigation");
        model.Search = ""; Task pending = model.RefreshAsync(true);
        Check(!model.CanUseSelection && !model.CanExport, "Selection and export actions wait for the current view query");
        await pending;
        Task navReview = model.SetViewAsync(WorkspaceView.Review), navFolders = model.SetViewAsync(WorkspaceView.Folders), navFiles = model.SetViewAsync(WorkspaceView.Files);
        await Task.WhenAll(navReview, navFolders, navFiles);
        Check(model.View == WorkspaceView.Files && model.Rows.All(r => r is FileEntry), "Rapid page switches cannot publish rows from the previous page");
        fake.Handler = (_, _) => Task.FromResult(Example()); await model.ScanAsync();
        await model.SetViewAsync(WorkspaceView.Folders);
        Check(model.Search == "" && model.SelectedRow == null, "New scan discards old per-page search and object selections");
        var incomplete = Example(); incomplete.Scan.Cancelled = true; incomplete.Scan.UnknownAllocation = 1;
        fake.Handler = (_, _) => Task.FromResult(incomplete); await model.ScanAsync();
        Check(model.ShowScopeNotice && model.ScopeNotice.Contains("kısmi") && model.ScopeNotice.Contains("eksik"), "Partial and unknown measurements have an explicit scope notice");
        await model.SetViewAsync(WorkspaceView.Settings);
        Check(!model.ShowMetrics && !model.ShowScopeNotice, "Settings leave room for configuration rather than scan cards");
        var linked = new FileEntry(@"C:\demo\disk.vhdx", 50, null, DateTime.MinValue, true, "Sanal disk: kişisel veri içerebilir.", 2, 20);
        var fileDetails = SelectionDetails.Create(outcome.Scan, linked, false, "", model.ScopeText);
        Check(fileDetails.Sections[0].Caution && fileDetails.PlainText.Contains("kişisel veri") && fileDetails.PlainText.Contains("Hard link"), "File hints and shared-storage risk both survive structured rendering");
        Check(fileDetails.PlainText.Contains("Tarih bilinmiyor") && fileDetails.PlainText.Contains("Ölçülemedi") && fileDetails.PlainText.Contains("20 B"), "Unknown date allocation and alternate streams remain explicit");
        var scope = Example(true);
        var changed = SelectionDetails.Create(scope.Scan, candidate, true, "", "Kapsam değişti");
        Check(changed.Path == "" && !changed.FullText.Contains(candidate.Path) && changed.Sections[0].Caution, "Changed scope detail model suppresses the stale selected path");
    }
    static async Task Lifetime()
    {
        var pending = new TaskCompletionSource<ScanOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeService { Handler = (_, _) => pending.Task };
        var model = new WorkspaceViewModel(fake); model.Roots.Add(@"C:\demo"); model.Workers = 6; model.FileLimit = 50000;
        Task running = model.ScanAsync();
        Check(model.IsBusy && model.CanStop && !model.CanExport, "Pending scan exposes busy state without UI controls");
        model.Workers = 16; model.FileLimit = 500000;
        Check(fake.Request is { Workers: 6, FileLimit: 50000 }, "In-flight scan settings cannot change with later preferences");
        Throws<InvalidOperationException>(() => ReportSnapshot.Capture(model), "Busy scan cannot export a stale list");
        model.CancelScan(); Check(fake.Token.IsCancellationRequested, "Cancel reaches the injected scan service");
        var result = Example(); result.Scan.Cancelled = true; pending.SetResult(result); await running;
        Check(model.Scan is { Cancelled: true } && model.Status.Contains("kısmi") && !model.IsBusy, "Cancelled outcome remains explicitly partial");
        var late = new TaskCompletionSource<ScanOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.Handler = (_, _) => late.Task;
        Task closing = model.ScanAsync(); bool activeBeforeDispose = !model.IsDisposed; model.Dispose(); late.SetResult(Example()); await closing;
        Check(model.Scan == null && !model.CanScan && !model.CanSearch, "Disposed session ignores a late scan completion");
        // Gemini 1.30.3 (K1): IsDisposed tracks session disposal state.
        Check(activeBeforeDispose && model.IsDisposed, "IsDisposed reflects session disposal state");
        Throws<ObjectDisposedException>(() => model.ScanAsync(), "Disposed session cannot start another scan");
        var failing = new FakeService { Handler = (_, _) => Task.FromException<ScanOutcome>(new IOException("örnek hata")) };
        using var failed = new WorkspaceViewModel(failing); failed.Roots.Add(@"C:\demo"); await failed.ScanAsync();
        Check(failed.HasError && failed.Error.Contains("örnek hata") && failed.Scan == null && !failed.CanExport && !failed.IsBusy, "Service errors release busy state without false successful results");
    }
    // Excel splits a CSV file at the list separator of the reader's Windows, which can be another one than the writer's. Read the way Excel 16
    // reads it: quotes count only at the start of a cell, and what follows the closing quote still belongs to the cell.
    static List<string> Cells(string text, char separator)
    {
        var cells = new List<string>(); var cell = new StringBuilder(); bool quoted = false, start = true;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted) { if (c != '"') cell.Append(c); else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append(c); i++; } else quoted = false; }
            else if (c == '"' && start) { quoted = true; start = false; }
            else if (c == separator || c is '\r' or '\n') { cells.Add(cell.ToString()); cell.Clear(); start = true; }
            else { cell.Append(c); start = false; }
        }
        cells.Add(cell.ToString()); return cells;
    }
    // For Windows "C:" is the current folder of that drive, which is the folder of the application after a start from Explorer. No drive is
    // opened here: only the text of the path is looked at.
    static void DriveLetters(string output)
    {
        string before = Environment.CurrentDirectory, drive = Path.GetPathRoot(output)![..2]; Environment.CurrentDirectory = output;
        try
        {
            foreach (string typed in new[] { drive, " " + drive + " ", "\"" + drive + "\"", drive + "\\", drive + "/" })
                if (DiskScanner.NormalizeRootPath(typed) is var path && path != drive + "\\") throw new Exception($"{typed} means {path}");
            Check(DiskScanner.NormalizeRootPath(drive.ToLowerInvariant()).Equals(drive + "\\", StringComparison.OrdinalIgnoreCase) && MultiScan.NormalizeRootPaths([drive, output]).SequenceEqual([drive + "\\"]), "A drive letter alone is the whole drive, wherever the application was started");
            string message = ""; try { DiskScanner.NormalizeRootPath(drive + "folder"); } catch (ArgumentException ex) { message = ex.Message; }
            Check(message.Contains(drive + "folder") && message.Contains(drive + "\\folder"), "A folder behind a drive letter without a backslash is refused with the right spelling");
            Check(DiskScanner.NormalizeRootPath(output) == output, "A full path stays as it is");
        }
        finally { Environment.CurrentDirectory = before; }
    }
    static async Task Separators(string output)
    {
        string folder = Directory.CreateDirectory(Path.Combine(output, "own-fixtures", "csv")).FullName;
        string[] names = ["a;=1+1;b.txt", "a,=1+1,b.txt", "a;+1+1;b.txt", "a,-1+1,b.txt", "a;@SUM(1);b.txt", "a;=1+1,=2+2;b.txt", "=1+1.txt"];
        string[] ordinary = ["Rapor; son.txt", "Rapor, -taslak.txt", "2024-25;v2.txt", "a=b.txt", "x-,y.txt"];
        var outcome = Example(); outcome.Scan.Files.AddRange(names.Concat(ordinary).Select(name => new FileEntry(@"C:\demo\" + name, 5, 4096, DateTime.MinValue, false, "Örnek")));
        using var model = new WorkspaceViewModel(new FakeService { Handler = (_, _) => Task.FromResult(outcome) }); model.Roots.Add(@"C:\demo"); await model.ScanAsync(); await model.SetViewAsync(WorkspaceView.Files);
        var report = ReportSnapshot.Capture(model); string path = Path.Combine(folder, "rapor.csv");
        string Saved(char? separator) { report.Write(path, separator); return File.ReadAllText(path); }
        foreach (char written in new[] { ';', ',' })
        {
            string text = Saved(written);
            Check(Cells(text, written).Contains("big.bin") && Cells(text, written).Contains(@"C:\demo\small.bin") && text.Contains($"\"big.bin\"{written}\"100\"{written}"), "The report is written with the separator " + written);
            foreach (char read in new[] { ';', ',', '\t' })
                Check(!Cells(text, read).Any(cell => cell.Length > 1 && "=+-@".Contains(cell[0])), $"No name turns into a formula, written with {written} and opened with {(read == '\t' ? "a tab" : read)}");
            Check(ordinary.All(name => Cells(text, written).Contains(name) && Cells(text, written).Contains(@"C:\demo\" + name)), "Ordinary names stay as they are, also with a space after the separator: " + written);
        }
        Check(Cells(Saved(';'), ';').Contains("a;'=1+1;b.txt"), "The mark is an apostrophe in front of the sign");
        char windows = ListSeparator.FromWindows();
        using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\International"))
        { string? setting = key?.GetValue("sList") as string; Check(setting == null || windows == ListSeparator.Choose(setting), "The separator is the one of the Windows region settings"); }
        Check(Cells(Saved(null), windows).Contains("big.bin") && Saved(null).Contains($"\"big.bin\"{windows}"), "A report is saved with it unless told otherwise");
        try { L.Use("en"); Check(ListSeparator.FromWindows() == windows && Saved(null).Contains($"\"big.bin\"{windows}"), "The language of the application does not change it"); }
        finally { L.Use("tr"); }
        Check(ListSeparator.Choose(",") == ',' && ListSeparator.Choose(";") == ';' && ListSeparator.Choose("|") == '|' && ListSeparator.Choose("\t") == '\t', "Any usual separator is taken over");
        Check(new[] { null, "", ", ", "||", "\"", "=", "-", "a", "1", " ", "\n" }.All(odd => ListSeparator.Choose(odd) == ';'), "A setting that cannot separate cells is replaced by a semicolon");
        // A quotation mark cannot be part of a file name, but of an application record, a search or a message. For the other separator the two
        // marks that stand for it are an empty text in quotes, and what follows is calculated.
        static string? Formula(string line) => new[] { ';', ',', '\t' }.SelectMany(read => Cells(line, read)).FirstOrDefault(cell => cell.Length > 1 && "=+-@".Contains(cell[0]));
        foreach (char written in new[] { ';', ',' })
        {
            foreach (string cell in new[] { "a,\"=1+1,b", "a;\"=1+1;b", "a,\"\"=1+1,b", "a;\"-1+1\";b", "\"=1+1" })
                if (Formula(PresentationText.Csv(written, ["ad", cell, "son"])) is { } formula) throw new Exception($"The cell {cell}, written with {written}, turns into the formula {formula}");
            var random = new Random(20261225); const string signs = ";,\t\"\"'=+-@ a1\n";
            string Cell() { var text = new char[random.Next(12)]; for (int i = 0; i < text.Length; i++) text[i] = signs[random.Next(signs.Length)]; return new(text); }
            for (int i = 0; i < 200_000; i++) { string[] cells = [Cell(), Cell(), Cell()]; string line = PresentationText.Csv(written, cells); if (Formula(line) is { } formula) throw new Exception($"Line {i}, written with {written}, contains the formula {formula}: {line}"); }
            Check(true, "No quotation mark and none of 200,000 random lines lets a formula through, written with " + written);
        }
        foreach (char separator in new[] { '|', '#' }) Check(!Cells(PresentationText.Csv(separator, ["x", $"a{separator}=1+1{separator}b"]), separator).Any(cell => cell.StartsWith('=')) && PresentationText.Csv(separator, [$"a{separator}=1"]).Contains($"{separator}'="), "The mark also follows an unusual separator " + separator);
    }
    static async Task Native(string output)
    {
        string root = Path.Combine(output, "native-fixture-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); File.WriteAllBytes(Path.Combine(root, "six.bin"), new byte[6]);
        var native = new NativeScanService();
        var outcome = await native.ScanAsync(new(native.NormalizeRoots([root]), 1, 10), null, CancellationToken.None);
        Check(outcome.Scan.Root.FileCount == 1 && outcome.Scan.Root.LogicalBytes == 6 && !outcome.Scan.Failed, "Shared service calls the unchanged native engine on a real fixture");
        using var token = new CancellationTokenSource(); token.Cancel();
        var cancelled = await native.ScanAsync(new([root], 1, 10), null, token.Token);
        Check(cancelled.Scan.Cancelled && !cancelled.Scan.ScopeChanged, "Native service preserves partial result for pre-cancelled requests");
        // Gemini 1.30.3 (K9): atomic CSV replacement preserves existing file on mid-write failure or lock and cleans temp files.
        using var exportModel = new WorkspaceViewModel(new FakeService { Handler = (_, _) => Task.FromResult(Example()) });
        exportModel.Roots.Add(@"C:\demo"); await exportModel.ScanAsync();
        string csvPath = Path.Combine(root, "report.csv");
        var report = ReportSnapshot.Capture(exportModel);
        report.Write(csvPath);
        byte[] originalCsv = File.ReadAllBytes(csvPath);
        var failingReport = report with { Items = [new object()] };
        Throws<InvalidOperationException>(() => failingReport.Write(csvPath), "Mid-write CSV failure reports an error");
        Check(originalCsv.Length > 3 && originalCsv[0] == 0xEF && originalCsv[1] == 0xBB && originalCsv[2] == 0xBF
            && File.ReadAllBytes(csvPath).SequenceEqual(originalCsv) && !Directory.EnumerateFiles(root, ".yereldisk-rapor-*.tmp").Any(),
            "Atomic CSV write preserves existing target and removes temp file after mid-write failure");
        bool lockRejected = false;
        using (var pin = new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { report.Write(csvPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { lockRejected = true; }
        }
        Check(lockRejected && File.ReadAllBytes(csvPath).SequenceEqual(originalCsv) && !Directory.EnumerateFiles(root, ".yereldisk-rapor-*.tmp").Any(),
            "Atomic CSV write preserves locked target and removes temp file");
        // Gemini 1.31.1: single-pass fast scan skips directory verification, stays session-only, and labels every output honestly.
        var spService = new FakeService { Handler = (req, _) => { var ex = Example(); ex.Scan.VerificationSkipped = !req.VerifyDirectories; ex.Scan.Timings = new(TimeSpan.FromSeconds(1), TimeSpan.Zero, TimeSpan.Zero); return Task.FromResult(ex); } };
        using var spModel = new WorkspaceViewModel(spService);
        spModel.Roots.Add(@"C:\demo");
        Check(!spModel.SinglePass, "SinglePass defaults to false (verified scan)");
        await spModel.ScanAsync();
        Check(spService.Request?.VerifyDirectories == true && !spModel.Scan!.VerificationSkipped && spModel.CanCompareMeasurements, "Default scan requests directory verification and allows comparison");
        spModel.SinglePass = true;
        await spModel.ScanAsync();
        Check(spService.Request?.VerifyDirectories == false && spModel.Scan!.VerificationSkipped && spModel.ShowScopeNotice
            && spModel.ScopeNotice.Contains("Tek geçişli tarama") && spModel.CompactScopeNotice.Contains("Tek geçişli")
            && spModel.Summary!.Timing.Contains("Doğrulama atlandı (tek geçişli)"),
            "Single-pass scan propagates VerifyDirectories=false and labels notices and summary honestly");
        Check(!spModel.CanCompareMeasurements && spModel.ComparisonHint.Contains("tek geçişli")
            && ReportSnapshot.Capture(spModel).Metadata.Any(r => r[0] == "Tarama kipi" && r[1].Contains("Tek geçişli")),
            "Single-pass scan disables reference comparison and records Scan mode in CSV metadata");
        Throws<InvalidDataException>(() => FolderMeasurements.Capture(spModel.Scan!, DateTimeOffset.UtcNow), "FolderMeasurements.Capture rejects single-pass unverified scan");
        // On a system drive a few places can never be read, so the usual single-pass result also has unverified areas.
        spModel.Scan!.UnverifiedPaths.Add(@"C:\demo\locked.bin"); string spStatus = WorkspaceViewModel.ResultStatus(spModel.Scan);
        Check(spStatus.Contains("Tek geçişli · doğrulama atlandı") && spStatus.Contains("doğrulanamayan alanlar var") && spStatus.Contains("kısmi sonuç") && spModel.ScopeText.StartsWith(spStatus),
            "Status and F6 name the skipped verification even when some areas could not be read");
        // The yellow notice explains the skipped verification once; the status in it must not say so again.
        foreach (var (state, change) in new (string, Action<ScanResult>)[] { ("nothing else", _ => { }), ("excluded areas", s => s.ExcludedPaths = [@"C:\demo\skip"]), ("warnings", s => s.IssueCount = 1), ("unverified areas", s => s.UnverifiedPaths.Add(@"C:\demo\locked.bin")) })
        {
            var spExample = Example(); spExample.Scan.VerificationSkipped = true; change(spExample.Scan); using var notice = new WorkspaceViewModel(new FakeService { Handler = (_, _) => Task.FromResult(spExample) }); notice.Roots.Add(@"C:\demo"); await notice.ScanAsync();
            int Times(string text, string word) => text.Split(word, StringSplitOptions.None).Length - 1;
            string turkish = notice.ScopeNotice, english; L.Use("en"); try { english = notice.ScopeNotice; } finally { L.Use("tr"); }
            Check(Times(turkish, "atlandı") == 1 && Times(turkish, "Tek geçişli") == 1 && Times(english, "verification") == 1 && Times(english, "ingle-pass") == 1 && turkish.Contains("Tamamlandı"), $"The notice names the skipped verification once: {state}{(Times(turkish, "atlandı") == 1 ? "" : " (" + turkish + ")")}");
        }
        string spRoot = Path.Combine(output, "native-fixture-sp-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(spRoot); File.WriteAllBytes(Path.Combine(spRoot, "six.bin"), new byte[6]);
        var spNative = await native.ScanAsync(new(native.NormalizeRoots([spRoot]), 1, 10, refreshIndexBudgetBytes: 1 << 20, verifyDirectories: false), null, CancellationToken.None);
        Check(spNative.Scan.VerificationSkipped && spNative.Scan.VerificationRounds == 0 && spNative.Scan.VerifiedFolders == 0
            && spNative.Scan.RefreshIndex == null && spNative.Scan.Root.FileCount == 1 && spNative.Scan.Root.LogicalBytes == 6,
            "Native single-pass scan skips verification and refresh index capture while preserving file totals");
    }
    sealed class FakeService : IScanService
    {
        internal Func<ScanRequest, CancellationToken, Task<ScanOutcome>> Handler { get; set; } = (_, _) => Task.FromResult(Example());
        internal ScanRequest? Request { get; private set; }
        internal CancellationToken Token { get; private set; }
        public string[] NormalizeRoots(IEnumerable<string> paths) => paths.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token) { Request = request; Token = token; return Handler(request, token); }
    }
}
