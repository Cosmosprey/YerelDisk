using System.Diagnostics;
using YerelDisk;

// The two groups of large folders that only one measurement has, where the other one read their parent only in part.
internal static class OneSidedTests
{
    const long MiB = 1024 * 1024;
    const string Root = @"C:\Disk";
    const string Home = Root + @"\Users\ada";
    static Action<bool, string> check = null!;
    static void Check(bool ok, string label) => check(ok, label);

    internal static void Run(Action<bool, string> verify, Action<string> note, string fixtures)
    {
        check = verify;
        Groups();
        ProvenAbsence();
        TopmostOnly();
        Spelling();
        NothingUnmeasured();
        SizeAndLimit();
        BrowsingOrder();
        RandomTrees();
        RealScan(Path.Combine(fixtures, "one-sided"));
        Large(note);
    }

    static void Groups()
    {
        var earlier = Measure([(@"Users\ada", 900, false), (@"Users\ada\Documents", 700, true), (@"Users\ada\EskiYedek", 200, true)]);
        var later = Measure([(@"Users\ada", 1500, false), (@"Users\ada\Documents", 750, true), (@"Users\ada\.ollama", 500, true)]);
        var comparison = new FolderComparison(earlier, later);
        Check(comparison.NewlySeen is { Count: 1, Bytes: 500 * MiB, Largest: [{ Path: Home + @"\.ollama", Before: null, After: 500 * MiB, AbsenceUnproven: true }] },
            "A large folder that only the later scan has is listed as newly seen, without a size for the reference");
        Check(comparison.NoLongerSeen is { Count: 1, Bytes: 200 * MiB, Largest: [{ Path: Home + @"\EskiYedek", Before: 200 * MiB, After: null, AbsenceUnproven: true }] },
            "A large folder that only the reference has is listed as no longer seen");
        var seen = comparison.NewlySeen.Largest[0]; var gone = comparison.NoLongerSeen.Largest[0];
        Check(seen.BeforeText == "Görülmedi" && seen.DifferenceText == "Yokluğu doğrulanamadı" && gone.AfterText == "Görülmedi" && gone.DifferenceText == "Yokluğu doğrulanamadı",
            "Their rows say that the absence was not verified and never show a difference");
        Check(comparison.Largest is [{ Path: Home + @"\Documents", Difference: 50 * MiB }] && comparison.UncomparableCount == 5,
            "The verified differences and the number of uncomparable folders do not change");
        Check(comparison.At(Home).Where(row => row.Difference == null).All(row => !row.AbsenceUnproven && row.DifferenceText == "Karşılaştırılamadı"),
            "Browsing the folders shows the same rows as before");
        var back = new FolderComparison(later, earlier);
        Check(Same(back.NewlySeen, comparison.NoLongerSeen) && Same(back.NoLongerSeen, comparison.NewlySeen), "Swapping the measurements swaps the groups");
    }

    static void ProvenAbsence()
    {
        var earlier = Measure([(@"Users\ada", 900, false), ("Tam", 300, true), (@"Tam\Silinen", 300, true)]);
        var later = Measure([(@"Users\ada", 900, false), ("Tam", 400, true), (@"Tam\Yeni", 400, true)]);
        var comparison = new FolderComparison(earlier, later);
        Check(comparison.NewlySeen.Count == 0 && comparison.NoLongerSeen.Count == 0
            && comparison.Largest.Any(row => row is { Path: Root + @"\Tam\Yeni", Difference: 400 * MiB }) && comparison.Largest.Any(row => row is { Path: Root + @"\Tam\Silinen", Difference: -300 * MiB }),
            "A verified absence stays an ordinary difference and is not listed twice");
    }

    static void TopmostOnly()
    {
        var earlier = Measure([(@"Users\ada", 900, false)]);
        var whole = new FolderComparison(earlier, Measure([(@"Users\ada", 900, false), (@"Users\ada\.ollama", 500, true), (@"Users\ada\.ollama\models", 480, true), (@"Users\ada\.ollama\models\blobs", 470, true)]));
        Check(whole.NewlySeen is { Count: 1, Bytes: 500 * MiB, Largest: [{ Path: Home + @"\.ollama", CanEnter: true }] }, "Only the topmost new folder is listed and counted; its subfolders can be opened");
        var part = new FolderComparison(earlier, Measure([(@"Users\ada", 900, false), (@"Users\ada\Oyunlar", 900, false), (@"Users\ada\Oyunlar\A", 400, true), (@"Users\ada\Oyunlar\A\veri", 390, true),
            (@"Users\ada\Oyunlar\Kitaplık", 450, false), (@"Users\ada\Oyunlar\Kitaplık\B", 300, true)]));
        Check(part.NewlySeen.Count == 2 && part.NewlySeen.Bytes == 700 * MiB
            && part.NewlySeen.Largest.Select(row => row.Path).SequenceEqual([Home + @"\Oyunlar\A", Home + @"\Oyunlar\Kitaplık\B"]),
            "A new folder that was read only in part is replaced by the topmost measured folders in it");
        var small = new FolderComparison(earlier, Measure([(@"Users\ada", 900, false), (@"Users\ada\Küçük", 99, true), (@"Users\ada\Küçük\Alt", 99, true)]));
        Check(small.NewlySeen.Count == 0, "A small new folder does not bring in its subfolders");
    }

