namespace YerelDisk.Presentation;

internal static class MeasurementProvenance
{
    internal static string Summary(ScanResult scan, DateTimeOffset baseline)
        => !scan.HasMixedMeasurementTimes ? L.T("Tam kapsam ölçümü · ") + Local(baseline)
        : L.T("Karma ölçüm · Son klasör yenilemesi ") + Local(scan.RefreshedAreas.Max(area => area.MeasuredAt))
            + L.T(". Diğer alanlar önceki ölçümlerini korur. Referans / karşılaştırma için tüm kapsamı yeniden ölçün.");

    internal static string ForRow(ScanResult scan, DateTimeOffset baseline, object? row, bool shortText = false)
    {
        if (!scan.HasMixedMeasurementTimes) return shortText ? L.T("Tam ölçüm") : Summary(scan, baseline);
        string? path = row == null ? null : RowValues.PathOf(row);
        bool folder = row is FolderEntry or ReviewCandidate;
        if (path == null || path == scan.Root.Path || (folder && scan.RefreshedAreas.Any(area => area.Path != path && RefreshPlanner.Below(area.Path, path))))
            return shortText ? L.T("Karma zaman") : L.T("Bu toplam farklı zamanlarda ölçülen alanlar içerir. ") + Summary(scan, baseline);
        var area = scan.RefreshedAreas.Where(area => RefreshPlanner.Below(path, area.Path)).MaxBy(area => area.Path.Length);
        return area != null ? shortText ? area.MeasuredAt == scan.RefreshedAreas.Max(item => item.MeasuredAt) ? L.T("Yenilenen alan") : L.T("Önceki yenileme") : L.T("Alan ölçümü · ") + Local(area.MeasuredAt)
            : shortText ? L.T("Önceki ölçüm") : L.T("Önceki tam ölçüm · ") + Local(baseline) + L.T(". Bu alan seçili yenilemede yeniden taranmadı.");
    }

    internal static SelectionDetails Enrich(SelectionDetails details, ScanResult? scan, object? row, DateTimeOffset baseline)
    {
        if (scan?.HasMixedMeasurementTimes != true) return details;
        string text = ForRow(scan, baseline, row);
        return details with { Sections = new[] { new DetailSection(L.T("Ölçüm zamanı"), text, true) }.Concat(details.Sections).ToArray(),
            FullText = L.T("Ölçüm zamanı\n") + text + "\n\n" + details.FullText };
    }
    static string Local(DateTimeOffset time)
    {
        if (time == default) return L.T("zaman bilinmiyor");
        // The milliseconds tell two refreshes within one second apart.
        var format = L.Culture.DateTimeFormat;
        return time.ToLocalTime().ToString(format.ShortDatePattern + " " + format.LongTimePattern.Replace("ss", "ss.fff"), L.Culture);
    }
}
