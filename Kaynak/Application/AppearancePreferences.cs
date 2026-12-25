using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace YerelDisk;

// Claude 1.31.0 (language branch): the ONLY two things remembered between runs are the interface language and the colour theme.
// The file never holds a folder path, scan data, measurement or cache; profiles and reference measurements stay opt-in and separate.
//   * Nothing is written at start-up. A write happens only when the user changes the language or the theme (or resets the settings).
//   * Same safety line as ScanProfiles: canonical local path, handle based open without following links, cloud / recall attributes
//     refused, temporary file + atomic replace, no-follow check before a delete.
//   * Every failure (locked, unwritable, unreadable, corrupt JSON) is silent: the session simply continues in memory with the defaults
//     (Windows display language + light theme).
internal sealed class AppearancePreferences
{
    internal const int MaxStoreBytes = 4096;
    static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 4, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false
    };
    readonly string? storagePath;
    AppearancePreferences(string? path) { storagePath = path; }

    // "tr" / "en"; null follows the Windows display language.
    internal string? Language { get; private set; }
    internal bool Dark { get; private set; }
    internal bool HasStore => storagePath != null;
    // True when the last save / reset could not be written or removed (the choice still holds for this session).
    internal bool LastWriteFailed { get; private set; }

    // Memory only: nothing is ever read or written. Used by tests and by windows created without a store.
    internal static AppearancePreferences None() => new(null);
    internal static AppearancePreferences LoadDefault()
    {
        string directory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Load(directory.Length == 0 ? null : Path.Combine(directory, "YerelDisk-ayarlar.json"));
    }
    // Reads only; never writes, never throws. A missing, unreadable or corrupt file gives the defaults.
    internal static AppearancePreferences Load(string? path)
    {
        var preferences = new AppearancePreferences(path);
        if (path == null) return preferences;
        try
        {
            string store = StorePath(path);
            var saved = Locked(store, () => ReadSaved(store));
            if (saved != null) { preferences.Language = saved.Language; preferences.Dark = saved.Theme == "dark"; }
        }
        catch (Exception ex) when (StoreError(ex)) { }
        return preferences;
    }

    internal void SetLanguage(string language)
    {
        if (language is not ("tr" or "en")) throw new ArgumentException("language");
        Language = language; Persist(saved => saved with { Language = language });
    }
    internal void SetDark(bool dark)
    {
        Dark = dark; Persist(saved => saved with { Theme = dark ? "dark" : "light" });
    }
    // Back to the defaults and the file removed (when it is this application's regular file).
    internal void Reset()
    {
        Language = null; Dark = false; LastWriteFailed = false;
        if (storagePath == null) return;
        try
        {
            string path = StorePath(storagePath);
            Locked(path, () => { if (CanDeleteSaved(path)) File.Delete(path); return 0; });
        }
        catch (Exception ex) when (StoreError(ex)) { LastWriteFailed = true; }
    }

    // Merge with whatever is on disk (another window may have changed the other value), then replace atomically.
    void Persist(Func<SavedPreferences, SavedPreferences> change)
    {
        LastWriteFailed = false;
        if (storagePath == null) return;
        try
        {
            string path = StorePath(storagePath);
            Locked(path, () =>
            {
                SavedPreferences? current = null;
                try { current = ReadSaved(path); } catch (Exception ex) when (StoreError(ex)) { } // a corrupt file is simply replaced
                WriteSaved(path, change(current ?? new(1, Language, Dark ? "dark" : "light"))); // What the window shows, not the defaults.
                return 0;
            });
        }
        catch (Exception ex) when (StoreError(ex)) { LastWriteFailed = true; }
    }

    static string StorePath(string? path)
    {
        if (!FolderMeasurements.IsLocalPath(path) || Path.GetFullPath(path!) != path) throw new InvalidDataException();
        DiskScanner.ValidateRoot(Path.GetDirectoryName(path!)!); return path!;
    }
    static T Locked<T>(string path, Func<T> action)
    {
        string name = "YerelDisk-Appearance-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
        using var mutex = new Mutex(false, name); bool acquired;
        try { acquired = mutex.WaitOne(750); } catch (AbandonedMutexException) { acquired = true; }
        if (!acquired) throw new IOException("busy");
        try { return action(); } finally { mutex.ReleaseMutex(); }
    }
    static bool CanDeleteSaved(string path)
    {
        using var directory = NativeDirectory.OpenRoot(Path.GetDirectoryName(path)!, false);
        try
        {
            using var handle = directory.OpenFileForRead(Path.GetFileName(path));
            if ((NativeMetadata.Attributes(handle) & (FileAttributes.Directory | FileAttributes.ReparsePoint | NativeDirectory.CloudFlags)) != 0) throw new InvalidDataException();
            directory.VerifyBinding(Path.GetDirectoryName(path)!); directory.EnsureRootLocation();
            return true;
        }
        catch (NativePathException ex) when (ex.NativeError is 2 or 3) { return false; }
    }
    static SavedPreferences? ReadSaved(string path)
    {
        using var directory = NativeDirectory.OpenRoot(Path.GetDirectoryName(path)!, false);
        try
        {
            using var handle = directory.OpenFileForRead(Path.GetFileName(path));
            if ((NativeMetadata.Attributes(handle) & (FileAttributes.Directory | FileAttributes.ReparsePoint | NativeDirectory.CloudFlags)) != 0) throw new InvalidDataException();
            directory.EnsureRootLocation();
            using var stream = new FileStream(handle, FileAccess.Read);
            if (stream.Length is <= 0 or > MaxStoreBytes) throw new InvalidDataException();
            byte[] bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException();
            var saved = JsonSerializer.Deserialize<SavedPreferences>(bytes, Json) ?? throw new InvalidDataException();
            if (saved.Version != 1 || saved.Language is not (null or "tr" or "en") || saved.Theme is not ("light" or "dark")) throw new InvalidDataException();
            directory.VerifyBinding(Path.GetDirectoryName(path)!); directory.EnsureRootLocation();
            return saved;
        }
        catch (NativePathException ex) when (ex.NativeError is 2 or 3) { return null; }
    }
    static void WriteSaved(string path, SavedPreferences saved)
    {
        using var memory = new MemoryStream();
        using (var capped = new FolderMeasurements.CappedOutput(memory, MaxStoreBytes)) JsonSerializer.Serialize(capped, saved, Json);
        // A failed save never truncates the old file: write a temporary file next to it, then replace.
        using var directory = NativeDirectory.OpenRoot(Path.GetDirectoryName(path)!, false);
        directory.EnsureRootLocation();
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, ".yereldisk-ayarlar-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool created = false;
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { created = true; memory.Position = 0; memory.CopyTo(file); file.Flush(true); }
            // An existing target that is a link, a folder or a cloud placeholder is never replaced.
            _ = CanDeleteSaved(path); // also covers a dangling link; a missing file simply answers false
            directory.VerifyBinding(Path.GetDirectoryName(path)!); directory.EnsureRootLocation();
            File.Move(temporary, path, overwrite: true); created = false;
        }
        finally { if (created) File.Delete(temporary); }
    }
    static bool StoreError(Exception ex) => ex is IOException or UnauthorizedAccessException or ArgumentException
        or NotSupportedException or System.Security.SecurityException or JsonException or InvalidDataException or NativePathException;

    internal sealed record SavedPreferences(int Version, string? Language, string Theme);
}