    static void Spelling()
    {
        var upper = Measure([(@"Users\ada", 900, false), (@"Users\ada\Modeller", 400, true), (@"Users\ada\Arşiv", 400, false), (@"Users\ada\Arşiv\Büyük", 300, true)]);
        var lower = Measure([(@"Users\ada", 900, false), (@"Users\ada\modeller", 400, true), (@"Users\ada\arşiv", 400, false), (@"Users\ada\arşiv\Büyük", 300, true)]);
        var comparison = new FolderComparison(upper, lower);
        Check(comparison.NewlySeen.Count == 0 && comparison.NoLongerSeen.Count == 0, "A folder whose spelling differs only by letter case is neither new nor gone, and neither is anything in it");
    }

    static void NothingUnmeasured()
    {
        // Kapalı could not be opened for the reference, Yeni could not be measured later, Okunan was read in part both times.
        var earlier = Measure([(@"Users\ada", 900, false), (@"Users\ada\Kapalı", 0, false), (@"Users\ada\Okunan", 5, false)]);
        var later = Measure([(@"Users\ada", 900, false), (@"Users\ada\Kapalı", 700, true), (@"Users\ada\Kapalı\İçi", 600, true), (@"Users\ada\Yeni", 800, false),
            (@"Users\ada\Okunan", 300, false), (@"Users\ada\Okunan\Alt", 300, true)]);
        var comparison = new FolderComparison(earlier, later);
        Check(comparison.NewlySeen is { Count: 1, Largest: [{ Path: Home + @"\Okunan\Alt" }] }, "Folders without a reliable size and folders in a place that the reference could not read at all are left out");
        Check(new FolderComparison(later, earlier).NoLongerSeen is { Count: 1, Largest: [{ Path: Home + @"\Okunan\Alt" }] }, "The same holds for folders that are no longer seen");
    }

    static void SizeAndLimit()
    {
        var folders = new List<(string, long, bool)> { (@"Users\ada", 0, false) };
        for (int i = 0; i < 25; i++) folders.Add(($@"Users\ada\k-{i:00}", 200 + i / 2, true));
        var many = new FolderComparison(Measure([(@"Users\ada", 1, false)]), Measure([.. folders])).NewlySeen;
        Check(many.Count == 25 && many.Bytes == Enumerable.Range(0, 25).Sum(i => 200L + i / 2) * MiB && many.Largest.Count == 20
            && many.UnlistedBytes == many.Bytes - many.Largest.Sum(row => row.After), "The list holds 20 folders; the count and the total cover all of them");
        Check(many.Largest[0].Path.EndsWith("k-24") && many.Largest[1].Path.EndsWith("k-22") && many.Largest[2].Path.EndsWith("k-23") && many.Largest[^1].Path.EndsWith("k-04"),
            "The largest folders come first; equal sizes are ordered by path");
        var reference = Measure([(@"Users\ada", 1, false)]);
        var edge = Measure([(@"Users\ada", 900, false), (@"Users\ada\sınırda", 100, true), (@"Users\ada\altında", 100, true)]);
        edge.Folders[^1] = edge.Folders[^1] with { Bytes = 100 * MiB - 1 };
        Check(new FolderComparison(reference, edge).NewlySeen is { Count: 1, Largest: [{ Path: Home + @"\sınırda" }] }, "100 MiB is large enough, one byte less is not");
        var huge = Measure([(@"Users\ada", 900, false), (@"Users\ada\x", 100, true), (@"Users\ada\y", 100, true)]);
        for (int i = 1; i <= 2; i++) huge.Folders[^i] = huge.Folders[^i] with { Bytes = long.MaxValue };
        Check(new FolderComparison(reference, huge).NewlySeen is { Count: 2, Bytes: long.MaxValue }, "Impossible sizes in a damaged file cannot turn the total negative");
    }

