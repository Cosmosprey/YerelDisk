using System.Globalization;
using System.Diagnostics;

namespace YerelDisk;

// UI-independent formatting and the explicit Explorer action shared by both hosts.
internal static class PresentationText
{
    internal static string Size(long bytes)
    {
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB", "PiB"];
        double number = bytes;
        int unit = 0;
        while (number >= 1024 && unit < units.Length - 1) { number /= 1024; unit++; }
        // Gemini 1.30.3: promote to the next unit when N2 rounding would display 1024.00.
        if (unit > 0 && unit < units.Length - 1 && Math.Round(number, 2, MidpointRounding.AwayFromZero) >= 1024)
        { number /= 1024; unit++; }
        return number.ToString(unit == 0 ? "N0" : "N2", CultureInfo.CurrentCulture) + " " + units[unit];
    }

    // .NET reports these file errors in English in every interface language ("Access to the path is denied."). The application's own
    // exceptions already carry a translated text and Windows answers in its own language, so both pass through.
    internal static string FileError(Exception ex) => ex switch
    {
        FileNotFoundException or DirectoryNotFoundException => L.T("Dosya veya klasör bulunamadı. Konumu denetleyip yeniden deneyin."),
        UnauthorizedAccessException => L.T("Dosyaya erişilemedi. Dosya başka bir programda açık, salt okunur veya bu konuma yazma izni yok olabilir. Başka bir ad ya da konum seçin."),
        IOException { HResult: unchecked((int)0x80070020) or unchecked((int)0x80070021) }
            => L.T("Dosya başka bir programda açık. Programı kapatıp yeniden deneyin ya da başka bir ad seçin."),
        _ => ex.Message
    };

    // Gemini 1.30.3: shared percentage label; keeps lower threshold at 0.001 and avoids rounding <100% shares to %100,0.
    // Claude 1.31.0 (language pilot): the percent sign follows the language ("%12,3" / "12.3%"); thresholds are unchanged.
    internal static string Share(double share)
    {
        string Number(double percent) => percent.ToString("N1", CultureInfo.CurrentCulture);
        return share > 0 && share < 0.001 ? "< " + L.Percent(Number(0.1))
            : share >= 0.9995 && share < 1 ? "> " + L.Percent(Number(99.9))
            : L.Percent(Number(share * 100));
    }

    internal static string Csv(params string[] cells) => Csv(ListSeparator.Default, cells);
    internal static string Csv(char separator, string[] cells) => string.Join(separator, cells.Select(cell =>
    {
        string trimmed = cell.TrimStart();
        bool formula = trimmed.Length > 0 && "=+-@\t\r\n".Contains(trimmed[0]);
        string safe = InsideCell(formula ? "'" + cell : cell, separator);
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }));

    // Quotes keep a cell together only for a reader with the same separator. For any other one the name "a;=1+1;b.txt" falls into three
    // cells and the middle one is a formula, so the sign after a possible separator gets the apostrophe as well. So does the one after a
    // quotation mark: the two marks that stand for it are an empty text in quotes for that reader, and Excel calculates what follows. A
    // space in between is enough for Excel to read text, and names like "Report, -draft.txt" are common, so these stay as they are.
    static string InsideCell(string cell, char separator)
    {
        System.Text.StringBuilder? changed = null; int copied = 0;
        for (int i = 1; i < cell.Length; i++)
        {
            if (cell[i] is not ('=' or '+' or '-' or '@') || !(cell[i - 1] is ';' or ',' or '"' or '\t' or '\r' or '\n' || cell[i - 1] == separator)) continue;
            (changed ??= new(cell.Length + 4)).Append(cell, copied, i - copied).Append('\''); copied = i;
        }
        return changed == null ? cell : changed.Append(cell, copied, cell.Length - copied).ToString();
    }

    internal static ProcessStartInfo Explorer(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.Contains('"') || path.Contains('\0'))
            throw new ArgumentException(L.T("Geçersiz yerel konum."));
        return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
        {
            Arguments = "/select,\"" + path + "\"", UseShellExecute = false
        };
    }
}
