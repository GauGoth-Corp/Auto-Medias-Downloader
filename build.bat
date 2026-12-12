@echo off
setlocal enabledelayedexpansion

echo === Auto Medias Downloader - Native Windows Build ===

REM 1. Lecture centralisée de VERSION.txt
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

REM 2. Génération automatique de src\AppInfo.g.cs
(
echo // Auto-generated from VERSION.txt by build.bat - do not edit manually
echo using System.Reflection;
echo.
echo [assembly: AssemblyTitle("Auto Medias Downloader"^)]
echo [assembly: AssemblyDescription("Command-line media downloader powered by yt-dlp and ffmpeg"^)]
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
) > "src\AppInfo.g.cs"

REM 3. Recherche du compilateur C# natif Windows (csc.exe)
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"

if not exist "%CSC%" (
    echo [ERROR] Windows native C# compiler ^(csc.exe^) not found.
    exit /b 1
)

REM 4. Préparation du dossier de sortie dist\
if not exist "dist" mkdir "dist"
if not exist "dist\amd\sources" mkdir "dist\amd\sources"

set "ICON_ARG="
if exist "amd\sources\amd-icon.ico" (
    set "ICON_ARG=/win32icon:amd\sources\amd-icon.ico"
    copy /Y "amd\sources\amd-icon.ico" "dist\amd\sources\" >nul
)
if exist "amd\sources\amd-icon.png" copy /Y "amd\sources\amd-icon.png" "dist\amd\sources\" >nul
if exist "amd\sources\yt-dlp.exe" copy /Y "amd\sources\yt-dlp.exe" "dist\amd\sources\" >nul
if exist "amd\sources\ffmpeg.exe" copy /Y "amd\sources\ffmpeg.exe" "dist\amd\sources\" >nul

if exist "LICENSE.md" copy /Y "LICENSE.md" "dist\" >nul
if exist "README.md" copy /Y "README.md" "dist\" >nul
if exist "DOCUMENTATION.md" copy /Y "DOCUMENTATION.md" "dist\" >nul

REM 5. Compilation propre en C# 5.0 (.NET Framework 4.8)
"%CSC%" /nologo /optimize+ /platform:anycpu /target:exe %ICON_ARG% ^
    /out:"dist\Auto-Medias-Downloader.exe" ^
    /codepage:65001 ^
    /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
    "src\*.cs"

if errorlevel 1 (
    echo [ERROR] Build failed!
    exit /b 1
)

echo.
echo [SUCCESS] Built dist\Auto-Medias-Downloader.exe (v%APP_DISPLAY_VERSION%)
endlocal