    // Below a newly seen folder no difference is known. The large subfolders still have to come first, not the first in the alphabet.
    static void BrowsingOrder()
    {
        var earlier = Measure([(@"Users\ada", 900, false), (@"Users\ada\az büyüyen", 100, true), (@"Users\ada\değişmeyen", 5, true), (@"Users\ada\küçülen", 100, true),
            (@"Users\ada\bilinmeyen-1", 7, false), (@"Users\ada\giden", 300, true)]);
        var later = Measure([(@"Users\ada", 900, false), (@"Users\ada\az büyüyen", 110, true), (@"Users\ada\değişmeyen", 5, true), (@"Users\ada\küçülen", 60, true),
            (@"Users\ada\bilinmeyen-1", 9, false), (@"Users\ada\bilinmeyen-2", 800, false), (@"Users\ada\boş", 0, true),
            (@"Users\ada\yeni", 500, true), (@"Users\ada\yeni\a", 20, true), (@"Users\ada\yeni\b", 300, true), (@"Users\ada\yeni\c", 20, true), (@"Users\ada\yeni\d", 90, true)]);
        var comparison = new FolderComparison(earlier, later);
        string[] Names(string parent) => comparison.At(parent).Select(row => Path.GetFileName(row.Path)).ToArray();
        Check(Names(Home + @"\yeni").SequenceEqual(["b", "d", "a", "c"]), "The subfolders of a newly seen folder are ordered by their size, equal ones by path");
        Check(Names(Home).SequenceEqual(["küçülen", "az büyüyen", "değişmeyen", "yeni", "giden", "boş", "bilinmeyen-1", "bilinmeyen-2"]),
            "Known differences come first, then folders by the size that one side knows, and folders without any size last");
    }

    // Compares the groups with the rules written out path by path, on trees with missing, unreliable and differently spelled folders.
    static void RandomTrees()
    {
        var random = new Random(20261225);
        int seen = 0, gone = 0, trees = 400;
        for (int i = 0; i < trees; i++)
        {
            var earlier = Tree(random); var later = Tree(random);
            var comparison = new FolderComparison(earlier, later);
            if (!Matches(comparison.NewlySeen, Expected(later, earlier), row => row.After) || !Matches(comparison.NoLongerSeen, Expected(earlier, later), row => row.Before))
                throw new InvalidOperationException($"Random tree {i} differs from the written rules");
            seen += comparison.NewlySeen.Count; gone += comparison.NoLongerSeen.Count;
        }
        Check(seen > trees && gone > trees, $"{trees} random pairs of trees agree with the rules written out path by path");

        static bool Matches(OneSidedFolders group, FolderMeasurement[] expected, Func<FolderChange, long?> size)
            => group.Count == expected.Length && group.Bytes == expected.Sum(folder => folder.Bytes)
                && group.Largest.Select(row => (row.Path, size(row))).SequenceEqual(expected.Take(20).Select(folder => (folder.Path, (long?)folder.Bytes)));
    }

    static FolderMeasurement[] Expected(FolderMeasurements side, FolderMeasurements other)
    {
        var has = side.Folders.ToDictionary(folder => folder.Path, StringComparer.Ordinal);
        var known = other.Folders.ToDictionary(folder => folder.Path, StringComparer.Ordinal);
        return side.Folders.Where(folder =>
        {
            if (known.ContainsKey(folder.Path) || !folder.Reliable || folder.Bytes < 100 * MiB) return false;
            string top = folder.Path, parent = FolderMeasurements.ParentOf(top)!;
            for (; !known.ContainsKey(parent); top = parent, parent = FolderMeasurements.ParentOf(top)!)
                if (has[parent].Reliable) return false;
            if (known.Keys.Any(path => FolderMeasurements.ParentOf(path) == parent && string.Equals(path, top, StringComparison.OrdinalIgnoreCase))) return false;
            return !known[parent].Reliable && (known[parent].Bytes > 0 || known.Keys.Any(path => FolderMeasurements.ParentOf(path) == parent));
        }).OrderByDescending(folder => folder.Bytes).ThenBy(folder => folder.Path, StringComparer.Ordinal).ToArray();
    }

    static FolderMeasurements Tree(Random random)
    {
        var folders = new List<FolderMeasurement>();
        Add(Root, 0);
        return Of(folders);

        long Add(string path, int depth)
        {
            int index = folders.Count; folders.Add(null!);
            long bytes = 0;
            // Now and then a folder that could not be read: no size and no subfolders.
            bool closed = depth > 0 && random.Next(8) == 0;
            if (!closed)
            {
                bytes = random.Next(4) * 40 * MiB;
                if (depth < 4) foreach (string name in new[] { "a", "A", "b", "c" }) if (random.Next(5) < 3) bytes += Add(path + "\\" + name, depth + 1);
            }
            folders[index] = new(path, bytes, !closed && random.Next(3) == 0);
            return bytes;
        }
    }

