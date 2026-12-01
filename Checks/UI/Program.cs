using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DiskAtlas;
using DiskAtlas.Core;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        string fixture = Path.Combine(Path.GetTempPath(), "DiskAtlas-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(fixture, "nested"));
        try
        {
            File.WriteAllBytes(Path.Combine(fixture, "small"), new byte[1]);
            File.WriteAllBytes(Path.Combine(fixture, "large"), new byte[100]);
            File.WriteAllBytes(Path.Combine(fixture, "nested", "first-small"), new byte[2]);
            File.WriteAllBytes(Path.Combine(fixture, "nested", "last-large"), new byte[200]);
            var result = new DiskScanner().Scan(fixture, null, default);
            var app = new App();
            app.InitializeComponent();
            var window = new MainWindow(); // Component test only: never show a window or inject input.
            var navigate = typeof(MainWindow).GetMethod("Navigate", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var grid = (DataGrid)window.FindName("FileGrid");
            var details = (TextBlock)window.FindName("DetailsText");
            navigate.Invoke(window, [result.Root]);
            VerifyOrder(grid, ["nested", "large", "small"]);
            var view = (ListCollectionView)grid.ItemsSource;
            view.SortDescriptions.Clear();
            view.SortDescriptions.Add(new(nameof(ScanNode.Name), ListSortDirection.Ascending));
            grid.SelectedIndex = 0;
            var nested = result.Root.Children.Single(n => n.Name == "nested");
            navigate.Invoke(window, [nested]);
            VerifyOrder(grid, ["last-large", "first-small"]);
            if (grid.SelectedItem is not null) throw new Exception("Navigation retained a stale selection");
            if (!details.Text.StartsWith(nested.Path)) throw new Exception("Navigation details show a different item");
            if (!((Button)window.FindName("UpButton")).IsEnabled) throw new Exception("Parent navigation disabled");
            navigate.Invoke(window, [result.Root]);
            VerifyOrder(grid, ["nested", "large", "small"]);
            if (((Button)window.FindName("UpButton")).IsEnabled) throw new Exception("Root parent navigation enabled");
            if (((System.Windows.Media.SolidColorBrush)window.Background).Color.R != 17) throw new Exception("Dark window background missing");
            VerifyDriveRefresh(window);
            VerifyDriveLayout();
            VerifyAnimationLoop();
            if (window.Icon is not System.Windows.Media.Imaging.BitmapSource icon || icon.PixelWidth < 16) throw new Exception("Application icon resource missing");
            window.Close();
            app.Shutdown();
            Console.WriteLine("PASS: WPF components — navigation, drive refresh, 1/2/4/5/6/8-card layouts, pixel-identical animation seam, embedded window icon.");
        }
        finally
        {
            string target = Path.GetFullPath(fixture);
            if (!target.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(target).StartsWith("DiskAtlas-ui-")) throw new Exception("Unsafe fixture path");
            Directory.Delete(target, true);
        }
    }
    private static void VerifyOrder(DataGrid grid, string[] expected)
    {
        string[] names = grid.Items.Cast<ScanNode>().Select(n => n.Name).ToArray();
        if (!names.SequenceEqual(expected)) throw new Exception("Wrong sort: " + string.Join(", ", names));
    }

    private static void VerifyDriveRefresh(MainWindow window)
    {
        var apply = typeof(MainWindow).GetMethod("ApplyDriveSnapshots", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var panel = (DriveCardPanel)window.FindName("DrivesPanel");
        apply.Invoke(window, [new DriveSnapshot[] { new("X:\\", "Before", 1000, 100), new("Y:\\", "Removable", 500, 50) }]);
        var card = (Button)panel.Children[0];
        var content = (StackPanel)card.Content;
        var path = (TextBox)window.FindName("PathBox");
        card.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        if (path.Text != "X:\\" || !((Button)window.FindName("ScanButton")).IsEnabled)
            throw new Exception("Clicking a drive did not just select its path");
        var meter = (ProgressBar)content.Children[1];
        if (meter.Maximum != 1000 || meter.Value != 900) throw new Exception("Initial drive capacity wrong");
        // More free space after deletion and a changed volume label must update the same card.
        apply.Invoke(window, [new DriveSnapshot[] { new("X:\\", "After", 2000, 1500) }]);
        if (panel.Children.Count != 1 || !ReferenceEquals(panel.Children[0], card)) throw new Exception("Refresh recreated the card or retained a disconnected drive");
        if (meter.Maximum != 2000 || meter.Value != 500) throw new Exception("Usage bar did not refresh");
        if (!((TextBlock)content.Children[0]).Text.Contains("After")) throw new Exception("Drive label stale");
        var switchLanguage = typeof(MainWindow).GetMethod("ApplyLanguage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var field = typeof(MainWindow).GetField("ui", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var languageType = field.FieldType;
        var languageFlags = BindingFlags.Static | BindingFlags.NonPublic;
        var russian = languageType.GetField("Russian", languageFlags)!.GetValue(null)!;
        var english = languageType.GetField("English", languageFlags)!.GetValue(null)!;
        var grid = (DataGrid)window.FindName("FileGrid");
        var contents = grid.ItemsSource;
        grid.SelectedIndex = 0;
        var selection = grid.SelectedItem;
        Apply(english, "Scan", "Incomplete data", "KiB free of");
        Apply(russian, "Сканировать", "Данные неполные", "КиБ свободно из");

        void Apply(object language, string action, string incomplete, string freeSpace)
        {
            switchLanguage.Invoke(window, [language]);
            if (!ReferenceEquals(contents, grid.ItemsSource) || !ReferenceEquals(selection, grid.SelectedItem))
                throw new Exception("Switching language replaced the scan view or selection");
            if (!Equals(((Button)window.FindName("ScanButton")).Content, action) ||
                grid.Columns.Count != 3 || !Equals(window.Resources["Incomplete"], incomplete) ||
                !((TextBlock)content.Children[2]).Text.Contains(freeSpace))
                throw new Exception("Language switch did not update existing controls");
        }

    }

    private static void VerifyDriveLayout()
    {
        const double width = 997;
        foreach (int total in new[] { 1, 2, 4, 5, 6, 8 })
        {
            var cards = new DriveCardPanel();
            for (int i = 0; i < total; i++)
                cards.Children.Add(new Border { Height = 30 });
            cards.Measure(new Size(width, double.PositiveInfinity));
            cards.Arrange(new Rect(0, 0, width, cards.DesiredSize.Height));
            for (int first = 0; first < total; first += 4)
            {
                int count = Math.Min(4, total - first);
                var leading = LayoutInformation.GetLayoutSlot((FrameworkElement)cards.Children[first]);
                var trailing = LayoutInformation.GetLayoutSlot((FrameworkElement)cards.Children[first + count - 1]);
                if (Math.Abs(leading.X) > 0.001 || Math.Abs(trailing.Right - width) > 0.001 ||
                    Math.Abs(leading.Width - trailing.Width) > 0.001 || leading.Y != first / 4 * 38 || trailing.Y != leading.Y)
                    throw new Exception($"Incorrect drive card layout for {total} drives");
            }
        }
    }

    private static void VerifyAnimationLoop()
    {
        const int width = 481, height = 233;
        var animation = new ScanAnimation();
        animation.Measure(new Size(width, height));
        animation.Arrange(new Rect(0, 0, width, height));
        animation.UpdateLayout();
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var travel = (DependencyProperty)typeof(ScanAnimation).GetField("TravelProperty", flags)!.GetValue(null)!;
        double period = (double)typeof(ScanAnimation).GetField("TileSize", flags)!.GetRawConstantValue()!;
        byte[] first = Render(0);
        if (first.SequenceEqual(Render(14))) throw new Exception("Animation frame does not move");
        if (!first.SequenceEqual(Render(period))) throw new Exception("Animation jumps at the loop boundary");
        long acrossBoundary = Difference(Render(period - 0.5), Render(0.5));
        long duringCycle = Difference(Render(40), Render(41));
        if (acrossBoundary > duringCycle * 2)
            throw new Exception($"Animation frame jump at seam: {acrossBoundary} vs {duringCycle} during cycle");

        byte[] Render(double offset)
        {
            animation.SetValue(travel, offset);
            animation.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(animation);
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }

        static long Difference(byte[] a, byte[] b) =>
            a.Zip(b, (left, right) => (long)Math.Abs(left - right)).Sum();
    }
}
