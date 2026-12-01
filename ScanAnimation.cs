using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DiskAtlas;

public sealed class ScanAnimation : FrameworkElement
{
    private const int CellsPerTile = 6;
    private const double Spacing = 28;
    private const double TileSize = CellsPerTile * Spacing;
    private static readonly DrawingGroup Tile = CreateTile();
    private Rect viewport;
    private Brush? glow;
    private Brush? fade;

    private static readonly DependencyProperty TravelProperty = DependencyProperty.Register(
        "Travel", typeof(double), typeof(ScanAnimation),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public ScanAnimation()
    {
        IsHitTestVisible = false;
        IsVisibleChanged += VisibilityChanged;
    }

    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible || !SystemParameters.ClientAreaAnimation)
        {
            BeginAnimation(TravelProperty, null);
            return;
        }

        var animation = new DoubleAnimation(0, TileSize, TimeSpan.FromSeconds(7))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        Timeline.SetDesiredFrameRate(animation, 30);
        BeginAnimation(TravelProperty, animation);
    }

    protected override void OnRender(DrawingContext context)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        if (glow is null || viewport.Size != RenderSize)
        {
            viewport = new Rect(RenderSize);
            glow = Gradient(Color.FromArgb(17, 44, 188, 167), 0.62, 0.85, 0);
            fade = Gradient(Colors.Black, 0.55, 0.72, 0.30);
        }

        context.DrawRectangle(glow, null, viewport);
        context.PushClip(new RectangleGeometry(viewport));
        context.PushOpacityMask(fade);

        // Every tile uses the same vector drawing. Shifting by one cell block gives
        // the same on-screen coordinates at both ends of the loop.
        double travel = (double)GetValue(TravelProperty) % TileSize;
        for (double y = -travel; y < ActualHeight; y += TileSize)
        {
            for (double x = -travel; x < ActualWidth; x += TileSize)
            {
                context.PushTransform(new TranslateTransform(x, y));
                context.DrawDrawing(Tile);
                context.Pop();
            }
        }
        context.Pop();
        context.Pop();
    }

    private Brush Gradient(Color centerColor, double radiusX, double radiusY, double centerStop)
    {
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var brush = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = center,
            GradientOrigin = center,
            RadiusX = ActualWidth * radiusX,
            RadiusY = ActualHeight * radiusY
        };
        brush.GradientStops.Add(new GradientStop(centerColor, centerStop));
        centerColor.A = 0;
        brush.GradientStops.Add(new GradientStop(centerColor, 1));
        brush.Freeze();
        return brush;
    }

    private static DrawingGroup CreateTile()
    {
        var dim = new SolidColorBrush(Color.FromRgb(40, 78, 88));
        var medium = new SolidColorBrush(Color.FromRgb(57, 134, 133));
        var bright = new SolidColorBrush(Color.FromRgb(109, 225, 203));
        var rim = new Pen(bright, 1.8);
        var tile = new DrawingGroup();
        using (var context = tile.Open())
        {
            for (int row = 0; row < CellsPerTile; row++)
            {
                for (int column = 0; column < CellsPerTile; column++)
                {
                    double x = (column + 0.5) * Spacing;
                    double y = (row + 0.5) * Spacing;
                    int pattern = (row * 7 + column * 11) % 17;
                    if (pattern is 2 or 13)
                    {
                        context.DrawGeometry(null, rim, Diamond(x, y, 9.5));
                        context.DrawGeometry(bright, null, Diamond(x, y, 3.2));
                    }
                    else
                    {
                        bool accent = pattern % 3 == 0;
                        context.DrawGeometry(accent ? medium : dim, null, Diamond(x, y, accent ? 5.2 : 3.1));
                    }
                }
            }
        }
        tile.Freeze();
        return tile;
    }

    private static Geometry Diamond(double x, double y, double radius)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new Point(x, y - radius), isFilled: true, isClosed: true);
            context.LineTo(new Point(x + radius, y), isStroked: true, isSmoothJoin: false);
            context.LineTo(new Point(x, y + radius), isStroked: true, isSmoothJoin: false);
            context.LineTo(new Point(x - radius, y), isStroked: true, isSmoothJoin: false);
        }
        geometry.Freeze();
        return geometry;
    }
}
