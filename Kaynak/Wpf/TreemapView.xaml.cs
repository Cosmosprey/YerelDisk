using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YerelDisk.Presentation;

namespace YerelDisk.Wpf;

public partial class TreemapView : UserControl
{
    static readonly Brush[] LightFolderFill = MakeBrushes(["#DCE6FF", "#D4EFEA", "#FDEAC6", "#F8DCE6", "#DAF0DC", "#E7DFFA"]);
    static readonly Brush[] LightFolderBorder = MakeBrushes(["#B4C7F5", "#A4DAD0", "#E8C889", "#E5B4C6", "#A9D9AE", "#C5B4EE"]);
    static readonly Brush LightDirectFill = MakeBrush("#E3E8F2");
    static readonly Brush LightOtherFill = MakeBrush("#ECEFF6");
    static readonly Brush LightFilteredFill = MakeBrush("#F1F4F9");
    static readonly Brush LightNeutralBorder = MakeBrush("#C9D2E3");
    static readonly Brush LightInk = MakeBrush("#1B263F");
    static readonly Brush LightSubtle = MakeBrush("#4E5D78");

    static readonly Brush[] DarkFolderFill = MakeBrushes(["#263C6B", "#1C4948", "#543F1D", "#562B3E", "#224A32", "#3C2F64"]);
    static readonly Brush[] DarkFolderBorder = MakeBrushes(["#3B5A9B", "#2D6F6D", "#7D5F2C", "#82425D", "#35704C", "#5B4894"]);
    static readonly Brush DarkDirectFill = MakeBrush("#2B364C");
    static readonly Brush DarkOtherFill = MakeBrush("#222C3F");
    static readonly Brush DarkFilteredFill = MakeBrush("#1B2333");
    static readonly Brush DarkNeutralBorder = MakeBrush("#3D4B66");
    static readonly Brush DarkInk = MakeBrush("#EFF4FF");
    static readonly Brush DarkSubtle = MakeBrush("#B7C4DC");

    internal event Action<DistributionSegment>? SelectionRequested;
    internal event Action<DistributionSegment>? NavigationRequested;

    TreemapModel model = TreemapModel.Empty;
    TreemapModel? renderedModel;
    double renderedWidth, renderedHeight;
    bool renderedDark;
    object? selectedRow;
    bool dark;

    public TreemapView() => InitializeComponent();

    internal void SetTheme(bool useDark)
    {
        if (dark == useDark && renderedModel != null) return;
        dark = useDark;
        RenderTiles(force: true);
    }

    internal void UpdateModel(TreemapModel next, object? selected)
    {
        bool sameModel = ReferenceEquals(model, next);
        model = next;
        selectedRow = selected;
        if (sameModel && ReferenceEquals(renderedModel, next))
        {
            RefreshSelectionBorders();
            return;
        }
        RenderTiles();
    }

    internal void UpdateSelection(object? selected)
    {
        if (ReferenceEquals(selectedRow, selected)) return;
        selectedRow = selected;
        RefreshSelectionBorders();
    }

    internal IReadOnlyList<TreemapTile> CurrentTiles { get; private set; } = [];

    // Focuses the tile of that folder, else the first one. Without any folder the map itself keeps the focus, so that going up again
    // still counts as keyboard use of the map. Selecting stays a separate step, as in the table.
    internal void FocusTile(FolderEntry? folder)
    {
        UpdateLayout();
        Keyboard.Focus((IInputElement?)TileOf(folder) ?? MapCanvas.Children.OfType<Border>().FirstOrDefault(border => border.Focusable) ?? (IInputElement)MapCanvas);
    }
    Border? TileOf(FolderEntry? folder) => folder == null ? null
        : MapCanvas.Children.OfType<Border>().FirstOrDefault(border => border.Tag is TreemapTile tile && ReferenceEquals(tile.Segment.Folder, folder));

    void CanvasSizeChanged(object sender, SizeChangedEventArgs e) => RenderTiles();

