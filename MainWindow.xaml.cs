using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using DiskAtlas.Core;
using Microsoft.Win32;

namespace DiskAtlas;

public partial class MainWindow : Window
{
    private CancellationTokenSource? scanCancellation;
    private ScanNode? current;
    private ScanResult? result;
    private bool busy;
    private int scanVersion;
    private readonly DispatcherTimer driveTimer = new() { Interval = TimeSpan.FromSeconds(20) };
    private readonly Dictionary<string, Button> driveCards = new(StringComparer.OrdinalIgnoreCase);
    private bool refreshingDrives;
    private bool driveRefreshPending;
    private bool closed;
    private UiLanguage ui = UiLanguage.Load();
    private IReadOnlyList<DriveSnapshot> driveSnapshots = [];
    private ScanProgress? latestProgress;
    private string? statusKey;
    private object[] statusValues = [];
    private bool failedScan;
    private static readonly Brush SelectedDriveBackground = new SolidColorBrush(Color.FromRgb(32, 58, 58));

    public MainWindow()
    {
        InitializeComponent();
        Map.Navigate = Navigate;
        Map.Select = node => { FileGrid.SelectedItem = node; FileGrid.ScrollIntoView(node); };
        ApplyLanguage(ui);
        PathBox.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        PathBox.TextChanged += (_, _) => UpdateDriveSelection();
        driveTimer.Tick += async (_, _) => await RefreshDrivesAsync();
        Loaded += async (_, _) => { driveTimer.Start(); await RefreshDrivesAsync(); };
        Activated += async (_, _) => await RefreshDrivesAsync();
        SourceInitialized += (_, _) =>
        {
            int dark = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, sizeof(int));
        };
        Closing += (_, _) => scanCancellation?.Cancel();
        Closed += (_, _) => { closed = true; driveTimer.Stop(); };
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private async Task RefreshDrivesAsync()
    {
        if (closed) return;
        if (refreshingDrives) { driveRefreshPending = true; return; }
        refreshingDrives = true;
        try
        {
            do
            {
                driveRefreshPending = false;
                var snapshots = await Task.Run(DriveSnapshot.ReadAll);
                if (!closed) ApplyDriveSnapshots(snapshots);
            } while (driveRefreshPending && !closed);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { /* Keep the last successful snapshot if reading the drive list fails. */ }
        finally { refreshingDrives = false; }
    }

    private void ApplyDriveSnapshots(IReadOnlyList<DriveSnapshot> snapshots)
    {
        driveSnapshots = snapshots;
        var present = snapshots.Select(d => d.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in driveCards.Keys.Where(p => !present.Contains(p)).ToArray())
        {
            DrivesPanel.Children.Remove(driveCards[path]);
            driveCards.Remove(path);
        }
        foreach (var drive in snapshots)
        {
            if (!driveCards.TryGetValue(drive.Path, out var button))
            {
                var panel = new StackPanel();
                panel.Children.Add(new TextBlock { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                panel.Children.Add(new ProgressBar { Height = 4, Margin = new(0, 10, 0, 8), Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(109, 225, 203)), Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(49, 61, 79)) });
                panel.Children.Add(new TextBlock { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (System.Windows.Media.Brush)FindResource("Muted") });
                string path = drive.Path;
                button = new Button { Content = panel, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(16, 12, 16, 12), Tag = path };
                button.Click += (_, _) => PathBox.Text = path;
                driveCards.Add(path, button);
                DrivesPanel.Children.Add(button);
            }
            var content = (StackPanel)button.Content;
            button.ToolTip = ui.Format("SelectDrive", drive.Path);
            AutomationProperties.SetName(button, (string)button.ToolTip);
            ((TextBlock)content.Children[0]).Text = $"{drive.Path}  {(string.IsNullOrWhiteSpace(drive.Label) ? ui["LocalDrive"] : drive.Label)}";
            var meter = (ProgressBar)content.Children[1];
            meter.Maximum = Math.Max(1, drive.TotalBytes);
            meter.Value = Math.Clamp(drive.TotalBytes - drive.FreeBytes, 0, drive.TotalBytes);
            ((TextBlock)content.Children[2]).Text = ui.Format("DriveFree", FormatSize(drive.FreeBytes), FormatSize(drive.TotalBytes));
        }
        UpdateDriveSelection();
    }

    private void UpdateDriveSelection()
    {
        string entered = PathBox.Text.Trim().Trim('"');
        foreach (var (path, button) in driveCards)
        {
            bool selected = string.Equals(entered, path, StringComparison.OrdinalIgnoreCase);
            if (selected) button.Background = SelectedDriveBackground;
            else button.ClearValue(Control.BackgroundProperty);
            AutomationProperties.SetItemStatus(button, selected ? ui["DriveSelected"] : "");
        }
    }

    private void LanguageClick(object sender, RoutedEventArgs e)
    {
        var choice = ReferenceEquals(sender, EnglishButton) ? UiLanguage.English : UiLanguage.Russian;
        if (ReferenceEquals(choice, ui)) return;
        ApplyLanguage(choice);
        choice.Save();
    }

    private void ApplyLanguage(UiLanguage language)
    {
        ui = language;
        Language = XmlLanguage.GetLanguage(ui.Culture.IetfLanguageTag);
        foreach (string key in ui.Keys) Resources[key] = ui[key];
        EnglishButton.IsChecked = ui == UiLanguage.English;
        RussianButton.IsChecked = ui == UiLanguage.Russian;
        NameColumn.Header = ui["Name"];
        SizeColumn.Header = ui["Size"];
        ShareColumn.Header = ui["Share"];
        SizeColumn.Binding = new Binding(nameof(ScanNode.Bytes)) { Converter = new DisplayConverter(value => FormatSize((long)value)) };
        ShareColumn.Binding = new Binding(nameof(ScanNode.Share)) { Converter = new DisplayConverter(value => value is double share ? share.ToString("P1", ui.Culture) : "—") };
        Map.DisplayLanguage = ui;
        ApplyDriveSnapshots(driveSnapshots);
        RenderStatus();
        RenderMetrics();
        RenderDirectory();
    }

    private string FormatSize(long bytes) => Sizes.Format(bytes, ui.Culture);

    private void SetStatus(string key, params object[] values)
    {
        statusKey = key;
        statusValues = values;
        RenderStatus();
    }

    private void RenderStatus()
    {
        if (statusKey == "ResultSummary" && result is { } finished)
        {
            string title = ui[finished.Cancelled ? "Cancelled" : finished.Root.Incomplete ? "DonePartial" : "Done"];
            StatusText.Text = ui.Format(statusKey, title, finished.Directories, finished.Errors, finished.SkippedLinks);
        }
        else StatusText.Text = statusKey is null ? "" : ui.Format(statusKey, statusValues);
        StatusText.ToolTip = string.IsNullOrEmpty(StatusText.Text) ? null : StatusText.Text;
    }

    private void RenderMetrics()
    {
        if (result is { } finished) Display(finished.Root.Bytes, finished.Files, finished.Elapsed);
        else if (latestProgress is { } p) Display(p.Bytes, p.Files, p.Elapsed);
        else TotalText.Text = FilesText.Text = TimeText.Text = "—";

        void Display(long bytes, long files, TimeSpan time)
        {
            TotalText.Text = FormatSize(bytes);
            FilesText.Text = files.ToString("N0", ui.Culture);
            TimeText.Text = time.TotalMinutes >= 1
                ? ui.Format("MinutesSeconds", (int)time.TotalMinutes, time.Seconds)
                : ui.Format("Seconds", time.TotalSeconds);
        }
    }

    private void RenderDirectory()
    {
        if (current is { } folder)
        {
            ItemsText.Text = $"{ui.Items(folder.Children.Count)} · {FormatSize(folder.Bytes)}";
            var item = FileGrid.SelectedItem as ScanNode ?? folder;
            DetailsText.Text = $"{item.Path} · {FormatSize(item.Bytes)}{(item.Incomplete ? $" · {ui["Incomplete"]}" : "")}";
            DetailsText.ToolTip = DetailsText.Text;
            if (folder.Children.Count == 0)
            {
                EmptyTitle.Text = ui[folder.Incomplete ? "NoData" : "Empty"];
                EmptyDescription.Text = ui[folder.Incomplete ? "NoDataHelp" : "EmptyHelp"];
            }
        }
        else
        {
            ItemsText.Text = "";
            DetailsText.Text = "";
            DetailsText.ToolTip = null;
            if (failedScan)
            {
                EmptyTitle.Text = ui["ReadError"];
                EmptyDescription.Text = ui["ReadErrorHelp"];
            }
        }
    }

    private async void ScanClick(object sender, RoutedEventArgs e) => await StartScan();
    private async void PathKeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter && !busy) await StartScan(); }
    private async void BrowseClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = ui["PickFolder"], Multiselect = false };
        if (picker.ShowDialog(this) == true) { PathBox.Text = picker.FolderName; await StartScan(); }
    }

    private async Task StartScan()
    {
        if (busy) return;
        string path;
        try
        {
            path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(PathBox.Text.Trim().Trim('"')));
            if (!Directory.Exists(path)) { SetStatus("BadPath"); return; }
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        { SetStatus("BadPath"); return; }

        PathBox.Text = path;
        scanCancellation = new();
        var token = scanCancellation.Token;
        int version = ++scanVersion;
        result = null;
        current = null;
        latestProgress = null;
        failedScan = false;
        FileGrid.ItemsSource = null;
        Map.Root = null;
        Breadcrumbs.Children.Clear();
        RenderMetrics();
        SetStatus("Scanning");
        EmptyMessage.Visibility = Visibility.Collapsed;
        EmptyOverlay.Visibility = Visibility.Visible;
        IssuesButton.Visibility = Visibility.Collapsed;
        SetBusy(true);
        RenderDirectory();
        _ = RefreshDrivesAsync();
        TimeSpan lastProgress = TimeSpan.Zero;
        var progress = new Progress<ScanProgress>(p =>
        {
            if (!busy || version != scanVersion || p.Elapsed < lastProgress || result is not null) return;
            lastProgress = p.Elapsed;
            latestProgress = p;
            RenderMetrics();
            if (statusKey != "Stopping") SetStatus("Progress", p.Directories, p.CurrentPath);
        });
        try
        {
            result = await Task.Run(() => new DiskScanner().Scan(path, progress, token));
            RenderMetrics();
            SetStatus("ResultSummary");
            IssuesButton.Visibility = result.Root.Incomplete ? Visibility.Visible : Visibility.Collapsed;
            Navigate(result.Root);
        }
        catch (Exception e)
        {
            if (e is DirectoryNotFoundException) SetStatus("BadPath");
            else SetStatus("ScanError", e.Message);
            failedScan = true;
            EmptyMessage.Visibility = Visibility.Visible;
        }
        finally
        {
            SetBusy(false);
            RenderDirectory();
            scanCancellation.Dispose();
            scanCancellation = null;
            _ = RefreshDrivesAsync();
        }
    }

    private void SetBusy(bool value)
    {
        busy = value;
        ScanButton.IsEnabled = BrowseButton.IsEnabled = PathBox.IsEnabled = DrivesPanel.IsEnabled = !value;
        CancelButton.Visibility = ScanProgressBar.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        ScanMotion.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        CancelButton.IsEnabled = true;
        ExplorerButton.IsEnabled = !value && current is not null;
        UpButton.IsEnabled = !value && current?.Parent is not null;
    }
    private void CancelClick(object sender, RoutedEventArgs e)
    {
        scanCancellation?.Cancel();
        CancelButton.IsEnabled = false;
        SetStatus("Stopping");
    }
    private void Navigate(ScanNode node)
    {
        if (!node.IsDirectory) return;
        current = node;
        var view = new ListCollectionView(node.Children);
        FileGrid.ItemsSource = view;
        // DataGrid resets sort descriptors when ItemsSource changes; apply them afterwards.
        view.SortDescriptions.Clear();
        view.SortDescriptions.Add(new(nameof(ScanNode.Bytes), ListSortDirection.Descending));
        foreach (var column in FileGrid.Columns) column.SortDirection = null;
        FileGrid.Columns[1].SortDirection = ListSortDirection.Descending;
        FileGrid.SelectedItem = null;
        Map.Root = node;
        UpButton.IsEnabled = node.Parent is not null;
        ExplorerButton.IsEnabled = true;
        Breadcrumbs.Children.Clear();
        var ancestors = new Stack<ScanNode>();
        for (ScanNode? p = node; p is not null; p = p.Parent) ancestors.Push(p);
        foreach (var ancestor in ancestors)
        {
            var button = new Button { Content = ancestor.Name, ToolTip = ancestor.Path, Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(0, 0, 4, 0), Background = System.Windows.Media.Brushes.Transparent };
            button.Click += (_, _) => Navigate(ancestor);
            Breadcrumbs.Children.Add(button);
            if (ancestor != node) Breadcrumbs.Children.Add(new TextBlock { Text = "›", VerticalAlignment = VerticalAlignment.Center });
        }
        EmptyOverlay.Visibility = node.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyMessage.Visibility = EmptyOverlay.Visibility;
        RenderDirectory();
    }
    private void UpClick(object sender, RoutedEventArgs e) { if (current?.Parent is { } parent) Navigate(parent); }
    private void GridDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindRow(source) is { Item: ScanNode { IsDirectory: true } node }) Navigate(node);
    }
    private static DataGridRow? FindRow(DependencyObject source)
    {
        while (source is not null)
        {
            if (source is DataGridRow row) return row;
            source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        }
        return null;
    }
    private void GridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && FileGrid.SelectedItem is ScanNode { IsDirectory: true } node) { Navigate(node); e.Handled = true; }
        if (e.Key == Key.Back && current?.Parent is { } parent) { Navigate(parent); e.Handled = true; }
    }
    private void GridSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RenderDirectory();
    }
    private void ExplorerClick(object sender, RoutedEventArgs e)
    {
        string? path = (FileGrid.SelectedItem as ScanNode)?.Path ?? current?.Path;
        if (path is null) return;
        try
        {
            var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
            start.Arguments = $"/select,\"{path}\"";
            Process.Start(start);
        }
        catch (Exception ex) { SetStatus("ExplorerError", ex.Message); }
    }
    private void IssuesClick(object sender, RoutedEventArgs e)
    {
        if (result is null) return;
        string report = ui.Format("IssuesReport", result.Errors, result.SkippedLinks);
        if (result.Cancelled) report += $"\n\n{ui["IssuesStopped"]}";
        if (result.Issues.Count > 0) report += $"\n\n{string.Join("\n", result.Issues.Take(15))}";
        MessageBox.Show(this, report, ui["IssuesTitle"], MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
