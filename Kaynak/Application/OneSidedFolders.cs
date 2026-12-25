namespace YerelDisk;

// The large folders that only one of two measurements has, where the other one read their parent only in part. Their own size is
// known, but not whether they existed at the other time, so there is no difference that could be ranked with the verified ones.
internal sealed record OneSidedFolders(int Count, long Bytes, IReadOnlyList<FolderChange> Largest)
{
    internal const long MinimumBytes = 100L * 1024 * 1024;
    internal const int Limit = 20;

    internal static OneSidedFolders From(List<FolderChange> found)
    {
        long total = 0;
        // Nothing bounds the sum of the sizes in a damaged file.
        foreach (var folder in found) total = Size(folder) > long.MaxValue - total ? long.MaxValue : total + Size(folder);
        return new(found.Count, total,
            found.OrderByDescending(Size).ThenBy(folder => folder.Path, StringComparer.Ordinal).Take(Limit).ToArray());
    }

    static long Size(FolderChange folder) => folder.After ?? folder.Before ?? 0;
}
