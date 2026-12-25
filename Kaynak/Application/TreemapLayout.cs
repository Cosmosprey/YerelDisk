namespace YerelDisk.Presentation;

// Pure layout coordinates (UI-independent so Application tests verify geometry directly).
internal readonly record struct TreemapRect(double X, double Y, double Width, double Height)
{
    public double Area => Width * Height;
}

internal sealed record TreemapTile(DistributionSegment Segment, TreemapRect Rect, int ColorIndex);

// Bounded treemap data over already measured folder metadata; no disk I/O.
internal sealed record TreemapModel(string Caption, string Notice, IReadOnlyList<DistributionSegment> Segments)
{
    internal const int FolderLimit = 48;
    // What was seen in the folders whose size is not known. The percentages refer to a total that includes it, so without an area of its
    // own every other tile would cover more than it says. It is not one of the folders and not part of Segments.
    internal DistributionSegment? Unseen { get; init; }
    internal IReadOnlyList<DistributionSegment> Tiles => Unseen == null ? Segments : [.. Segments, Unseen];
    static TreemapModel? emptyTurkish, emptyEnglish;
    internal static TreemapModel Empty => L.Language == "en"
        ? emptyEnglish ??= new(L.T("Bir klasörü taradıktan sonra kutu haritasını açabilirsiniz."), "", [])
        : emptyTurkish ??= new(L.T("Bir klasörü taradıktan sonra kutu haritasını açabilirsiniz."), "", []);

