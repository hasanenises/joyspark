@echo off
setlocal
cd /d "%~dp0"
set "DEST=%LOCALAPPDATA%\JoyWallpaperSelector"
if not exist dist\JoyWallpaperTrigger.exe (
 echo Run build.cmd first.
 exit /b 1
)
if not exist dist\Independent\JoyWallpaperPlayer.exe (
 echo Build the independent player first.
 exit /b 1
)
if exist "%DEST%" (
 echo Installation already exists: "%DEST%"
 echo Close its tray listener and back up the folder before updating.
 exit /b 1
)
mkdir "%DEST%"
copy /Y dist\JoyWallpaperUI.exe "%DEST%\JoyWallpaperUI.exe" >nul
copy /Y dist\JoyWallpaperTrigger.exe "%DEST%\JoyWallpaperTrigger.exe" >nul
xcopy /E /I /Y dist\Static "%DEST%\Static" >nul
xcopy /E /I /Y dist\Motion "%DEST%\Motion" >nul
xcopy /E /I /Y dist\Thumbs "%DEST%\Thumbs" >nul
mkdir "%DEST%\Independent"
copy /Y dist\Independent\JoyWallpaperPlayer.exe "%DEST%\Independent\" >nul
copy /Y dist\Independent\Microsoft.Web.WebView2.Core.dll "%DEST%\Independent\" >nul
copy /Y dist\Independent\Microsoft.Web.WebView2.Wpf.dll "%DEST%\Independent\" >nul
copy /Y dist\Independent\WebView2Loader.dll "%DEST%\Independent\" >nul
echo Installed. HTML and some media require Microsoft Edge WebView2 Runtime.
echo Launching the lightweight hotkey listener.
start "" "%DEST%\JoyWallpaperTrigger.exe"
echo Ctrl+Alt+W opens the selector. Add a Startup shortcut manually if desired.
endlocal
