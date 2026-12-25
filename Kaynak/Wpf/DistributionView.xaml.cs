using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using YerelDisk.Presentation;

namespace YerelDisk.Wpf;

public partial class DistributionView : UserControl
{
    internal event Action<DistributionSegment>? SelectionRequested;
    internal event Action<DistributionSegment>? NavigationRequested;
    public DistributionView() => InitializeComponent();
    // Focuses the arrow of that folder, else the first one that leads into a folder, so that Enter goes on from there. Without any the
    // chart itself keeps the focus, so that going up again still counts as keyboard use of the chart.
    internal void FocusBar(FolderEntry? folder)
    {
        UpdateLayout();
        var arrows = Bars.Items.OfType<DistributionSegment>().Where(segment => segment.HasFolder && segment.CanEnter).ToArray();
        var target = arrows.FirstOrDefault(segment => ReferenceEquals(segment.Folder, folder)) ?? arrows.FirstOrDefault();
        var arrow = target != null && Bars.ItemContainerGenerator.ContainerFromItem(target) is ContentPresenter bar ? Bars.ItemTemplate.FindName("EnterButton", bar) as Button : null;
        if (arrow == null) { ChartScroll.Focus(); return; }
        arrow.Focus(); arrow.BringIntoView();
    }
    void SelectFolder(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DistributionSegment segment }) SelectionRequested?.Invoke(segment);
    }
    void EnterFolder(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DistributionSegment segment }) NavigationRequested?.Invoke(segment);
    }
}
public sealed class DistributionSelectionConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        => values.Length == 2 && values[0] is FolderEntry && ReferenceEquals(values[0], values[1]);
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
