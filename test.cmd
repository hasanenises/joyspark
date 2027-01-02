@echo off
setlocal
cd /d "%~dp0"
if not exist dist\JoyWallpaperUI.exe call build.cmd
if errorlevel 1 exit /b 1
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
"%FX%\csc.exe" /nologo /target:exe /platform:x64 /out:dist\ProjectSafetyTests.exe /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll tests\ProjectSafetyTests.cs
if errorlevel 1 exit /b 1
dist\ProjectSafetyTests.exe
if errorlevel 1 exit /b 1
"%FX%\csc.exe" /nologo /target:exe /platform:x64 /out:dist\SlideshowTests.exe src\SlideshowSettings.cs tests\SlideshowTests.cs
if errorlevel 1 exit /b 1
dist\SlideshowTests.exe
if errorlevel 1 exit /b 1
start "" /wait dist\JoyWallpaperUI.exe --navigation-check
if errorlevel 1 exit /b 1
start "" /wait dist\JoyWallpaperUI.exe --carousel-stress-check
if errorlevel 1 exit /b 1
start "" /wait dist\JoyWallpaperUI.exe --slideshow-check
if errorlevel 1 exit /b 1
"%FX%\csc.exe" /nologo /target:exe /platform:x64 /main:SetupSecurityTests /out:dist\SetupSecurityTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll src\JoySparkSetup.cs src\InstallationLifecycle.cs tests\SetupSecurityTests.cs
if errorlevel 1 exit /b 1
dist\SetupSecurityTests.exe
if errorlevel 1 exit /b 1
"%FX%\csc.exe" /nologo /target:exe /platform:x64 /out:dist\InstallationLifecycleTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll src\InstallationLifecycle.cs tests\InstallationLifecycleTests.cs
if errorlevel 1 exit /b 1
dist\InstallationLifecycleTests.exe
if errorlevel 1 exit /b 1
"%FX%\csc.exe" /nologo /target:exe /platform:x64 /out:dist\UpdaterTests.exe /r:System.Web.Extensions.dll src\JoySparkUpdater.cs tests\UpdaterTests.cs
if errorlevel 1 exit /b 1
dist\UpdaterTests.exe
if errorlevel 1 exit /b 1
endlocal
