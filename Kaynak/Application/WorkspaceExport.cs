using System.IO;

namespace YerelDisk.Presentation;

// Saving the visible list as a CSV report, and what the window says about it.
internal sealed partial class WorkspaceViewModel
{
    bool exporting;
    (DateTime Time, string Path)? savedReport;
    public bool IsExporting => exporting;
    internal int ReportsSaved { get; private set; }
    // Has a place of its own next to the status, which goes on telling how the scan ended. Built when read, so it follows the language.
    public string ReportNotice => exporting ? L.T("Rapor kaydediliyor…")
        : savedReport is { } saved ? L.F("Rapor kaydedildi · {0:t} · {1}", saved.Time, Path.GetFileName(saved.Path)) : "";
    public string ReportNoticeDetail => !exporting && savedReport is { } saved ? L.F("Rapor kaydedildi: {0}", saved.Path) : ReportNotice;

    internal async Task ExportAsync(string filename)
    {
        if (!CanExport) return;
        // Capture the applied view before returning to the message loop. Further navigation
        // or a new scan cannot change the report being written in the background.
        var report = ReportSnapshot.Capture(this);
        exporting = true; savedReport = null;
        ClearError(); ReportChanged();
        try
        {
            await Task.Run(() => report.Write(filename));
            savedReport = (DateTime.Now, Path.GetFullPath(filename)); ReportsSaved++;
        }
        catch (Exception ex) { if (!disposed) ShowError(L.F("Rapor kaydedilemedi. {0}", PresentationText.FileError(ex))); }
        finally { exporting = false; if (!disposed) ReportChanged(); }
    }

    void ReportChanged() { Notify(nameof(IsExporting)); Notify(nameof(CanExport)); Notify(nameof(ReportNotice)); Notify(nameof(ReportNoticeDetail)); Notify(nameof(CanSwitchLanguage)); Notify(nameof(LanguageHint)); }
}
