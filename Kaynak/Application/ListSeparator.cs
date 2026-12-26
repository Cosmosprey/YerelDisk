using System.Runtime.InteropServices;

namespace YerelDisk;

// The character between the cells of a CSV file. Excel splits a file at the list separator of the Windows region settings, so a report is
// written with that one. .NET does not know it: its culture follows the language of the application, not the settings of the user.
internal static class ListSeparator
{
    internal const char Default = ';';

    internal static char FromWindows()
    {
        var text = new char[16]; int length = GetLocaleInfoEx(null, ListSeparatorField, text, text.Length); // Counts the closing zero.
        return Choose(length > 1 ? new string(text, 0, length - 1) : null);
    }

    // The setting is free text. What can be part of a number or a formula, or belongs to the quotes, cannot separate cells.
    internal static char Choose(string? text) => text is [var one] && (one == '\t' || !char.IsControl(one)) && one != ' '
        && !char.IsLetterOrDigit(one) && !"\"'=+-@.".Contains(one) ? one : Default;

    const uint ListSeparatorField = 0x0000000C; // LOCALE_SLIST
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetLocaleInfoEx(string? locale, uint type, [Out] char[] data, int size);
}
