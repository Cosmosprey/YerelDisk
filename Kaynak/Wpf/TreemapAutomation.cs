using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;

namespace YerelDisk.Wpf;

// Windows tells a screen reader nothing about a canvas or a border. The map is told as a list with at most one selected entry, and its
// tiles as the entries. Selecting and opening from there do the same as Space and Enter.
internal sealed class TreemapCanvas : Canvas
{
    protected override AutomationPeer OnCreateAutomationPeer() => new MapPeer(this);

    sealed class MapPeer(TreemapCanvas owner) : FrameworkElementAutomationPeer(owner), ISelectionProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
        protected override string GetClassNameCore() => nameof(TreemapView);
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Selection ? this : base.GetPattern(pattern);
        public bool CanSelectMultiple => false;
        public bool IsSelectionRequired => false;
        public IRawElementProviderSimple[] GetSelection() => [.. ((TreemapCanvas)Owner).Children.OfType<TreemapTileElement>()
            .Where(tile => tile.IsSelected).Select(tile => ProviderFromPeer(CreatePeerForElement(tile)))];
    }
}

internal sealed class TreemapTileElement : Border
{
    // Both are missing on a tile that stands for a group of folders or for the files of the open folder.
    internal Action? Select { get; init; }
    internal Action? Open { get; init; }
    internal bool IsSelected
    {
        get;
        set
        {
            if (field == value) return;
            field = value; (UIElementAutomationPeer.FromElement(this) as TilePeer)?.SelectionChanged(value);
        }
    }
    protected override AutomationPeer OnCreateAutomationPeer() => new TilePeer(this);

    sealed class TilePeer(TreemapTileElement owner) : FrameworkElementAutomationPeer(owner), ISelectionItemProvider, IInvokeProvider
    {
        TreemapTileElement Tile => (TreemapTileElement)Owner;
        protected override AutomationControlType GetAutomationControlTypeCore() => Tile.Select == null ? AutomationControlType.Text : AutomationControlType.ListItem;
        protected override string GetClassNameCore() => nameof(TreemapTileElement);
        // The name already holds the texts that are drawn inside the tile.
        protected override List<AutomationPeer>? GetChildrenCore() => null;
        public override object? GetPattern(PatternInterface pattern) => pattern switch
        {
            PatternInterface.SelectionItem when Tile.Select != null => this,
            PatternInterface.Invoke when Tile.Open != null => this,
            _ => base.GetPattern(pattern)
        };
        public bool IsSelected => Tile.IsSelected;
        public IRawElementProviderSimple? SelectionContainer => Tile.Parent is TreemapCanvas map ? ProviderFromPeer(CreatePeerForElement(map)) : null;
        public void Select() { ThrowIfDisabled(); Tile.Select?.Invoke(); }
        public void AddToSelection() => Select();
        public void RemoveFromSelection() { if (IsSelected) throw new InvalidOperationException(); }
        // Opening replaces the tiles, so the caller gets its answer first.
        public void Invoke() { ThrowIfDisabled(); Tile.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Tile.Open?.Invoke()); }
        void ThrowIfDisabled() { if (!IsEnabled()) throw new ElementNotEnabledException(); }
        internal void SelectionChanged(bool selected)
        {
            RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, !selected, selected);
            if (selected) RaiseAutomationEvent(AutomationEvents.SelectionItemPatternOnElementSelected);
        }
    }
}
