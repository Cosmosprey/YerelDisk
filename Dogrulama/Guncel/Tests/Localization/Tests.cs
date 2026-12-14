using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using YerelDisk;
using YerelDisk.Presentation;

// Claude 1.31.0 (language pilot): parity between the Turkish source text, the code that asks for it and the
// embedded English catalog. Turkish stays the default and must read exactly as before.
internal static class LocalizationTests
{
    static readonly List<string> log = [];
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }
    static void Empty(List<string> offenders, string label)
        => Check(offenders.Count == 0, offenders.Count == 0 ? label : label + " — " + offenders.Count + " sorun: " + string.Join(" | ", offenders.Take(6)));

    const string TurkishLetters = "çğıöşüÇĞİÖŞÜ";
    // English values may carry Turkish letters only where the Turkish word is the point.
    static readonly HashSet<string> TurkishAllowed = ["Change the interface language (Türkçe / English)"];
    static readonly Regex MarkerUse = new(@"\{(\d+)\?[^{}~]*~[^{}]*\}", RegexOptions.CultureInvariant);
    // "{0:N0} warnings" / "{1} excluded paths": a count placeholder followed by up to three words ending in a plural noun; fractions ("3/5 folders") are exempt.
    static readonly Regex CountedPlural = new(@"(?<!/)(?<!/ )\{\d+(?::N0)?\} (?:[A-Za-z\-]+ ){0,3}?(?:warnings|roots|folders|files|paths|records|exclusions|workers|keys|subfolders|differences|streams|names|locations|measurements|refreshes|remeasurements|rounds|areas|items|bytes|hints)\b", RegexOptions.CultureInvariant);
    static readonly Regex Placeholder = new(@"\{(\d+)(?:[:,][^}]*)?\}", RegexOptions.CultureInvariant);
    const string Lit = @"""((?:[^""\\\r\n]|\\.)*)""";
    static readonly Regex CallT = new(@"\bL\.T\(\s*" + Lit, RegexOptions.CultureInvariant);
    static readonly Regex CallF = new(@"\bL\.F\(\s*" + Lit, RegexOptions.CultureInvariant);
    static readonly Regex CallP = new(@"\bL\.P\(\s*[^,()""]+\s*,\s*" + Lit, RegexOptions.CultureInvariant);
    static readonly Regex CallC = new(@"\bL\.C\(\s*" + Lit + @"\s*,\s*" + Lit, RegexOptions.CultureInvariant);
    static readonly Regex CallK = new(@"\bL\.K\(\s*" + Lit + @"\s*,\s*" + Lit, RegexOptions.CultureInvariant);
    // Only the TEMPLATE argument must be a plain literal; interpolated values after it are ordinary arguments of L.F.
    static readonly Regex Interpolated = new(@"\bL\.[TF]\(\s*\$""|\bL\.[CK]\(\s*""(?:[^""\\]|\\.)*""\s*,\s*\$""|\bL\.P\([^,()]+,\s*\$""", RegexOptions.CultureInvariant);
    static readonly Regex AnyLiteral = new(Lit, RegexOptions.CultureInvariant);
    static readonly Regex XamlLoc = new(@"\{local:Loc\s+'((?:[^'\\]|\\.)*)'(?:\s*,\s*Context='((?:[^'\\]|\\.)*)')?\s*\}", RegexOptions.CultureInvariant);
    // Common Turkish words written without Turkish letters (the letters themselves are checked separately).
    static readonly Regex TurkishWord = new(@"\b(dosya|boyut|tarama|konum|bilinmiyor|deneysel|kayit|secim|olcum|uyari|veya|icin|alan|liste|klasor|hata|elle|silme|silmeyin|hedefli|yenileme|bekleme|saniye|sayfa|grafik|verileri|tekrar|indirilebilir|kontrol|nedir|neyi|bilmiyoruz|evet|sistem|kurulum|verisi|oturumda|kayda|eklendi|kaydedildi|inceleme|notu)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // Files that pass Turkish keys to a helper which translates them once (sort / column tables, the stable note keys); anywhere else a literal must be wrapped at the call.
    static readonly HashSet<string> HelperWrapped = ["ResultQuery.cs", "MainWindow.xaml.cs", "WorkspaceViewModel.cs"];
    static readonly Regex IdentifierLike = new(@"[-_.\\/:]", RegexOptions.CultureInvariant); // rule ids, paths, file names, registry keys
    // The literal is the argument of an L call (template, or the text after a context / id), or the context / id literal itself.
    static readonly Regex WrappedPrefix = new(@"(?:\bL\.[TFP]\($|\bL\.P\([^,()""]+,$|\bL\.[CK]\($|\bL\.[CK]\(\s*""(?:[^""\\]|\\.)*""\s*,$)", RegexOptions.CultureInvariant);
    static readonly Regex XamlText =new(@"\b(?:Content|Text|ToolTip|AutomationProperties\.Name|Header)=""([^""{][^""]*)""", RegexOptions.CultureInvariant);

    static string FindSourceRoot(string start)
    {
        for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Kaynak", "Core", "Localization", "en.json"))) return Path.Combine(dir.FullName, "Kaynak");
        throw new InvalidOperationException("Kaynak klasörü bulunamadı: " + start);
    }
    static string Unescape(string value)
    {
        var text = new StringBuilder();
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i + 1 >= value.Length) { text.Append(value[i]); continue; }
            char next = value[++i];
            switch (next)
            {
                case 'n': text.Append('\n'); break;
                case 'r': text.Append('\r'); break;
                case 't': text.Append('\t'); break;
                case '0': text.Append('\0'); break;
                case 'u' when i + 4 < value.Length: text.Append((char)Convert.ToInt32(value.Substring(i + 1, 4), 16)); i += 4; break;
                default: text.Append(next); break;
            }
        }
        return text.ToString();
    }
    static IEnumerable<string> SourceFiles(string root, string pattern)
        => Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
            .Where(path => !path.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase) && !path.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase));
    static HashSet<string> Indexes(string text) => Placeholder.Matches(text).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    static int Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        try
        {
            Run(FindSourceRoot(output));
            log.Add($"ALL CHECKS PASSED ({log.Count(s => s.StartsWith("PASS ", StringComparison.Ordinal))})");
            File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); return 0;
        }
        catch (Exception ex) { log.Add("FAIL " + ex); File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(ex); return 1; }
        finally { L.Use("tr"); }
    }

    static void Run(string source)
    {
        var entries = L.EnglishEntries().ToList();
        Check(entries.Count > 100 && entries.All(e => e.Value.Length > 0), "The embedded English catalog loads and has no empty value");

        // --- catalog quality
        var placeholders = new List<string>(); var dryRun = new List<string>(); var turkish = new List<string>();
        var edges = new List<string>(); var filters = new List<string>(); var markers = new List<string>(); var unmarkedPlurals = new List<string>();
        static string Edge(string s) => s[..(s.Length - s.TrimStart().Length)] + "•" + s[s.TrimEnd().Length..];
        foreach (var (kind, scope, key, value) in entries)
        {
            if (kind != "K")
            {
                // Leading / trailing spaces and line breaks are part of the key (fragments are joined by code); the English text must keep them.
                bool filter = key.Contains('|');
                foreach (string part in filter ? [value] : value.Split('|'))
                    if (Edge(part) != Edge(key)) edges.Add(key.Length > 40 ? key[..40] : key);
                // A file-dialog filter is "description|pattern"; only the description is translated.
                if (filter && (!value.Contains('|') || key[(key.LastIndexOf('|') + 1)..] != value[(value.LastIndexOf('|') + 1)..])) filters.Add(key.Length > 40 ? key[..40] : key);
                var expected = Indexes(key);
                foreach (string part in value.Split('|'))
                    if (!Indexes(part).SetEquals(expected) && (value.Contains('|') || part == value)) placeholders.Add(key.Length > 40 ? key[..40] : key);
            }
            foreach (string part in value.Split('|'))
            {
                foreach (object sample in MarkerUse.IsMatch(part) ? new object[] { "x", 1, 5 } : new object[] { "x" }) // numbers only where a count marker needs them (dates and times take no integers)
                {
                    var args = Enumerable.Repeat(sample, 12).ToArray();
                    try { _ = string.Format(CultureInfo.GetCultureInfo("en-US"), L.ResolvePlurals(part, args), args); } catch (FormatException) { dryRun.Add(part.Length > 40 ? part[..40] : part); }
                }
            }
            if (value.IndexOfAny(TurkishLetters.ToCharArray()) >= 0 && !TurkishAllowed.Contains(value)) turkish.Add(value.Length > 40 ? value[..40] : value);
            if (kind != "K")
            {
                // A count-dependent marker may only name an argument the Turkish key also has, and never appears in a Turkish key.
                var expectedIndexes = Indexes(key);
                foreach (Match m in MarkerUse.Matches(value)) if (!expectedIndexes.Contains(m.Groups[1].Value)) markers.Add(key.Length > 40 ? key[..40] : key);
                if (MarkerUse.IsMatch(key)) markers.Add("Turkish key: " + (key.Length > 40 ? key[..40] : key));
                // "{n} warnings" without a marker reads "1 warnings". L.P pairs ("one|other") and file-dialog filters are exempt.
                if (!value.Contains('|')) foreach (Match m in CountedPlural.Matches(value)) unmarkedPlurals.Add(m.Value.Trim() + " in " + (key.Length > 40 ? key[..40] : key));
            }
        }
        Empty(placeholders, "Every English value keeps exactly the placeholders of its Turkish key");
        Empty(edges, "Every English value keeps the leading and trailing spaces / line breaks of its Turkish key");
        Empty(filters, "File-dialog filters keep their pattern part unchanged");
        Empty(dryRun, "Every English template survives string.Format with synthetic arguments (including a count of exactly one)");
        Empty(markers, "Count markers {i?one~other} name only arguments of their Turkish key and never appear in a Turkish key");
        Empty(unmarkedPlurals, "No English template writes a plural noun after a count without a count marker");
        Empty(turkish, "English values contain no Turkish letters (except the language-name label)");

        // --- code and XAML against the catalog
        var strings = entries.Where(e => e.Kind == "T").ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal);
        var contexts = entries.Where(e => e.Kind == "C").GroupBy(e => e.Scope).ToDictionary(g => g.Key, g => g.Select(e => e.Key).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        var ids = entries.Where(e => e.Kind == "K").Select(e => e.Scope).ToHashSet(StringComparer.Ordinal);
        var missing = new List<string>(); var interpolated = new List<string>(); var known = new HashSet<string>(StringComparer.Ordinal);
        var unwrapped = new List<string>(); var catalogKeys = entries.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in SourceFiles(source, "*.cs"))
        {
            string text = File.ReadAllText(file); string name = Path.GetFileName(file);
            foreach (Match m in AnyLiteral.Matches(text)) known.Add(Unescape(m.Groups[1].Value));
            if (name == "Localization.cs") continue; // its header comment shows example calls; the helper itself asks for no text
            // A Turkish-looking literal that is neither handed to an L call nor a catalog key is text the user would see untranslated.
            foreach (Match m in AnyLiteral.Matches(text))
            {
                string value = Unescape(m.Groups[1].Value);
                if ((catalogKeys.Contains(value) && HelperWrapped.Contains(name)) || !(value.IndexOfAny(TurkishLetters.ToCharArray()) >= 0 || (TurkishWord.IsMatch(value) && !IdentifierLike.IsMatch(value)))) continue;
                int lineStart = text.LastIndexOf('\n', m.Index) + 1;
                if (text.AsSpan(lineStart, m.Index - lineStart).Contains("//".AsSpan(), StringComparison.Ordinal)) continue; // inside a comment
                string before = text[Math.Max(0, m.Index - 160)..m.Index].TrimEnd().TrimEnd('$', '@').TrimEnd();
                if (WrappedPrefix.IsMatch(before)) continue;
                unwrapped.Add(name + ": " + (value.Length > 40 ? value[..40] : value));
            }
            foreach (Match m in Interpolated.Matches(text)) interpolated.Add(name);
            foreach (Regex call in new[] { CallT, CallF, CallP })
                foreach (Match m in call.Matches(text))
                    if (!strings.ContainsKey(Unescape(m.Groups[1].Value))) missing.Add(name + ": " + Unescape(m.Groups[1].Value));
            foreach (Match m in CallC.Matches(text))
                if (!contexts.TryGetValue(Unescape(m.Groups[1].Value), out var set) || !set.Contains(Unescape(m.Groups[2].Value))) missing.Add(name + ": " + Unescape(m.Groups[1].Value) + "/" + Unescape(m.Groups[2].Value));
            foreach (Match m in CallK.Matches(text))
            {
                usedIds.Add(Unescape(m.Groups[1].Value));
                if (!ids.Contains(Unescape(m.Groups[1].Value))) missing.Add(name + ": id " + Unescape(m.Groups[1].Value));
            }
        }
        var xamlUnbound = new List<string>();
        foreach (string file in SourceFiles(source, "*.xaml"))
        {
            string text = File.ReadAllText(file); string name = Path.GetFileName(file);
            foreach (Match m in XamlLoc.Matches(text))
            {
                string key = Unescape(m.Groups[1].Value); known.Add(key);
                bool ok = m.Groups[2].Success ? contexts.TryGetValue(Unescape(m.Groups[2].Value), out var set) && set.Contains(key) : strings.ContainsKey(key);
                if (!ok) missing.Add(name + ": " + key);
            }
            // Plain text left in a localizable attribute: only symbols, the brand, the version card and the language label may stay.
            foreach (Match m in XamlText.Matches(text))
            {
                string value = m.Groups[1].Value;
                if (!Regex.IsMatch(value, "[A-Za-z]") || value.StartsWith("YerelDisk", StringComparison.Ordinal) || value.Contains("&#", StringComparison.Ordinal) || value == "TR / EN") continue;
                xamlUnbound.Add(name + ": " + (value.Length > 40 ? value[..40] : value));
            }
        }
        Empty(missing, "Every L.T / L.F / L.P / L.C / L.K literal and XAML Loc text has an English catalog entry");
        Empty(interpolated, "No L call receives an interpolated string (use L.F with a complete template)");
        Empty(xamlUnbound, "No XAML file has plain localizable text left outside the Loc extension");
        Empty(unwrapped, "No Turkish-looking literal in code is shown without L.T / L.F / L.P / L.C / L.K (ASCII-only Turkish words included)");
        var orphans = entries.Where(e => e.Kind != "K" && !known.Contains(e.Key)).Select(e => e.Key.Length > 40 ? e.Key[..40] : e.Key).ToList();
        orphans.AddRange(ids.Where(id => !usedIds.Contains(id)).Select(id => "id " + id));
        Empty(orphans, "No catalog entry is orphaned (every Turkish key still exists in the source)");

        // --- behaviour
        Check(L.Language == "tr" && L.T("Klasörler") == "Klasörler" && L.F("{0} klasör", 3) == "3 klasör" && L.Culture.Name == "tr-TR", "Turkish is the default and returns the source text unchanged");
        Check(L.Detect(CultureInfo.GetCultureInfo("tr-TR")) == "tr" && L.Detect(CultureInfo.GetCultureInfo("en-GB")) == "en" && L.Detect(CultureInfo.GetCultureInfo("de-DE")) == "en",
            "Windows display language picks Turkish for Turkish and English for every other language");
        try { L.Use("xx"); Check(false, "Unsupported language is rejected"); } catch (ArgumentException) { log.Add("PASS Unsupported language is rejected"); }
        Check(L.P(3, " · sonraki taramada {0} hariç tutma") == " · sonraki taramada 3 hariç tutma", "Turkish plural helper keeps the single Turkish template");

        using var model = new WorkspaceViewModel(new FakeService());
        string[] turkishSamples = [PresentationText.Share(0.0004), PresentationText.Share(0.123), PresentationText.Share(0.9996), model.Title, model.ScanActionLabel, model.RootsLabel,
            new ViewQuery(WorkspaceView.Folders, null, "", false, 0, 0, "Size", true).SortDescription];
        Check(turkishSamples.SequenceEqual(["< %0,1", "%12,3", "> %99,9", "Alan nerede kullanılıyor?", "Yeni tam tarama", "Henüz bir konum seçilmedi", "Boyut · azalan"]),
            "Turkish text, percent and sort descriptions read exactly as before");

        // The "manual deletion" warning is decided from the rule, not from translated text: every rule / kind / risk combination must show it as often in English as in Turkish.
        var guidanceCases = new List<ReviewCandidate>();
        foreach (var kind in new[] { ReviewKind.Protected, ReviewKind.Conditional })
            foreach (string rule in new[] { "WINDOWS-OLD", "PACKAGE-CACHE", "WINDOWS-INSTALLER", "WINDOWS-COMPONENTS", "CRASH-DUMPS", "UNKNOWN-RULE" })
                foreach (var risk in new[] { FileDataRisk.None, FileDataRisk.VirtualDisk | FileDataRisk.Mail })
                    guidanceCases.Add(new(@"C:\example\item", 1, 1, 1, "category", "Medium", rule, "reason", "advice", false, kind,
                        new ReviewEvidence(ReviewMatchKind.KnownLocation, @"C:\example\item", risk, risk == FileDataRisk.None ? 0 : 2)));
        int[] turkishWarnings = guidanceCases.Select(c => Regex.Matches(ReviewGuidance.Details(c), @"Elle silme\.").Count).ToArray();
        string systemLanguage = L.Detect(); // before any L.Use: the Windows display language
        L.ClearMissingKeys();
        L.Use("en");
        try
        {
            Check(L.Detect() == systemLanguage && L.Detect(CultureInfo.GetCultureInfo("tr-TR")) == "tr", "Detecting the Windows language is not changed by choosing English");
            Check(CultureInfo.CurrentCulture.Name == "en-US" && L.Culture.Name == "en-US", "English selects the en-US culture pair");
            Check(PresentationText.Share(0.0004) == "< 0.1%" && PresentationText.Share(0.123) == "12.3%" && PresentationText.Share(0.9996) == "> 99.9%" && PresentationText.Share(1.0) == "100.0%",
                "English writes the percent sign last and keeps the 0.1% / 99.9% boundaries");
            Check(new ViewQuery(WorkspaceView.Folders, null, "", false, 0, 0, "Size", true).SortDescription == "Size · descending"
                && new ViewQuery(WorkspaceView.Files, null, "", false, 0, 0, "Allocated", false).SortDescription == "Allocated space · ascending",
                "Sort descriptions are one English template per direction");
            Check(model.Title == "Where is the space used?" && model.ScanActionLabel == "New full scan" && model.RootsLabel == "No location selected yet", "Application texts follow the selected language");
            model.Roots.Add(@"C:\a"); model.Roots.Add(@"D:\b"); model.Exclusions.Add(@"C:\a\skip");
            Check(model.RootsLabel == "2 folders selected · you can edit the list · 1 exclusion for the next scan", "English singular after a count of one");
            model.Exclusions.Add(@"C:\a\skip2");
            Check(model.RootsLabel.EndsWith("· 2 exclusions for the next scan", StringComparison.Ordinal), "English plural after a larger count");
            Check(L.P(1, " · sonraki taramada {0} hariç tutma") == " · 1 exclusion for the next scan" && L.P(5, " · sonraki taramada {0} hariç tutma") == " · 5 exclusions for the next scan", "Plural helper picks singular only for exactly one");
            Check(L.F("{0} kök · {1:N0} uyarı · {2:N0} eksik ölçüm", 1, 1, 1) == "1 root · 1 warning · 1 missing measurement"
                && L.F("{0} kök · {1:N0} uyarı · {2:N0} eksik ölçüm", 2, 0, 1234) == "2 roots · 0 warnings · 1,234 missing measurements"
                && L.F("{0} kök · {1:N0} uyarı · {2:N0} eksik ölçüm", 1L, 2, 1) == "1 root · 2 warnings · 1 missing measurement",
                "Counts agree with their nouns in English: one is singular, zero and many are plural, each placeholder on its own");
            string excluded = " {0} yol bilerek hariç tutuldu; toplamlar bunları içermez.\nHariç tutulan yollar (varlıkları / boyutları ölçülmedi):\n";
            Check(L.F(excluded, 1).StartsWith(" 1 path was deliberately excluded; totals do not include it.", StringComparison.Ordinal)
                && L.F(excluded, 3).StartsWith(" 3 paths were deliberately excluded; totals do not include them.", StringComparison.Ordinal), "Verbs and pronouns agree with the count in English");
            Empty(L.MissingKeys.ToList(), "No key was looked up without an English entry while the English texts above were produced");
            int[] englishWarnings = guidanceCases.Select(c => Regex.Matches(ReviewGuidance.Details(c), @"Do not delete manually\.").Count).ToArray();
            Check(turkishWarnings.SequenceEqual(englishWarnings) && turkishWarnings.Contains(0) && turkishWarnings.Contains(1) && turkishWarnings.Contains(2),
                "The manual-deletion warning appears as often in English as in Turkish for every rule, kind and file-risk combination: " + string.Join("", turkishWarnings) + " / " + string.Join("", englishWarnings));
            Check(ReviewGuidance.Details(guidanceCases[0]).Contains("manually", StringComparison.Ordinal) && ReviewGuidance.Inspection(guidanceCases[0]).Contains("Additional review note:", StringComparison.Ordinal),
                "Review guidance and the inspection heading are English");
        }
        finally { L.Use("tr"); }
        Check(L.Detect() == systemLanguage, "Detecting the Windows language is not changed by choosing Turkish either");
        Check(model.Title == "Alan nerede kullanılıyor?" && PresentationText.Share(0.123) == "%12,3" && CultureInfo.CurrentCulture.Name == "tr-TR", "Switching back restores Turkish text and the Turkish culture");
    }

    sealed class FakeService : IScanService
    {
        public string[] NormalizeRoots(IEnumerable<string> paths) => paths.ToArray();
        public Task<ScanOutcome> ScanAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken token) => throw new NotSupportedException();
    }
}
