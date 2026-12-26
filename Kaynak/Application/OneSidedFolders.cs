namespace YerelDisk;

// The large folders that only one of two measurements has, where the other one read their parent only in part. Their own size is
// known, but not whether they existed at the other time, so there is no difference that could be ranked with the verified ones.
// InLatest: the latest measurement has them (newly seen); otherwise only the reference has them (no longer seen).
internal sealed record OneSidedFolders(bool InLatest, int Count, long Bytes, IReadOnlyList<FolderChange> Largest, long UnlistedBytes)
{
    internal const long MinimumBytes = 100L * 1024 * 1024;
    internal const int Limit = 20;

    internal static OneSidedFolders From(List<FolderChange> found, bool inLatest)
    {
        var ordered = found.OrderByDescending(Size).ThenBy(folder => folder.Path, StringComparer.Ordinal).ToArray();
        return new(inLatest, ordered.Length, Total(ordered), ordered.Take(Limit).ToArray(), Total(ordered.Skip(Limit)));
    }

    internal static long Size(FolderChange folder) => folder.After ?? folder.Before ?? 0;

    // Nothing bounds the sum of the sizes in a damaged file.
    static long Total(IEnumerable<FolderChange> folders)
        => folders.Aggregate(0L, (total, folder) => Size(folder) > long.MaxValue - total ? long.MaxValue : total + Size(folder));
}
