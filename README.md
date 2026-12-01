# DiskAtlas

[English](#english) · [Русский](#русский) · [Download / Скачать](https://github.com/NotReptile/DiskAtlas/releases/latest)

## English

DiskAtlas is a Windows disk space analyzer. It ranks files and folders by size and shows an interactive map so you can see what takes up space. Scans run locally and read file metadata. The app needs no account, has no telemetry, and does not modify the files it scans.

![DiskAtlas displaying a sample library in English](docs/screenshots/diskatlas-en.png)

*The screenshot uses fictional disks and files.*

1. Download the Windows x64 ZIP from [Releases](https://github.com/NotReptile/DiskAtlas/releases/latest), extract it, and run `DiskAtlas.exe`. The ZIP includes the .NET runtime.
2. Select a drive card and press **Scan**. You can also choose a folder or enter a path. Double-click a folder in the list or on the map to open it. **Stop** keeps the results collected so far.
3. Switch between **English** and **Русский** using the buttons at the bottom of the window.

The map displays the 350 largest items individually and groups the rest. The list shows every item that the scan found. Sizes are logical file lengths, which can differ from space used on disk. Inaccessible folders, links and cloud placeholders can leave gaps in the totals. **What was skipped?** shows the details.

## Русский

DiskAtlas анализирует диски и папки в Windows. Он сортирует содержимое по размеру и показывает интерактивную карту, на которой сразу видно, что занимает больше всего места. Анализ выполняется локально по метаданным. Приложение не требует аккаунта, не собирает телеметрию и не меняет анализируемые файлы.

![DiskAtlas показывает демонстрационную папку на русском языке](docs/screenshots/diskatlas-ru.png)

*На скриншоте вымышленные диски и файлы.*

1. Скачайте ZIP для Windows x64 в разделе [Релизы](https://github.com/NotReptile/DiskAtlas/releases/latest), распакуйте архив и запустите `DiskAtlas.exe`. Среда .NET уже включена.
2. Выберите карточку диска и нажмите **Сканировать**. Также можно выбрать папку или ввести путь. Двойной щелчок по папке в списке или на карте открывает её. Кнопка **Остановить** сохраняет найденное к этому моменту.
3. Переключайте язык кнопками **English** и **Русский** внизу окна.

Карта отдельно показывает 350 самых крупных элементов и объединяет остальные. В списке видны все найденные элементы. Размеры файлов могут отличаться от реально занятого места на диске. Недоступные папки, ссылки и облачные заглушки пропускаются. Подробности есть в меню **Что пропущено?**.

## Build from source / Сборка из исходников

Windows and the .NET 10 SDK are required. / Нужны Windows и .NET 10 SDK.

```powershell
dotnet build DiskAtlas.csproj -c Release
dotnet run --project Checks -c Release
dotnet run --project Checks/UI -c Release
dotnet publish DiskAtlas.csproj -c Release -r win-x64 --self-contained true -o release/app
```

The app uses WPF. Scans use up to four workers on drives that Windows reports as having no seek penalty. Other drives use one worker.

Приложение написано на WPF. Оно использует до четырёх потоков для дисков, которые Windows определяет как накопители без механического поиска. Для остальных используется один поток.

## License / Лицензия

[MIT](LICENSE)
