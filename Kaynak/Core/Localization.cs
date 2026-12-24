using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace YerelDisk;

// Claude 1.31.0 (language pilot, branch dil-ingilizce): the Turkish source text IS the key, so Turkish
// behaviour and every existing test stay unchanged. English comes from one catalog embedded in this
// assembly (Localization/en.json); it is never fetched from anywhere. A missing English entry falls back
// to the Turkish text and is recorded in MissingKeys so tests can fail on untranslated strings.
//   L.T("Klasörler")                      plain text
//   L.C("Aç", "Durum")                    same Turkish word, different meaning: context + text
//   L.K("Rule.HF-HUB.Purpose", "…")       long prose: a stable id survives later edits of the Turkish
//   L.F("{0} klasör seçildi", n)          one complete template; never build sentences with "+"
//   L.P(n, "{0} dosya")                   English value is "one|other" ("{0} file|{0} files")
internal static class L
{
    internal const string ResourceName = "YerelDisk.en.json";
    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    static readonly Lazy<Catalog> english = new(LoadEnglish);
    static readonly ConcurrentDictionary<string, byte> missing = new(StringComparer.Ordinal);
    static volatile bool useEnglish;
    static volatile CultureInfo culture = CultureInfo.GetCultureInfo("tr-TR");
    // The Windows display language as it was before the first L.Use (Use overwrites CurrentUICulture). Detect() must keep answering
    // "what does Windows use" in every language, or "back to the Windows language" would compare the chosen language with itself.
    static readonly CultureInfo systemUi = CultureInfo.CurrentUICulture;

    internal static string Language => useEnglish ? "en" : "tr";
    // One culture pair per language (tr-TR or en-US): numbers, percent, dates and sort order all follow it. Search does not: it has to find
    // English and Turkish names in both interface languages.
    internal static CultureInfo Culture => culture;

    internal static void Use(string language)
    {
        if (language is not ("tr" or "en")) throw new ArgumentException("Desteklenen diller: tr, en.", nameof(language));
        useEnglish = language == "en";
        culture = CultureInfo.GetCultureInfo(useEnglish ? "en-US" : "tr-TR");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        if (useEnglish) _ = english.Value; // fail early when the embedded catalog is missing or damaged
    }

    // Windows UI language decides the first choice; the user can switch inside the application.
    internal static string Detect(CultureInfo? ui = null)
        => string.Equals((ui ?? systemUi).TwoLetterISOLanguageName, "tr", StringComparison.OrdinalIgnoreCase) ? "tr" : "en";

    internal static string T(string turkish)
        => !useEnglish ? turkish : english.Value.Strings.TryGetValue(turkish, out string? value) ? value : Miss("T", turkish);

    internal static string C(string context, string turkish)
        => !useEnglish ? turkish
            : english.Value.Contexts.TryGetValue(context, out var map) && map.TryGetValue(turkish, out string? value) ? value : Miss("C:" + context, turkish);

    internal static string K(string id, string turkish)
        => !useEnglish ? turkish : english.Value.Ids.TryGetValue(id, out string? value) ? value : Miss("K:" + id, turkish);

    internal static string F(string turkishFormat, params object?[] args) => string.Format(culture, useEnglish ? ResolvePlurals(T(turkishFormat), args) : T(turkishFormat), args);

    // English values may carry count-dependent text for ANY placeholder: "{i?one~other}" is replaced by "one" when argument i is exactly 1,
    // otherwise by "other" ("{0:N0} warning{0?~s}", "{1?was~were}"). Turkish needs none of it, so the Turkish key never contains a marker.
    static readonly System.Text.RegularExpressions.Regex PluralMarker = new(@"\{(\d+)\?([^{}~]*)~([^{}]*)\}", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    internal static string ResolvePlurals(string template, object?[] args)
        => template.Contains('?', StringComparison.Ordinal)
            ? PluralMarker.Replace(template, m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) is var index && index < args.Length && IsOne(args[index]) ? m.Groups[2].Value : m.Groups[3].Value)
            : template;
    static bool IsOne(object? value) => value switch
    {
        int n => n == 1, long n => n == 1, short n => n == 1, byte n => n == 1, uint n => n == 1, ulong n => n == 1, ushort n => n == 1,
        double n => n == 1, float n => n == 1, decimal n => n == 1, _ => false
    };

    // English catalog value: "singular|plural" (selected when the count is exactly 1). Turkish keeps one form.
    internal static string P(long count, string turkishFormat)
    {
        string text = T(turkishFormat);
        if (useEnglish)
        {
            int bar = text.IndexOf('|', StringComparison.Ordinal);
            if (bar >= 0) text = count == 1 ? text[..bar] : text[(bar + 1)..];
        }
        return string.Format(culture, text, count);
    }

    // Turkish writes the sign first ("%12,3"), English last ("12.3%").
    internal static string Percent(string number) => useEnglish ? number + "%" : "%" + number;

    internal static IReadOnlyCollection<string> MissingKeys => missing.Keys.ToArray();
    internal static void ClearMissingKeys() => missing.Clear();

    // For the parity tests: every catalog row as (kind, context-or-id, Turkish key, English value).
    internal static IEnumerable<(string Kind, string Scope, string Key, string Value)> EnglishEntries()
    {
        var catalog = english.Value;
        foreach (var pair in catalog.Strings) yield return ("T", "", pair.Key, pair.Value);
        foreach (var context in catalog.Contexts)
            foreach (var pair in context.Value) yield return ("C", context.Key, pair.Key, pair.Value);
        foreach (var pair in catalog.Ids) yield return ("K", pair.Key, "", pair.Value);
    }

    static string Miss(string kind, string turkish)
    {
        missing.TryAdd(kind + "|" + turkish, 0);
        return turkish;
    }

    static Catalog LoadEnglish()
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("İngilizce dil kataloğu derlemede bulunamadı.");
        var file = JsonSerializer.Deserialize<CatalogFile>(stream, Json) ?? throw new InvalidDataException("İngilizce dil kataloğu boş.");
        return new(file.Strings ?? [], file.Contexts ?? [], file.Ids ?? []);
    }

    sealed record Catalog(Dictionary<string, string> Strings, Dictionary<string, Dictionary<string, string>> Contexts, Dictionary<string, string> Ids);
    sealed record CatalogFile(Dictionary<string, string>? Strings, Dictionary<string, Dictionary<string, string>>? Contexts, Dictionary<string, string>? Ids);
}
