# Reproducible vector rendering; no external packages required.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$assetDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Assets'))
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$frames = @()
foreach ($size in $sizes) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $drawing = $visual.RenderOpen()
    $drawing.PushTransform([Windows.Media.ScaleTransform]::new($size / 256.0, $size / 256.0))
    $background = [Windows.Media.BrushConverter]::new().ConvertFromString('#11151D')
    $accent = [Windows.Media.BrushConverter]::new().ConvertFromString('#6DE1CB')
    $drawing.DrawRoundedRectangle($background, $null, [Windows.Rect]::new(4, 4, 248, 248), 52, 52)
    $geometry = [Windows.Media.Geometry]::Parse('M128,28 L228,128 128,228 28,128 Z M128,65 L65,128 128,191 191,128 Z M128,94 L162,128 128,162 94,128 Z')
    $drawing.DrawGeometry($accent, $null, $geometry)
    $drawing.Pop()
    $drawing.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    $encoder.Save($stream)
    $frames += ,($stream.ToArray())
    if ($size -eq 256) { [IO.File]::WriteAllBytes((Join-Path $assetDirectory 'DiskAtlas.png'), $stream.ToArray()) }
    $stream.Dispose()
}
$file = [IO.File]::Create((Join-Path $assetDirectory 'DiskAtlas.ico'))
$writer = [IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dimension = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$i].Length); $writer.Write([uint32]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
} finally { $writer.Dispose(); $file.Dispose() }
Write-Output "Created DiskAtlas.ico with sizes: $($sizes -join ', ')"
