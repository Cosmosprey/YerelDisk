namespace YerelDisk;

// One rule for the question "may this new measurement replace the one on the screen", used by "Remeasure all" and by the full
// fallback of a folder refresh. A partial result is normal for a drive in use, so it is accepted when it says where it is partial
// and no root lost ground. A changed root or disk identity is checked by the callers and always refused.
internal static class ReplacementRules
{
    internal static bool Allows(ScanResult previous, ScanResult next)
    {
        // Changes that nobody can point at would make every folder doubtful.
        if (next.NeedsRetry && next.ChangingFolders.Count == 0) return false;
        // A root that gave nothing last time either is not worse now, as long as another root has something new to show.
        if ((next.Failed || next.ScopeChanged)
            && (next.RootLost || next.UnmeasuredRoots.Count == 0 || !next.UnmeasuredRoots.IsSubsetOf(previous.UnmeasuredRoots)
                || !next.RootPaths.Any(path => Quality(next, path) == 2))) return false;
        return previous.RootPaths.All(path => Quality(next, path) >= Quality(previous, path));
    }

    internal static FolderEntry? RootFolder(ScanResult result, string path)
        => result.Root.Path == path ? result.Root : result.Root.Children.FirstOrDefault(folder => folder.Path == path);

    // 2: measured at least in part, 1: only an older observation is left, 0: nothing is known.
    static int Quality(ScanResult result, string root) => RootFolder(result, root)?.Measurement switch
    {
        MeasurementState.Measured or MeasurementState.Partial => 2,
        MeasurementState.Previous => 1,
        _ => 0
    };
}
