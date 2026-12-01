using System.Globalization;
namespace DiskAtlas.Core;

public sealed class ScanNode
{
    private readonly string? fullPath;
    private List<ScanNode>? children;

    public ScanNode(string path, bool isDirectory, ScanNode? parent = null)
    {
        fullPath = path;
        // A volume root has no basename.
        Name = System.IO.Path.GetFileName(path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : path;
        IsDirectory = isDirectory;
        Parent = parent;
    }

    internal ScanNode(string name, ScanNode parent, bool isDirectory)
    {
        Name = name;
        Parent = parent;
        IsDirectory = isDirectory;
        if (isDirectory) fullPath = System.IO.Path.Join(parent.Path, name);
    }

    public string Path => fullPath ?? System.IO.Path.Join(Parent!.Path, Name);
    public string Name { get; }
    public bool IsDirectory { get; }
    public ScanNode? Parent { get; }
    public List<ScanNode> Children => children ??= [];
    public long Bytes { get; internal set; }
    public long FileCount { get; internal set; }
    public bool Incomplete { get; internal set; }
    public double? Share => Parent is { Bytes: > 0 } ? (double)Bytes / Parent.Bytes : null;
}

public static class Sizes
{
    private static readonly string[] RussianUnits = ["Б", "КиБ", "МиБ", "ГиБ", "ТиБ", "ПиБ"];
    private static readonly string[] EnglishUnits = ["B", "KiB", "MiB", "GiB", "TiB", "PiB"];

    public static string Format(long bytes, CultureInfo culture)
    {
        var units = culture.TwoLetterISOLanguageName == "ru" ? RussianUnits : EnglishUnits;
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value.ToString("0.##", culture)} {units[unit]}";
    }
}
