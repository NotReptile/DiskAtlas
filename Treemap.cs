using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DiskAtlas.Core;

namespace DiskAtlas;

public sealed class Treemap : FrameworkElement
{
    private static readonly Color[] Palette = [Color.FromRgb(53, 125, 135), Color.FromRgb(77, 107, 163), Color.FromRgb(108, 89, 157), Color.FromRgb(42, 130, 110), Color.FromRgb(151, 104, 64), Color.FromRgb(147, 79, 110), Color.FromRgb(70, 118, 149)];
    private List<MapTile> tiles = [];
    private bool layoutDirty = true;
    private MapTile? hovered;
    private ScanNode? root;
    private readonly Popup hoverPopup;
    private readonly DispatcherTimer hoverDelay = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly TextBlock hoverTitle = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock hoverSize = new() { Margin = new Thickness(0, 3, 0, 0) };
    private readonly TextBlock hoverDescription = new() { Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    private UiLanguage ui = UiLanguage.Russian;

    public Action<ScanNode>? Navigate { get; set; }
    public Action<ScanNode>? Select { get; set; }
    public ScanNode? Root { get => root; set { root = value; InvalidateMap(); } }
    internal UiLanguage DisplayLanguage
    {
        set
        {
            ui = value;
            if (hoverPopup.IsOpen && hovered is { } tile) SetPopupText(tile);
            InvalidateVisual();
        }
    }

    public Treemap()
    {
        ClipToBounds = true;
        Focusable = false; // Equivalent keyboard navigation is available in the file list.
        var text = new StackPanel();
        text.Children.Add(hoverTitle);
        text.Children.Add(hoverSize);
        text.Children.Add(hoverDescription);
        hoverPopup = new Popup
        {
            AllowsTransparency = true,
            IsHitTestVisible = false,
            Placement = PlacementMode.RelativePoint,
            PlacementTarget = this,
            Child = new Border
            {
                IsHitTestVisible = false,
                MaxWidth = 390,
                Background = new SolidColorBrush(Color.FromRgb(32, 44, 62)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(77, 97, 122)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(11, 8, 11, 9),
                Child = text
            }
        };
        hoverTitle.Foreground = hoverSize.Foreground = Brushes.WhiteSmoke;
        hoverDescription.Foreground = new SolidColorBrush(Color.FromRgb(186, 200, 220));
        hoverDelay.Tick += (_, _) => OpenHover();
        MouseEnter += (_, e) => UpdateHover(e.GetPosition(this));
        MouseMove += (_, e) => UpdateHover(e.GetPosition(this));
        MouseLeave += (_, _) => ChangeHover(null);
        IsVisibleChanged += (_, _) => { if (!IsVisible) ChangeHover(null); };
        Unloaded += (_, _) => ChangeHover(null);
        MouseLeftButtonDown += (_, e) =>
        {
            if (FindTile(e.GetPosition(this)) is not { IsGroup: false } tile) return;
            Select?.Invoke(tile.Node);
            if (e.ClickCount == 2 && tile.Node.IsDirectory) Navigate?.Invoke(tile.Node);
        };
        SizeChanged += (_, _) => InvalidateMap();
    }

    private void InvalidateMap()
    {
        layoutDirty = true;
        ChangeHover(null);
        InvalidateVisual();
    }

    private MapTile? FindTile(Point point) => layoutDirty ? null : tiles.FirstOrDefault(t => Contains(t.Bounds, point));

    private void UpdateHover(Point point) => ChangeHover(FindTile(point));

    private void ChangeHover(MapTile? tile)
    {
        if (ReferenceEquals(tile, hovered)) return;
        hovered = tile;
        hoverDelay.Stop();
        hoverPopup.IsOpen = false;
        Cursor = tile is { IsGroup: false, Node.IsDirectory: true } ? Cursors.Hand : Cursors.Arrow;
        if (tile is not null) hoverDelay.Start();
        InvalidateVisual();
    }

    private void OpenHover()
    {
        hoverDelay.Stop();
        if (!IsVisible || !IsMouseOver || hovered is not { } tile) return;
        var point = Mouse.GetPosition(this);
        if (!ReferenceEquals(tile, FindTile(point))) { UpdateHover(point); return; }
        SetPopupText(tile);
        hoverPopup.HorizontalOffset = point.X + 12;
        hoverPopup.VerticalOffset = point.Y + 18;
        hoverPopup.IsOpen = true;
    }

    private void SetPopupText(MapTile tile)
    {
        hoverTitle.Text = TileName(tile);
        hoverSize.Text = Sizes.Format(tile.Node.Bytes, ui.Culture);
        hoverDescription.Text = tile.IsGroup
            ? $"{ui.Format("MapGroup", MapLayout.IndividualLimit)}\n{ui.Format("MapGroupLimit", Sizes.Format(tile.LargestGroupedBytes, ui.Culture))}"
            : tile.Node.Path;
    }

    private string TileName(MapTile tile) => tile.IsGroup ? ui.Items(tile.GroupedCount) : tile.Node.Name;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (layoutDirty)
        {
            tiles = Root is null ? [] : MapLayout.Build(Root, ActualWidth, ActualHeight);
            layoutDirty = false;
            if (IsMouseOver)
                Dispatcher.BeginInvoke(() => { if (IsMouseOver) UpdateHover(Mouse.GetPosition(this)); }, DispatcherPriority.Input);
        }
        if (tiles.Count == 0) { DrawText(dc, ui["MapEmpty"], new Rect(12, 20, Math.Max(1, ActualWidth - 24), 80), 14, Brushes.LightSlateGray); return; }
        foreach (var tile in tiles)
        {
            var b = tile.Bounds;
            if (b.Width <= 0 || b.Height <= 0) continue;
            double gap = Math.Min(1.5, Math.Min(b.Width, b.Height) * 0.125);
            var rect = new Rect(b.X + gap, b.Y + gap, b.Width - 2 * gap, b.Height - 2 * gap);
            uint hash = 2166136261;
            foreach (char c in tile.Node.Name) hash = (hash ^ c) * 16777619;
            var brush = new SolidColorBrush(tile.IsGroup ? Color.FromRgb(65, 87, 107) : Palette[hash % Palette.Length]);
            bool active = hovered?.Node == tile.Node;
            dc.DrawRoundedRectangle(brush, active ? new Pen(new SolidColorBrush(Color.FromRgb(177, 255, 235)), 2) : null, rect, 5, 5);
            if (rect.Width > 64 && rect.Height > 43)
            {
                dc.PushClip(new RectangleGeometry(rect));
                DrawText(dc, TileName(tile), new Rect(rect.X + 10, rect.Y + 9, Math.Max(1, rect.Width - 20), 22), 13, Brushes.White);
                DrawText(dc, Sizes.Format(tile.Node.Bytes, ui.Culture), new Rect(rect.X + 10, rect.Y + 31, Math.Max(1, rect.Width - 20), 20), 12, new SolidColorBrush(Color.FromRgb(219, 235, 242)));
                dc.Pop();
            }
        }
    }

    private void DrawText(DrawingContext dc, string text, Rect area, double size, Brush brush)
    {
        var formatted = new FormattedText(text, ui.Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = area.Width, MaxTextHeight = area.Height, Trimming = TextTrimming.CharacterEllipsis };
        dc.DrawText(formatted, area.TopLeft);
    }
    private static bool Contains(MapRect b, Point p) => p.X >= b.X && p.X <= b.X + b.Width && p.Y >= b.Y && p.Y <= b.Y + b.Height;
}
