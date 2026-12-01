namespace DiskAtlas.Core;

public readonly record struct MapRect(double X, double Y, double Width, double Height);
public sealed record MapTile(ScanNode Node, MapRect Bounds, int GroupedCount = 0, long LargestGroupedBytes = 0)
{
    public bool IsGroup => GroupedCount > 0;
}

public static class MapLayout
{
    public const int IndividualLimit = 350;

    public static List<MapTile> Build(ScanNode root, double width, double height)
    {
        var result = new List<MapTile>();
        if (width <= 0 || height <= 0) return result;
        var nodes = root.Children.Where(n => n.Bytes > 0).OrderByDescending(n => n.Bytes).ToList();
        ScanNode? group = null;
        int groupedCount = Math.Max(0, nodes.Count - IndividualLimit);
        long largestGroupedBytes = 0;
        if (groupedCount > 0)
        {
            largestGroupedBytes = nodes[IndividualLimit].Bytes;
            group = new ScanNode(string.Empty, false) { Bytes = nodes.Skip(IndividualLimit).Sum(n => n.Bytes) };
            nodes = nodes.Take(IndividualLimit).Append(group).OrderByDescending(n => n.Bytes).ToList();
        }
        if (nodes.Count == 0) return result;
        Split(0, nodes.Count, new(0, 0, width, height), nodes.Sum(n => (double)n.Bytes));
        return result;

        void Split(int start, int count, MapRect area, double total)
        {
            if (count == 1)
            {
                var node = nodes[start];
                result.Add(ReferenceEquals(node, group)
                    ? new(node, area, groupedCount, largestGroupedBytes)
                    : new(node, area));
                return;
            }
            double leftWeight = nodes[start].Bytes;
            int take = 1;
            while (take < count - 1 && leftWeight + nodes[start + take].Bytes <= total / 2)
                leftWeight += nodes[start + take++].Bytes;
            double fraction = leftWeight / total;
            if (area.Width >= area.Height)
            {
                double cut = area.Width * fraction;
                Split(start, take, new(area.X, area.Y, cut, area.Height), leftWeight);
                Split(start + take, count - take, new(area.X + cut, area.Y, area.Width - cut, area.Height), total - leftWeight);
            }
            else
            {
                double cut = area.Height * fraction;
                Split(start, take, new(area.X, area.Y, area.Width, cut), leftWeight);
                Split(start + take, count - take, new(area.X, area.Y + cut, area.Width, area.Height - cut), total - leftWeight);
            }
        }
    }
}
