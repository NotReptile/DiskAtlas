using DiskAtlas.Core;
using System.Diagnostics;

string fixture = Path.Combine(Path.GetTempPath(), "DiskAtlas-check-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(fixture);
int checks = 0;
long expected = 0;
try
{
    Write("корень.bin", 1024);
    Write("папка/вложенная/данные.bin", 8192);
    Write("папка/ноль.txt", 0);
    Write("hidden.bin", 7);
    File.SetAttributes(Path.Combine(fixture, "hidden.bin"), FileAttributes.Hidden);
    Directory.CreateDirectory(Path.Combine(fixture, "пустая"));
    // Wider and deeper than a UI viewport; includes a >260-character path.
    string deep = string.Join('/', Enumerable.Range(0, 22).Select(i => "вложенная_" + i));
    Write(deep + "/длинный.bin", 33);
    for (int i = 0; i < 1800; i++) Write($"много/{i:D4}.dat", i % 500);

    var scanner = new DiskScanner();
    var full = scanner.Scan(fixture, null, default);
    Check(full.Root.Bytes == expected, "exact total bytes");
    Check(full.Files == 1805 && full.Root.FileCount == full.Files, "exact recursive file count");
    Check(!full.Cancelled && full.Errors == 0 && !full.Root.Incomplete, "complete scan");
    Validate(full.Root);
    Check(full.Root.Children.Single(n => n.Name == "пустая").Bytes == 0, "empty folder retained");
    Check(full.Root.Children.Any(n => n.Name == "hidden.bin"), "hidden file included");

    using var before = new CancellationTokenSource();
    before.Cancel();
    var pre = scanner.Scan(fixture, null, before.Token);
    Check(pre.Cancelled && pre.Root.Incomplete && pre.Root.Bytes == 0, "cancel before scan");

    using var during = new CancellationTokenSource();
    var partial = scanner.Scan(fixture, new ImmediateProgress(_ => during.Cancel()), during.Token);
    Check(partial.Cancelled && partial.Root.Incomplete, "cancel during enumeration");
    Check(partial.Root.Bytes <= full.Root.Bytes && partial.Files < full.Files && partial.Root.FileCount == partial.Files, "partial result consistent");
    Validate(partial.Root);

    // A junction back into the fixture must not recurse. Creation is local and requires no admin.
    if (OperatingSystem.IsWindows())
    {
        string link = Path.Combine(fixture, "loop");
        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("/c"); start.ArgumentList.Add("mklink"); start.ArgumentList.Add("/J"); start.ArgumentList.Add(link); start.ArgumentList.Add(fixture);
        using var process = Process.Start(start)!;
        process.WaitForExit();
        if (process.ExitCode != 0) throw new Exception("Could not create junction fixture: " + process.StandardError.ReadToEnd());
        try
        {
            var linked = scanner.Scan(fixture, null, default);
            Check(linked.SkippedLinks == 1 && linked.Root.Bytes == expected && linked.Root.Incomplete, "junction cycle skipped");
        }
        finally { Directory.Delete(link); }
    }

    var many = full.Root.Children.Single(n => n.Name == "много");
    var tiles = MapLayout.Build(many, 1000, 700);
    Check(tiles.Count == 351 && tiles.Count(t => t.IsGroup) == 1, "map grouping bounded");
    Check(tiles.Sum(t => t.Node.Bytes) == many.Bytes, "map preserves all bytes");
    Check(Math.Abs(tiles.Sum(t => t.Bounds.Width * t.Bounds.Height) - 700000) < 0.001, "map covers available area");
    foreach (var tile in tiles)
    {
        Check(tile.Bounds.X >= 0 && tile.Bounds.Y >= 0 && tile.Bounds.X + tile.Bounds.Width <= 1000.001 && tile.Bounds.Y + tile.Bounds.Height <= 700.001, "map bounds");
        double actual = tile.Bounds.Width * tile.Bounds.Height / 700000;
        Check(Math.Abs(actual - (double)tile.Node.Bytes / many.Bytes) < 1e-8, "map proportional area");
    }
    Check(MapLayout.Build(many, 0, 10).Count == 0, "zero map viewport");
    Console.WriteLine($"PASS: {checks} assertions; {full.Files:N0} files; {full.Root.Bytes:N0} bytes; scan {full.Elapsed.TotalMilliseconds:0.0} ms. Small warm local fixture, not a whole-drive benchmark.");
}
finally
{
    // Only remove the exact fixture created above; never follow a remaining junction.
    string tempRoot = Path.GetFullPath(Path.GetTempPath());
    string target = Path.GetFullPath(fixture);
    if (!target.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(target).StartsWith("DiskAtlas-check-")) throw new Exception("Unsafe cleanup path");
    string link = Path.Combine(target, "loop");
    if (Directory.Exists(link)) Directory.Delete(link);
    Directory.Delete(target, true);
}

void Write(string relative, int length)
{
    string file = Path.Combine(fixture, relative.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllBytes(file, new byte[length]);
    expected += length;
}
void Check(bool condition, string label) { if (!condition) throw new Exception("FAIL: " + label); checks++; }
void Validate(ScanNode node)
{
    if (!node.IsDirectory) return;
    Check(node.Bytes == node.Children.Sum(n => n.Bytes), "directory aggregation: " + node.Name);
    Check(node.FileCount == node.Children.Sum(n => n.FileCount), "directory counts: " + node.Name);
    foreach (var child in node.Children) Validate(child);
}
sealed class ImmediateProgress(Action<ScanProgress> action) : IProgress<ScanProgress>
{
    public void Report(ScanProgress value) => action(value);
}
