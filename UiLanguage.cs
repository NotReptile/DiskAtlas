using System.Globalization;
using System.IO;
using System.Windows.Data;

namespace DiskAtlas;

internal sealed class UiLanguage
{
    internal static readonly UiLanguage Russian = new("ru", "ru-RU");
    internal static readonly UiLanguage English = new("en", "en-US");

    private static readonly Dictionary<string, (string Ru, string En)> Strings = new()
    {
        ["ScanPath"] = ("Путь для сканирования", "Scan path"),
        ["ScanPathHelp"] = ("Введите путь к диску или папке и нажмите Enter", "Enter a drive or folder path and press Enter"),
        ["Browse"] = ("Выбрать папку", "Choose folder"),
        ["Scan"] = ("Сканировать", "Scan"),
        ["Stop"] = ("Остановить", "Stop"),
        ["Total"] = ("РАЗМЕР ФАЙЛОВ", "FILE SIZE"),
        ["Files"] = ("НАЙДЕНО ФАЙЛОВ", "FILES FOUND"),
        ["Elapsed"] = ("ВРЕМЯ СКАНИРОВАНИЯ", "SCAN TIME"),
        ["Up"] = ("↑ Назад", "↑ Up"),
        ["Explorer"] = ("В Проводнике ↗", "Open in Explorer ↗"),
        ["Contents"] = ("Содержимое папки", "Folder contents"),
        ["Name"] = ("Название", "Name"),
        ["Size"] = ("Размер", "Size"),
        ["Share"] = ("Доля", "Share"),
        ["Incomplete"] = ("Данные неполные", "Incomplete data"),
        ["IncompleteHint"] = ("Часть содержимого не попала в итог. Причины указаны в «Что пропущено?».", "Some contents are missing from the total. See “What was skipped?” for details."),
        ["Map"] = ("Карта пространства", "Space map"),
        ["MapHelp"] = ("Площадь блока соответствует размеру · Двойной щелчок открывает папку", "Block area represents size · Double-click to open a folder"),
        ["MapEmpty"] = ("Здесь нет файлов с ненулевым размером", "No files with a nonzero size"),
        ["MapGroup"] = ("Объединены элементы после первых {0:N0} по размеру. Полный список слева.", "Items after the {0:N0} largest are grouped. See the full list on the left."),
        ["MapGroupLimit"] = ("Максимальный размер элемента в группе: {0}", "Largest item in this group: {0}"),
        ["Issues"] = ("Что пропущено?", "What was skipped?"),
        ["LocalDrive"] = ("Локальный диск", "Local drive"),
        ["SelectDrive"] = ("Выбрать диск {0}", "Select drive {0}"),
        ["DriveSelected"] = ("Диск выбран", "Drive selected"),
        ["DriveFree"] = ("{0} свободно из {1}", "{0} free of {1}"),
        ["PickFolder"] = ("Выберите папку для анализа", "Choose a folder to scan"),
        ["BadPath"] = ("Папка не найдена или недоступна. Проверьте путь.", "Folder not found or inaccessible. Check the path."),
        ["Scanning"] = ("Сканирование…", "Scanning…"),
        ["Progress"] = ("Папок: {0:N0} · {1}", "Folders: {0:N0} · {1}"),
        ["Stopping"] = ("Останавливаем сканирование…", "Stopping scan…"),
        ["Done"] = ("Готово", "Done"),
        ["DonePartial"] = ("Готово · Есть пропуски", "Done · Some items skipped"),
        ["Cancelled"] = ("Остановлено · Неполные данные", "Stopped · Incomplete results"),
        ["ResultSummary"] = ("{0} · Папок: {1:N0} · Ошибок чтения: {2:N0} · Пропущено ссылок и облачных объектов: {3:N0}",
            "{0} · Folders: {1:N0} · Read errors: {2:N0} · Links and cloud items skipped: {3:N0}"),
        ["ScanError"] = ("Не удалось завершить анализ: {0}", "Could not finish scanning: {0}"),
        ["ReadError"] = ("Не удалось прочитать папку", "Could not read the folder"),
        ["ReadErrorHelp"] = ("Проверьте путь и доступ, затем повторите сканирование.", "Check the path and permissions, then try again."),
        ["NoData"] = ("Данные недоступны", "No accessible data"),
        ["NoDataHelp"] = ("Папка недоступна или сканирование остановлено до её чтения.", "The folder is inaccessible or the scan stopped before reading it."),
        ["Empty"] = ("Папка пуста", "Folder is empty"),
        ["EmptyHelp"] = ("Здесь нет файлов и вложенных папок.", "There are no files or subfolders here."),
        ["ExplorerError"] = ("Не удалось открыть Проводник: {0}", "Could not open File Explorer: {0}"),
        ["IssuesTitle"] = ("Неполные данные", "Incomplete results"),
        ["IssuesReport"] = ("Ошибок чтения: {0:N0}\nПропущено ссылок и облачных объектов: {1:N0}\n\nНедоступные папки, ссылки, точки подключения и облачные заглушки не входят в итог. Жёсткие ссылки считаются по каждому имени. На экране показан логический размер файлов, поэтому он может отличаться от места на диске.",
            "Read errors: {0:N0}\nLinks and cloud items skipped: {1:N0}\n\nInaccessible folders, links, mount points, and cloud placeholders are excluded. Hard links are counted by name. The app shows logical file sizes, which can differ from space used on disk."),
        ["IssuesStopped"] = ("Сканирование остановлено: часть папок могла остаться непрочитанной.", "The scan stopped before it could read every folder."),
        ["MinutesSeconds"] = ("{0} мин {1} с", "{0} min {1} s"),
        ["Seconds"] = ("{0:0.0} с", "{0:0.0} s")
    };

    private UiLanguage(string code, string culture)
    {
        Code = code;
        Culture = CultureInfo.GetCultureInfo(culture);
    }

    internal string Code { get; }
    internal CultureInfo Culture { get; }
    internal IEnumerable<string> Keys => Strings.Keys;
    internal string this[string key] => Code == "en" ? Strings[key].En : Strings[key].Ru;
    internal string Format(string key, params object[] args) => string.Format(Culture, this[key], args);

    internal string Items(long count)
    {
        string noun = Code == "en" ? (count == 1 ? "item" : "items") :
            (count % 100 is >= 11 and <= 14) ? "элементов" :
            (count % 10) switch { 1 => "элемент", >= 2 and <= 4 => "элемента", _ => "элементов" };
        return $"{count.ToString("N0", Culture)} {noun}";
    }

    internal static UiLanguage Load()
    {
        try { return File.ReadAllText(SettingsPath()).Trim() == English.Code ? English : Russian; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Russian; }
    }

    internal void Save()
    {
        try
        {
            string path = SettingsPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, Code);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Session choice still applies. */ }
    }

    private static string SettingsPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiskAtlas", "language.txt");
}

internal sealed class DisplayConverter(Func<object, string> format) : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => format(value);
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