    void RenderTiles(bool force = false)
    {
        double width = MapCanvas.ActualWidth;
        double height = MapCanvas.ActualHeight;
        if (width <= 1 || height <= 1 || model.Tiles.Count == 0)
        {
            if (MapCanvas.Children.Count > 0 || CurrentTiles.Count > 0)
            {
                MapCanvas.Children.Clear();
                CurrentTiles = [];
            }
            renderedModel = null; renderedWidth = 0; renderedHeight = 0;
            return;
        }
        if (!force && ReferenceEquals(renderedModel, model) && renderedDark == dark
            && Math.Abs(renderedWidth - width) < 0.5 && Math.Abs(renderedHeight - height) < 0.5)
        {
            RefreshSelectionBorders();
            return;
        }
        // A new size or theme draws the same folders again with new elements.
        var focused = MapCanvas.IsKeyboardFocusWithin && Keyboard.FocusedElement is Border { Tag: TreemapTile old } ? old.Segment.Folder : null;
        MapCanvas.Children.Clear();
        renderedModel = model; renderedWidth = width; renderedHeight = height; renderedDark = dark;
        var tiles = TreemapLayout.Arrange(model.Tiles, width, height);
        CurrentTiles = tiles;
        var accent = TryFindResource("Accent") as Brush ?? Brushes.RoyalBlue;
        var ink = dark ? DarkInk : LightInk;
        var subtle = dark ? DarkSubtle : LightSubtle;

        // The areas are exact. What is drawn differs from them by the gap, at most 3 units in each direction, and a tile between half a unit
        // and one unit is drawn one unit wide. Below that nothing would be left to see, and the table lists the folder anyway.
        foreach (var tile in tiles)
        {
            var rect = tile.Rect;
            if (rect.Width < 0.5 || rect.Height < 0.5) continue;
            double gap = rect.Width > 6 && rect.Height > 6 ? 1.5 : 0;
            double x = rect.X + gap;
            double y = rect.Y + gap;
            double w = Math.Max(1, rect.Width - gap * 2);
            double h = Math.Max(1, rect.Height - gap * 2);
            bool isSelected = tile.Segment.Folder != null && ReferenceEquals(tile.Segment.Folder, selectedRow);

            var segment = tile.Segment;
            var border = new TreemapTileElement
            {
                Select = segment.HasFolder ? () => SelectionRequested?.Invoke(segment) : null,
                Open = segment.HasFolder && segment.CanEnter ? () => NavigationRequested?.Invoke(segment) : null,
                IsSelected = isSelected,
                Width = w,
                Height = h,
                CornerRadius = new CornerRadius(w >= 14 && h >= 14 ? 5 : 2),
                Background = FillFor(tile.ColorIndex),
                BorderBrush = isSelected ? accent : BorderFor(tile.ColorIndex),
                BorderThickness = new Thickness(isSelected ? 2 : 1),
                SnapsToDevicePixels = true,
                ClipToBounds = true,
                ToolTip = tile.Segment.ToolTip,
                Tag = tile,
                Focusable = tile.Segment.HasFolder,
                Cursor = tile.Segment.HasFolder ? Cursors.Hand : Cursors.Arrow
            };
            AutomationProperties.SetName(border, SpokenText.Tile(segment));

            if (w >= 72 && h >= 42)
            {
                var panel = new StackPanel { Margin = new Thickness(6, 4, 6, 4), IsHitTestVisible = false };
                panel.Children.Add(new TextBlock
                {
                    Text = tile.Segment.Title,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12,
                    Foreground = ink,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                panel.Children.Add(new TextBlock
                {
                    Text = tile.Segment.SizeLabel + " · " + tile.Segment.ShareLabel,
                    FontSize = 11,
                    Foreground = subtle,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 2, 0, 0)
                });
                border.Child = panel;
            }
            else if (w >= 46 && h >= 22)
            {
                border.Child = new TextBlock
                {
                    Text = tile.Segment.Title,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ink,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(5, 3, 5, 2),
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false
                };
            }

            if (segment.HasFolder)
            {
                border.MouseLeftButtonDown += (_, args) =>
                {
                    border.Focus();
                    SelectionRequested?.Invoke(segment);
                    if (args.ClickCount >= 2 && segment.CanEnter) NavigationRequested?.Invoke(segment);
                    args.Handled = true;
                };
                border.PreviewKeyDown += (_, args) =>
                {
                    if (args.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None)
                    {
                        SelectionRequested?.Invoke(segment);
                        args.Handled = true;
                    }
                    if (args.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && segment.CanEnter)
                    {
                        NavigationRequested?.Invoke(segment);
                        args.Handled = true;
                    }
                };
            }

            Canvas.SetLeft(border, x);
            Canvas.SetTop(border, y);
            MapCanvas.Children.Add(border);
        }
        if (TileOf(focused) is { } same) Keyboard.Focus(same);
    }

    void RefreshSelectionBorders()
    {
        var accent = TryFindResource("Accent") as Brush ?? Brushes.RoyalBlue;
        foreach (var child in MapCanvas.Children.OfType<TreemapTileElement>())
        {
            if (child.Tag is not TreemapTile tile) continue;
            bool isSelected = child.IsSelected = tile.Segment.Folder != null && ReferenceEquals(tile.Segment.Folder, selectedRow);
            child.BorderBrush = isSelected ? accent : BorderFor(tile.ColorIndex);
            child.BorderThickness = new Thickness(isSelected ? 2 : 1);
        }
    }

    Brush FillFor(int colorIndex) => colorIndex switch
    {
        >= 0 => (dark ? DarkFolderFill : LightFolderFill)[colorIndex % TreemapLayout.FolderPaletteSize],
        -1 => dark ? DarkDirectFill : LightDirectFill,
        -2 => dark ? DarkOtherFill : LightOtherFill,
        _ => dark ? DarkFilteredFill : LightFilteredFill
    };

    Brush BorderFor(int colorIndex) => colorIndex >= 0
        ? (dark ? DarkFolderBorder : LightFolderBorder)[colorIndex % TreemapLayout.FolderPaletteSize]
        : dark ? DarkNeutralBorder : LightNeutralBorder;

    static Brush MakeBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
    static Brush[] MakeBrushes(string[] hexes) => hexes.Select(MakeBrush).ToArray();
}
