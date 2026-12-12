@echo off
setlocal enabledelayedexpansion

echo === Auto Medias Downloader - Native Windows Build ===

if not exist "VERSION.txt" (
    echo [ERROR] VERSION.txt not found.
    exit /b 1
)

for /f "usebackq tokens=1,2 delims==" %%a in ("VERSION.txt") do (
    if "%%a"=="VERSION" set "APP_VERSION=%%b"
    if "%%a"=="DISPLAY_VERSION" set "APP_DISPLAY_VERSION=%%b"
    if "%%a"=="RELEASE_DATE" set "APP_RELEASE_DATE=%%b"
    if "%%a"=="COPYRIGHT_YEAR" set "APP_YEAR=%%b"
)

echo Version: %APP_VERSION% (display: v%APP_DISPLAY_VERSION%, date: %APP_RELEASE_DATE%)

if not exist "src\Core" mkdir "src\Core"

(
echo // Auto-generated from VERSION.txt by build.bat - do not edit manually
echo using System.Reflection;
echo.
echo [assembly: AssemblyTitle("Auto Medias Downloader"^)]
echo [assembly: AssemblyDescription("Portable media downloader powered by yt-dlp and ffmpeg"^)]
echo [assembly: AssemblyCompany("GauGoth Corp."^)]
echo [assembly: AssemblyProduct("Auto Medias Downloader"^)]
echo [assembly: AssemblyCopyright("Copyright (c) 2021-%APP_YEAR% GauGoth Corp."^)]
echo [assembly: AssemblyVersion("%APP_VERSION%.0"^)]
echo [assembly: AssemblyFileVersion("%APP_VERSION%.0"^)]
echo.
echo namespace AutoMediasDownloader
echo {
echo     internal static class AppInfo
echo     {
echo         public const string FullVersion = "%APP_VERSION%";
echo         public const string DisplayVersion = "%APP_DISPLAY_VERSION%";
echo         public const string ReleaseDate = "%APP_RELEASE_DATE%";
echo         public const string CopyrightYear = "%APP_YEAR%";
echo     }
echo }
) > "src\Core\AppInfo.g.cs"

set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"

if not exist "%CSC%" (
    echo [ERROR] Windows native C# compiler ^(csc.exe^) not found.
    exit /b 1
)

if not exist "dist" mkdir "dist"
if not exist "dist\amd\sources" mkdir "dist\amd\sources"

set "GUI_ICON_ARG="
if exist "amd\sources\amd-icon.ico" (
    set "GUI_ICON_ARG=/win32icon:amd\sources\amd-icon.ico"
    copy /Y "amd\sources\amd-icon.ico" "dist\amd\sources\" >nul
)

set "CLI_ICON_ARG=%GUI_ICON_ARG%"
if exist "amd\sources\amd-cli-icon.ico" (
    set "CLI_ICON_ARG=/win32icon:amd\sources\amd-cli-icon.ico"
    copy /Y "amd\sources\amd-cli-icon.ico" "dist\amd\sources\" >nul
)

if exist "amd\sources\amd-icon.png" copy /Y "amd\sources\amd-icon.png" "dist\amd\sources\" >nul
if exist "amd\sources\yt-dlp.exe" copy /Y "amd\sources\yt-dlp.exe" "dist\amd\sources\" >nul
if exist "amd\sources\ffmpeg.exe" copy /Y "amd\sources\ffmpeg.exe" "dist\amd\sources\" >nul
if exist "amd\sources\deno.exe" copy /Y "amd\sources\deno.exe" "dist\amd\sources\" >nul

if exist "LICENSE.md" copy /Y "LICENSE.md" "dist\" >nul
if exist "README.md" copy /Y "README.md" "dist\" >nul
if exist "DOCUMENTATION.md" copy /Y "DOCUMENTATION.md" "dist\" >nul

echo Compiling GUI: dist\Auto-Medias-Downloader.exe ...
"%CSC%" /nologo /optimize+ /platform:anycpu /target:winexe /codepage:65001 %GUI_ICON_ARG% ^
    /out:"dist\Auto-Medias-Downloader.exe" ^
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
    "src\Core\*.cs" "src\Gui\*.cs"

if errorlevel 1 (
    echo [ERROR] GUI build failed!
    exit /b 1
)

echo Compiling CLI: dist\amd.exe ...
"%CSC%" /nologo /optimize+ /platform:anycpu /target:exe /codepage:65001 %CLI_ICON_ARG% ^
    /out:"dist\amd.exe" ^
    /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
    "src\Core\*.cs" "src\Cli\*.cs"

if errorlevel 1 (
    echo [ERROR] CLI build failed!
    exit /b 1
)

echo.
echo [SUCCESS] Built dist\Auto-Medias-Downloader.exe and dist\amd.exe (v%APP_DISPLAY_VERSION%)
endlocal