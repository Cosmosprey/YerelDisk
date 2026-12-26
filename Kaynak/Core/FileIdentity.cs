namespace YerelDisk;

// The one place that decides whether a 64-bit file or folder ID identifies anything.
internal static class FileIdentity
{
    // 0: the file system has no ID. All bits set: ReFS has 128-bit IDs and could not express this one in 64 bits (MS-FSCC 2.1.9).
    // Every such file has the same value, so it must be ignored and never be compared or matched.
    internal static bool IsKnown(ulong id) => id is not (0 or ulong.MaxValue);

    // A file with several names is counted once by its ID. Without one, each name adds the full allocated space again.
    internal static bool SharingUnknown(bool hardLinked, ulong id) => hardLinked && !IsKnown(id);
}

// Identifies a file across all selected roots. A disk that was copied sector by sector has the serial number and the file IDs of the
// original, and only the GUID that Windows gives each volume tells the two apart. Copy is a small number for that GUID: it fits into
// the padding between the other two values, while the GUID itself would make the key of every file half as large again.
internal readonly record struct FileKey(uint Volume, uint Copy, ulong Id) : IComparable<FileKey>
{
    public int CompareTo(FileKey other)
    {
        int order = Volume.CompareTo(other.Volume);
        if (order == 0) order = Copy.CompareTo(other.Copy);
        return order != 0 ? order : Id.CompareTo(other.Id);
    }

    // One copy number per root, in the order of the roots: 0 for the first volume with a serial number, 1 for the next one with the
    // same serial and another GUID. Folders of one volume share a number, so that hard links between them are still recognized. If the
    // GUID of a root is not known, nobody can tell whether it is a copy, and the serial number alone decides for all roots that have it.
    internal static uint[] CopyNumbers(IReadOnlyList<(uint Serial, Guid? Volume)> roots)
    {
        var numbers = new uint[roots.Count];
        for (int i = 0; i < roots.Count; i++)
        {
            var same = roots.Where(root => root.Serial == roots[i].Serial).ToArray();
            if (same.All(root => root.Volume is { } id && id != Guid.Empty))
                numbers[i] = (uint)same.Select(root => root.Volume).Distinct().ToList().IndexOf(roots[i].Volume);
        }
        return numbers;
    }

    // The same numbers, looked up by the path of a folder below one of the roots.
    internal static Func<string, uint> CopyLookup(IReadOnlyList<RefreshRoot> roots)
    {
        uint[] numbers = CopyNumbers(roots.Select(root => (root.Volume, root.VolumeId)).ToArray());
        if (numbers.All(number => number == 0)) return _ => 0;
        return path =>
        {
            for (int i = 0; i < roots.Count; i++) if (RefreshPlanner.Below(path, roots[i].Path)) return numbers[i];
            throw new InvalidDataException(L.T("İndeks aralığı tutarsız."));
        };
    }
}
