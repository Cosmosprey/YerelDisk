namespace YerelDisk.Presentation;

// What a screen reader says where the screen shows several texts at once. The first cell of a row speaks for the whole row, because
// the arrow keys move the focus from cell to cell; cells with a single text read that text and need nothing from here.
internal static class SpokenText
{
    internal static string Row(WorkspaceViewModel model, object item)
    {
        string name = RowValues.NameOf(item), size = L.F("Boyut: {0}", RowValues.Text(item, "Size"));
        return Join(item switch
        {
            FolderEntry folder => [name, model.IsUnrecognized ? L.F("Üst konum: {0}", RowValues.Text(item, "ParentPath")) : "",
                folder.Measurement == MeasurementState.Unknown ? RowValues.Text(item, "Size") : size,
                folder.IssueCount > 0 ? L.F("Uyarı: {0:N0}", folder.IssueCount) : "", RegisteredApplication(model, item)],
            FileEntry => [name, size],
            ReviewCandidate candidate => [name, ReviewTableText.Purpose(candidate), size, ReviewTableText.Signal(candidate), RegisteredApplication(model, item)],
            ScanIssue issue => [issue.Path, issue.Reason],
            _ => []
        });
    }
    internal static string Cell(object item, string key) => item switch
    {
        ReviewCandidate when key == "ReviewSignal" => Join([RowValues.Text(item, key), RowValues.Text(item, "ReviewEffect"), RowValues.Text(item, "ReviewStep")]),
        FolderEntry when key == "Path" => Join([L.T("Amaç / kullanım bilinmiyor"), L.T("Sistem veya kişisel veri olabilir."), L.T("Çift tıkla / Enter: alt klasörleri incele.")]),
        _ => RowValues.Text(item, key)
    };
    internal static string Tile(DistributionSegment segment)
        => string.Join(" · ", segment.Title, segment.Folder is { } folder ? RowValues.Text(folder, "Size") : segment.SizeLabel, segment.ShareLabel);

    static string RegisteredApplication(WorkspaceViewModel model, object item) => model.IsReview ? model.Inventory.RowSummary(item) : "";
    static string Join(string[] parts)
    {
        string text = "";
        foreach (string part in parts.Where(part => part.Length > 0)) text += (text.Length == 0 ? "" : text.EndsWith('.') ? " " : ". ") + part;
        return text;
    }
}
