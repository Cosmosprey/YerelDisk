using System.Text;
using YerelDisk;

// Claude 1.31.0 (language branch): the language + theme preference file. Only these two values are remembered; start-up never writes;
// every failure is silent; a corrupt file means the defaults; the file never holds a path or scan data.
internal static class Tests
{
    static readonly List<string> log = [];
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); log.Add("PASS " + label); }
    static string[] Listing(string directory) => Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray()!;

    static int Main(string[] args)
    {
        string output = Path.GetFullPath(args[0]); Directory.CreateDirectory(output);
        string fixtures = Path.Combine(output, "own-fixtures"); Directory.CreateDirectory(fixtures);
        try
        {
            // --- memory only
            var none = AppearancePreferences.None();
            none.SetLanguage("en"); none.SetDark(true);
            Check(!none.HasStore && none.Language == "en" && none.Dark && !none.LastWriteFailed, "A preference object without a store keeps the choice in memory and writes nothing");
            none.Reset();
            Check(none.Language == null && !none.Dark, "Reset on a memory-only object returns to the defaults");
            bool rejected = false; try { none.SetLanguage("de"); } catch (ArgumentException) { rejected = true; }
            Check(rejected && none.Language == null, "Only Turkish and English are accepted as a language");

            // --- opening writes nothing
            string store = Path.Combine(fixtures, "ayarlar.json");
            var fresh = AppearancePreferences.Load(store);
            Check(fresh.HasStore && fresh.Language == null && !fresh.Dark && !File.Exists(store) && Listing(fixtures).Length == 0, "Loading a missing file gives the defaults and creates nothing");

            // --- first change writes exactly the two values
            fresh.SetDark(true);
            string json = File.ReadAllText(store, Encoding.UTF8);
            Check(File.Exists(store) && !fresh.LastWriteFailed && Listing(fixtures).SequenceEqual(["ayarlar.json"]) && new FileInfo(store).Length < 200, "Changing the theme writes one small file and leaves no temporary file");
            Check(json.Contains("\"Theme\":\"dark\"") && json.Contains("\"Language\":null") && !json.Contains('\\') && !json.Contains(':' + "\\") && !json.Contains("C:"),
                "The file holds only the version, language and theme: no path or scan data");
            var reread = AppearancePreferences.Load(store);
            Check(reread.Dark && reread.Language == null, "The theme round-trips and the language still follows Windows");
            fresh.SetLanguage("en");
            var both = AppearancePreferences.Load(store);
            Check(both.Dark && both.Language == "en", "A language change keeps the saved theme (values merge)");
            fresh.SetDark(false);
            Check(AppearancePreferences.Load(store) is { Dark: false, Language: "en" }, "Switching the theme back keeps the saved language");

            // --- two windows merge instead of overwriting each other
            var a = AppearancePreferences.Load(store); var b = AppearancePreferences.Load(store);
            a.SetLanguage("tr"); b.SetDark(true);
            Check(AppearancePreferences.Load(store) is { Dark: true, Language: "tr" }, "Two windows each change one value without erasing the other's change");

            // --- reset removes the file
            fresh.Reset();
            Check(!File.Exists(store) && fresh.Language == null && !fresh.Dark && !fresh.LastWriteFailed && Listing(fixtures).Length == 0, "Reset returns to the defaults and removes the preference file");
            fresh.Reset();
            Check(!fresh.LastWriteFailed, "Reset without a file is harmless");

            // --- corrupt and unexpected content means the defaults, never rewritten at load
            string[] bad =
            [
                "{bad", "", "null", "[]", "{\"Version\":2,\"Language\":null,\"Theme\":\"dark\"}", "{\"Version\":1,\"Language\":\"de\",\"Theme\":\"dark\"}",
                "{\"Version\":1,\"Language\":null,\"Theme\":\"blue\"}", "{\"Version\":1,\"Language\":null}", "{\"Version\":1,\"Language\":null,\"Theme\":\"dark\",\"Roots\":[\"C:\\\\\"]}",
                "{\"Version\":1,\"Version\":1,\"Language\":null,\"Theme\":\"dark\"}", "{\"Version\":1,\"Language\":\"en\",\"Theme\":\"dark\"}" + new string(' ', 5000)
            ];
            foreach (string content in bad)
            {
                File.WriteAllText(store, content); byte[] before = File.ReadAllBytes(store);
                var broken = AppearancePreferences.Load(store);
                Check(broken.Language == null && !broken.Dark && File.ReadAllBytes(store).SequenceEqual(before), "Unusable preference content gives the defaults and is left untouched: " + (content.Length > 30 ? content[..30] : content));
            }
            File.WriteAllText(store, "{bad");
            var repair = AppearancePreferences.Load(store); repair.SetDark(true);
            Check(AppearancePreferences.Load(store).Dark && Listing(fixtures).SequenceEqual(["ayarlar.json"]), "A later change replaces a corrupt file with a valid one");
            fresh.Reset();

            // --- what is written again is what the window shows, not the defaults
            fresh.SetDark(true); File.WriteAllText(store, "{bad"); fresh.SetLanguage("en");
            Check(AppearancePreferences.Load(store) is { Dark: true, Language: "en" }, "A language change over a corrupt file keeps the dark theme on the screen");
            File.Delete(store); fresh.SetLanguage("tr");
            Check(AppearancePreferences.Load(store) is { Dark: true, Language: "tr" }, "So does a language change after the file was deleted");
            File.WriteAllText(store, "{bad"); fresh.SetDark(false);
            Check(AppearancePreferences.Load(store) is { Dark: false, Language: "tr" }, "A theme change over a corrupt file keeps the chosen language");
            fresh.Reset();

            // --- silent failures: locked file, missing folder, non-canonical paths
            fresh.SetDark(true);
            using (var held = new FileStream(store, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var locked = AppearancePreferences.Load(store);
                locked.SetLanguage("en");
                Check(locked.Language == "en" && locked.LastWriteFailed && Listing(fixtures).SequenceEqual(["ayarlar.json"]), "A locked file never crashes: the choice stays in memory, no temporary file is left");
            }
            string missing = Path.Combine(fixtures, "no-such-folder", "ayarlar.json");
            var orphan = AppearancePreferences.Load(missing); orphan.SetDark(true);
            Check(orphan.Dark && orphan.LastWriteFailed && !Directory.Exists(Path.GetDirectoryName(missing)), "A missing folder is never created; the choice stays in memory");
            foreach (string path in new[] { "ayarlar.json", @"\\server\share\ayarlar.json", @"C:\x\..\y\ayarlar.json", @"C:\bad:name\ayarlar.json" })
            {
                var odd = AppearancePreferences.Load(path); odd.SetLanguage("en"); odd.Reset();
                Check(odd.Language == null && !odd.Dark, "A non-canonical or non-local path is ignored without an exception: " + path);
            }
            fresh.Reset();

            // --- the file is the application's own: nothing else in the folder is touched
            string neighbour = Path.Combine(fixtures, "other.txt"); File.WriteAllText(neighbour, "keep");
            fresh.SetLanguage("en"); fresh.Reset();
            Check(File.ReadAllText(neighbour) == "keep" && Listing(fixtures).SequenceEqual(["other.txt"]), "Saving and resetting never touch other files in the folder");

            // --- a target that is a folder is never replaced or removed
            Directory.CreateDirectory(store);
            var dir = AppearancePreferences.Load(store); dir.SetDark(true); dir.Reset();
            Check(Directory.Exists(store) && dir.LastWriteFailed, "A folder with the preference file's name is neither replaced nor deleted");
            Directory.Delete(store);

            log.Add($"ALL CHECKS PASSED ({log.Count})");
            File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(log[^1]); return 0;
        }
        catch (Exception ex) { log.Add("FAIL " + ex); File.WriteAllLines(Path.Combine(output, "results.txt"), log); Console.WriteLine(ex); return 1; }
    }
}
