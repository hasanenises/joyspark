@echo off
setlocal
cd /d "%~dp0"
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "WPF=%FX%\WPF"
if not exist "%FX%\csc.exe" (
 echo .NET Framework 4.8 with WPF is required.
 exit /b 1
)
if not exist dist mkdir dist
if not exist dist\Independent mkdir dist\Independent
if not exist deps mkdir deps
if not exist deps\microsoft.web.webview2.1.0.4443.33.nupkg (
 echo Download official Microsoft WebView2 SDK version 1.0.4443.33.
 powershell.exe -NoProfile -Command "Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4443.33/microsoft.web.webview2.1.0.4443.33.nupkg' -OutFile 'deps\microsoft.web.webview2.1.0.4443.33.nupkg'"
 if errorlevel 1 exit /b 1
)
dotnet nuget verify deps\microsoft.web.webview2.1.0.4443.33.nupkg --all
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -Command "Add-Type -AssemblyName System.IO.Compression.FileSystem; $z=[IO.Compression.ZipFile]::OpenRead((Join-Path (Get-Location) 'deps\microsoft.web.webview2.1.0.4443.33.nupkg'));try{foreach($n in @('lib/net462/Microsoft.Web.WebView2.Core.dll','lib/net462/Microsoft.Web.WebView2.Wpf.dll','runtimes/win-x64/native/WebView2Loader.dll')){$entry=$z.GetEntry($n);if(!$entry){throw 'SDK member missing'};$dest=Join-Path (Join-Path (Get-Location) 'dist\Independent') ([IO.Path]::GetFileName($n));[IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$dest,$true)}}finally{$z.Dispose()}"
if errorlevel 1 exit /b 1
"%FX%\csc.exe" /nologo /target:winexe /optimize+ /platform:x64 /win32icon:assets\JoySpark.ico /out:dist\JoyWallpaperUI.exe "/r:%WPF%\PresentationCore.dll" "/r:%WPF%\PresentationFramework.dll" "/r:%WPF%\WindowsBase.dll" "/r:%FX%\System.Xaml.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll src\JoyWallpaperUI.cs src\InstallationLifecycle.cs src\SlideshowSettings.cs src\CardPreview.cs src\MfFrames.cs src\SmoothLoop.cs src\LivelyProjects.cs
if errorlevel 1 exit /b 1
"%FX%\csc.exe" /nologo /target:winexe /optimize+ /platform:x64 /win32icon:assets\JoySpark.ico /out:dist\JoyWallpaperTrigger.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll src\JoyWallpaperTrigger.cs src\InstallationLifecycle.cs src\SlideshowSettings.cs src\JoySparkUpdater.cs
if errorlevel 1 exit /b 1
"%FX%\csc.exe" /nologo /target:winexe /optimize+ /platform:x64 /unsafe /win32manifest:src\JoyWallpaperPlayer.manifest /out:dist\Independent\JoyWallpaperPlayer.exe "/r:%WPF%\PresentationCore.dll" "/r:%WPF%\PresentationFramework.dll" "/r:%WPF%\WindowsBase.dll" "/r:%FX%\System.Xaml.dll" /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:dist\Independent\Microsoft.Web.WebView2.Core.dll /r:dist\Independent\Microsoft.Web.WebView2.Wpf.dll src\DesktopPlayer.cs src\InstallationLifecycle.cs src\MfFrames.cs src\BufferedLoop.cs src\DirectGpuLoop.cs src\GpuSurface.cs src\SmoothLoop.cs src\LivelyProjects.cs
if errorlevel 1 exit /b 1
xcopy /E /I /Y assets\Static dist\Static >nul
if errorlevel 1 exit /b 1
xcopy /E /I /Y assets\Motion dist\Motion >nul
if errorlevel 1 exit /b 1
xcopy /E /I /Y assets\Thumbs dist\Thumbs >nul
if errorlevel 1 exit /b 1
echo Built independent native selector in dist
endlocal