    internal static TreemapModel Create(ScanResult scan, FolderEntry folder, IReadOnlyList<object> visible,
        bool filtered, CancellationToken token)
    {
        var largest = new List<FolderEntry>(FolderLimit + 1);
        decimal allBytes = 0, knownBytes = 0, unknownBytes = 0, matchingBytes = 0;
        int unknown = 0, unknownSeen = 0, zero = 0, matchingPositive = 0, allPositive = 0, index = 0;
        bool invalid = folder.LogicalBytes < 0;
        foreach (var child in folder.Children)
        {
            if ((index++ & 1023) == 0) token.ThrowIfCancellationRequested();
            if (child.LogicalBytes < 0) { invalid = true; continue; }
            allBytes += child.LogicalBytes;
            if (child.Measurement == MeasurementState.Unknown) { unknown++; unknownBytes += child.LogicalBytes; if (child.LogicalBytes > 0) unknownSeen++; continue; }
            knownBytes += child.LogicalBytes;
            if (child.LogicalBytes == 0) zero++; else allPositive++;
        }
        foreach (var item in visible)
        {
            if ((index++ & 1023) == 0) token.ThrowIfCancellationRequested();
            if (item is not FolderEntry child || child.Measurement == MeasurementState.Unknown || child.LogicalBytes <= 0) continue;
            matchingBytes += child.LogicalBytes; matchingPositive++;
            int position = 0;
            while (position < largest.Count)
            {
                var other = largest[position];
                if (child.LogicalBytes > other.LogicalBytes || (child.LogicalBytes == other.LogicalBytes
                    && StringComparer.OrdinalIgnoreCase.Compare(child.Path, other.Path) < 0)) break;
                position++;
            }
            if (position < FolderLimit) largest.Insert(position, child);
            if (largest.Count > FolderLimit) largest.RemoveAt(FolderLimit);
        }
        invalid |= allBytes > folder.LogicalBytes || matchingBytes > knownBytes;
        bool sharesKnown = !invalid && folder.Measurement != MeasurementState.Unknown && folder.LogicalBytes > 0;
        var segments = new List<DistributionSegment>(FolderLimit + 3);
        double? Share(long bytes) => sharesKnown ? (double)bytes / folder.LogicalBytes : null;
        foreach (var child in largest)
            segments.Add(new(child.Name, child.LogicalBytes, Share(child.LogicalBytes), RowValues.MeasurementOf(child),
                DistributionGroup.Folder, child, scan.CanUsePath(child.Path) && child.Measurement != MeasurementState.Previous));
        void Group(string title, decimal bytes, string note, DistributionGroup kind)
        {
            if (bytes > 0 && bytes <= long.MaxValue)
                segments.Add(new(title, (long)bytes, Share((long)bytes), note, kind));
        }
        Group(L.F("Diğer eşleşen klasörler ({0:N0})", matchingPositive - largest.Count),
            matchingBytes - largest.Sum(child => (decimal)child.LogicalBytes), L.T("Tek tek incelemek için Tablo görünümünü kullanın."), DistributionGroup.Remaining);
        if (filtered) Group(L.F("Arama dışında kalan klasörler ({0:N0})", allPositive - matchingPositive), knownBytes - matchingBytes,
            L.T("Bu grup aramaya uymayan klasörlerdir; payların tabanı değişmez."), DistributionGroup.FilteredOut);
        if (!invalid && folder.Measurement != MeasurementState.Unknown)
            Group(L.T("Bu klasördeki dosyalar ve kendi ek akışları"), folder.LogicalBytes - allBytes,
                L.T("Alt klasörlere ait olmayan taranmış veri; ayrı bir klasör değildir."), DistributionGroup.Direct);
        var unseen = sharesKnown && unknownBytes > 0 && unknownBytes <= long.MaxValue
            ? new DistributionSegment(L.F("Ölçülemeyen klasörlerde görülen kısım ({0:N0})", unknownSeen), (long)unknownBytes, Share((long)unknownBytes),
                L.T("Bu klasörlerin tamamı ölçülemedi; gerçek boyutları daha büyük olabilir."), DistributionGroup.Unseen) : null;
        string caption = folder.Measurement == MeasurementState.Unknown ? L.T("Seçili klasörün toplam boyutu bilinmiyor; paylar gösterilmez.")
            : L.F("{0} · {1}. Alanlar seçili klasörün taranan mantıksal toplamına göredir.", RowValues.Text(folder, "Size"), RowValues.MeasurementOf(folder));
        string notice = L.F("En büyük {0} eşleşen alt klasör kutu olarak gösterilir. {1:N0} klasörün boyutu bilinmiyor; {2:N0} klasör 0 bayt ölçüldü. Bunlara ayrı kutu çizilmez. ", FolderLimit, unknown, zero)
            + (unseen != null ? L.T("Bilinmeyen klasörlerden kalan kısmi gözlemler toplamın içindedir; doğrudan dosyalara atanmaz, tek bir gri kutuda birlikte gösterilir. ") : "")
            + (filtered ? L.T("Arama yalnız eşleşen klasörleri ayırır; arama dışı toplam ayrı gruptadır. ") : "")
            + (folder.Measurement != MeasurementState.Measured || scan.Cancelled || scan.Failed || scan.ScopeChanged || scan.NeedsRetry || scan.VerificationSkipped
                ? L.T("Kısmi / son gözlemler içerir; güncellik ve eksiksizlik doğrulanmış sayılmaz. ") : "")
            + (folder.ExcludedSubtrees > 0 ? L.F("{0:N0} yol hariç tutuldu; toplamlar ve paylar bunları içermez. ", folder.ExcludedSubtrees) : "")
            + (invalid ? L.T("Toplamlar arasında tutarsızlık var; paylar ve doğrudan veri farkı gösterilmez. ") : "")
            + L.T("Silerek kazanılacak alanı göstermez. CSV, filtrelenmiş klasör tablosunun tüm satırlarını kaydeder; kutu grupları CSV satırı değildir.");
        if (segments.Count == 0 && unseen == null) notice = L.T("Kutu haritasında gösterilebilen pozitif boyut yok. Bu, bilinmeyen veya hariç tutulan alanların boş olduğunu kanıtlamaz. ") + notice;
        token.ThrowIfCancellationRequested();
        return new(caption, notice, segments) { Unseen = unseen };
    }
}

// Bruls-Huizing-van Wijk squarified treemap layout: keeps tile aspect ratios close to 1
// while preserving exact area proportions, non-overlap, and container bounds.
internal static class TreemapLayout
{
    internal const int FolderPaletteSize = 6;

