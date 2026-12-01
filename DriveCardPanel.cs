using System.Windows;
using System.Windows.Controls;

namespace DiskAtlas;

public sealed class DriveCardPanel : Panel
{
    private const int CardsPerRow = 4;
    private const double ColumnGap = 10;
    private const double RowGap = 8;

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width)
            ? Math.Min(CardsPerRow, InternalChildren.Count) * 220
            : availableSize.Width;
        return new Size(width, LayoutRows(width, arrange: false));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        LayoutRows(finalSize.Width, arrange: true);
        return finalSize;
    }

    private double LayoutRows(double width, bool arrange)
    {
        double y = 0;
        for (int first = 0; first < InternalChildren.Count; first += CardsPerRow)
        {
            int count = Math.Min(CardsPerRow, InternalChildren.Count - first);
            double gap = count > 1 ? Math.Min(ColumnGap, width / (count - 1)) : 0;
            double cardWidth = (width - gap * (count - 1)) / count;
            double rowHeight = 0;
            for (int i = 0; i < count; i++)
            {
                var card = InternalChildren[first + i];
                if (!arrange) card.Measure(new Size(cardWidth, double.PositiveInfinity));
                rowHeight = Math.Max(rowHeight, card.DesiredSize.Height);
            }
            if (arrange)
                for (int i = 0; i < count; i++)
                    InternalChildren[first + i].Arrange(new Rect(i * (cardWidth + gap), y, cardWidth, rowHeight));
            y += rowHeight;
            if (first + count < InternalChildren.Count) y += RowGap;
        }
        return y;
    }
}
