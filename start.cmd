@echo off
cd /d "%~dp0"
if exist "release\app\DiskAtlas.exe" (
  start "" "release\app\DiskAtlas.exe"
) else (
  dotnet run --project "%~dp0DiskAtlas.csproj" -c Release
)