    internal static IReadOnlyList<TreemapTile> Arrange(IReadOnlyList<DistributionSegment> segments, double width, double height)
    {
        if (segments.Count == 0 || !double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            return [];
        var positive = segments
            .Where(s => s.Bytes > 0)
            .OrderByDescending(s => s.Bytes)
            .ThenBy(s => s.Folder?.Path ?? s.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (positive.Count == 0) return [];

        decimal totalDecimal = 0;
        foreach (var s in positive) totalDecimal += s.Bytes;
        double total = (double)totalDecimal;
        if (total <= 0) return [];

        double scale = (width * height) / total;
        var areas = new double[positive.Count];
        for (int i = 0; i < positive.Count; i++) areas[i] = positive[i].Bytes * scale;

        var tiles = new List<TreemapTile>(positive.Count);
        double rx = 0, ry = 0, rw = width, rh = height;
        int cursor = 0;
        int folderColor = 0;

        int ColorFor(DistributionSegment segment) => segment.Group switch
        {
            DistributionGroup.Folder => folderColor++ % FolderPaletteSize,
            DistributionGroup.Direct => -1,
            DistributionGroup.Remaining => -2,
            _ => -3
        };

        while (cursor < positive.Count)
        {
            double shortSide = Math.Min(rw, rh);
            if (shortSide <= 0)
            {
                for (; cursor < positive.Count; cursor++)
                    tiles.Add(new(positive[cursor], new(rx, ry, 0, 0), ColorFor(positive[cursor])));
                break;
            }

            int rowStart = cursor;
            int rowEnd = cursor + 1;
            double rowSum = areas[rowStart];
            double rowMax = areas[rowStart];
            double rowMin = areas[rowStart];
            double currentWorst = WorstAspect(rowMax, rowMin, rowSum, shortSide);

            while (rowEnd < positive.Count)
            {
                double nextArea = areas[rowEnd];
                double candSum = rowSum + nextArea;
                double candMax = Math.Max(rowMax, nextArea);
                double candMin = Math.Min(rowMin, nextArea);
                double candWorst = WorstAspect(candMax, candMin, candSum, shortSide);
                if (candWorst <= currentWorst)
                {
                    rowSum = candSum; rowMax = candMax; rowMin = candMin;
                    currentWorst = candWorst;
                    rowEnd++;
                }
                else break;
            }

            bool lastRow = rowEnd == positive.Count;
            bool verticalStrip = rw >= rh; // lay out vertically along the shorter left edge when wider than tall
            if (verticalStrip)
            {
                double stripW = lastRow ? rw : Math.Clamp(rowSum / rh, 0, rw);
                double y = ry;
                for (int i = rowStart; i < rowEnd; i++)
                {
                    double tileH = i == rowEnd - 1 ? Math.Max(0, ry + rh - y) : (rowSum > 0 ? Math.Clamp(rh * (areas[i] / rowSum), 0, ry + rh - y) : 0);
                    tiles.Add(new(positive[i], new(rx, y, stripW, tileH), ColorFor(positive[i])));
                    y += tileH;
                }
                rx += stripW;
                rw = Math.Max(0, width - rx);
            }
            else
            {
                double stripH = lastRow ? rh : Math.Clamp(rowSum / rw, 0, rh);
                double x = rx;
                for (int i = rowStart; i < rowEnd; i++)
                {
                    double tileW = i == rowEnd - 1 ? Math.Max(0, rx + rw - x) : (rowSum > 0 ? Math.Clamp(rw * (areas[i] / rowSum), 0, rx + rw - x) : 0);
                    tiles.Add(new(positive[i], new(x, ry, tileW, stripH), ColorFor(positive[i])));
                    x += tileW;
                }
                ry += stripH;
                rh = Math.Max(0, height - ry);
            }
            cursor = rowEnd;
        }
        return tiles;
    }

    static double WorstAspect(double maxArea, double minArea, double sumArea, double side)
    {
        if (minArea <= 0 || sumArea <= 0 || side <= 0) return double.PositiveInfinity;
        double s2 = side * side;
        double sum2 = sumArea * sumArea;
        return Math.Max((s2 * maxArea) / sum2, sum2 / (s2 * minArea));
    }
}
