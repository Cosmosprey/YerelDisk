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