    // A real profile has junctions such as "My Music", which are never followed. They are the reason why it is always read in part.
    static void RealScan(string fixture)
    {
        string home = Directory.CreateDirectory(Path.Combine(fixture, "disk", "ada")).FullName, target = Directory.CreateDirectory(Path.Combine(fixture, "müzik")).FullName;
        var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        start.ArgumentList.Add("-NoProfile"); start.ArgumentList.Add("-NonInteractive"); start.ArgumentList.Add("-Command");
        start.ArgumentList.Add("$ErrorActionPreference='Stop'; New-Item -ItemType Junction -Path '" + Path.Combine(home, "My Music").Replace("'", "''") + "' -Target '" + target.Replace("'", "''") + "' | Out-Null");
        using (var process = Process.Start(start)!) { string error = process.StandardError.ReadToEnd(); process.WaitForExit(); if (process.ExitCode != 0) throw new InvalidOperationException("Junction: " + error); }
        string old = Path.Combine(home, "EskiYedek"), models = Path.Combine(home, ".ollama", "models"), excluded = Path.Combine(home, "Hariç"), disk = Path.Combine(fixture, "disk");
        File1(old, 104);
        File1(Path.Combine(home, "Documents"), 1);
        string reference = Path.Combine(fixture, "reference.yereldisk");
        Capture().Write(reference, compressed: true);
        File.Delete(Path.Combine(old, "veri.bin")); Directory.Delete(old);
        File1(models, 108); File1(excluded, 120);
        var comparison = new FolderComparison(FolderMeasurements.Read(reference), Capture());
        Check(comparison.NewlySeen is { Count: 1, Bytes: 108 * MiB } seen && seen.Largest[0].Path == Path.Combine(home, ".ollama")
            && comparison.NoLongerSeen is { Count: 1, Bytes: 104 * MiB } gone && gone.Largest[0].Path == old, "Two real scans of a profile with a junction report the new and the removed folder, but not an excluded one");
        Check(comparison.Largest.Count == 0, "The verified differences alone would show nothing");
        File.Delete(Path.Combine(models, "veri.bin")); File.Delete(Path.Combine(excluded, "veri.bin"));

        FolderMeasurements Capture() => FolderMeasurements.Capture(VerifiedScan.Scan([disk], null, default, fileLimit: 1, workers: 4, [excluded]), DateTimeOffset.UtcNow);
        static void File1(string folder, long size) { Directory.CreateDirectory(folder); using var file = File.Create(Path.Combine(folder, "veri.bin")); file.SetLength(size * MiB); }
    }

    static void Large(Action<string> note)
    {
        const int size = 100_000;
        FolderMeasurements Wide(string prefix) => Of([new(Root, 1, false), .. Enumerable.Range(0, size).Select(i => new FolderMeasurement($@"{Root}\{prefix}-{i:D6}", (100L + i % 1000) * MiB, true))]);
        var earlier = Wide("eski"); var later = Wide("yeni");
        long allocation = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        var comparison = new FolderComparison(earlier, later);
        watch.Stop(); allocation = GC.GetAllocatedBytesForCurrentThread() - allocation;
        Check(comparison.NewlySeen is { Count: size, Largest.Count: 20 } && comparison.NoLongerSeen is { Count: size, Largest.Count: 20 }, "100,000 new and 100,000 missing folders keep both lists short");
        note($"100000 yeni ve 100000 görülmeyen klasör: {watch.Elapsed.TotalMilliseconds:N0} ms, {allocation / 1048576.0:N1} MiB toplam tahsis.");
    }

    static bool Same(OneSidedFolders a, OneSidedFolders b)
        => a.Count == b.Count && a.Bytes == b.Bytes && a.Largest.Select(row => (row.Path, row.Before, row.After)).SequenceEqual(b.Largest.Select(row => (row.Path, row.After, row.Before)));

    // Paths below C:\Disk in MiB. The disk itself and Users are always read only in part, as on a real system drive.
    static FolderMeasurements Measure((string Path, long Size, bool Reliable)[] folders)
        => Of([new(Root, 5000 * MiB, false), new(Root + @"\Users", 4000 * MiB, false), .. folders.Select(folder => new FolderMeasurement(Root + "\\" + folder.Path, folder.Size * MiB, folder.Reliable))]);
    static FolderMeasurements Of(IEnumerable<FolderMeasurement> folders)
        => new(FolderMeasurements.CurrentFormat, DateTimeOffset.UtcNow, [Root], [], folders.ToArray(), []);
}
