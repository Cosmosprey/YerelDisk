namespace YerelDisk.Presentation;

// What a screen reader says where the screen shows several texts at once.
internal static class SpokenText
{
    internal static string Tile(DistributionSegment segment)
        => string.Join(" · ", segment.Title, segment.Folder is { } folder ? RowValues.Text(folder, "Size") : segment.SizeLabel, segment.ShareLabel);
}
