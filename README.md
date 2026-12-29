<div align="center">

# ⚡ JoySpark — Live Wallpaper Manager
**Your desktop, one shortcut away.**

A lightweight Windows wallpaper manager designed for smooth, effortless desktop customization.

[Download JoySpark Setup](https://github.com/hasanenises/joyspark/releases/download/v0.1.1/JoySpark-Setup-x64.exe) · [How to install](#quick-start) · [Features](#features)

![JoySpark animated wallpaper carousel](https://raw.githubusercontent.com/hasanenises/joyspark/e9cfd6bc2f60b8eb1e8fa3bb1439c7d16918a16f/docs/carousel-demo.gif)

[Watch the full-quality demo (MP4)](docs/joyspark-demo.mp4) · [View a static screenshot](docs/preview.png)

</div>

## Quick start

1. Download [JoySpark-Setup-x64.exe](https://github.com/hasanenises/joyspark/releases/download/v0.1.1/JoySpark-Setup-x64.exe).
2. Double-click the setup file and select **Install**.
3. Open JoySpark from your desktop or press **Alt + W**.

No command prompt, administrator rights, account or subscription required. Choose whether JoySpark should start automatically when you sign in. To change your keyboard shortcut, right-click the JoySpark tray icon and choose **Keyboard shortcut**.

JoySpark includes five static and three silent live wallpapers. Add your own using **+ Add**.

> Requires Windows x64 and .NET Framework 4.8. Supported web/GIF wallpapers require Microsoft Edge WebView2 Runtime. Compatibility can vary by Windows version and graphics hardware.

## Controls

| Key / button | Action |
| --- | --- |
| Alt + W | Open the selector (default; customizable) |
| ← / → | Browse wallpapers |
| ↑ / ↓ | Switch Live / Static |
| Enter | Apply |
| Esc | Close without changes |
| + Add | Import wallpapers |
| Manage | Library and archive |

## Features

### Animated carousel
Browse static and live wallpapers in a fluid, keyboard-friendly carousel.

### Library & archive
Import your own files, search and filter the collection, select multiple items, archive, restore, or delete application copies. External originals are not removed.

![JoySpark visual library](docs/library.png)

![JoySpark multi-selection](docs/library-selection.png)

![JoySpark archive](docs/archive.png)

### Hardware-accelerated live wallpapers
Enjoy live wallpapers behind your apps with hardware acceleration where available. Switching to a static wallpaper stops the live player to save resources.

### Smart Loop
Designed to make video loops smoother without re-encoding your original files. Results depend on the source video.

## Compatibility

Import common local image, video and supported self-contained HTML wallpaper files. Playback depends on the installed codecs and graphics hardware. Your library stays on your device.

## Build from source

1. Clone or download the repository on Windows 10 x64.
2. Run **build.cmd** (requires .NET Framework 4.8 and a .NET SDK; it downloads and verifies the pinned official WebView2 SDK).
3. Run **test.cmd** for the archive safety regression.
4. Run **install.cmd** to install the built application for the current user.

The graphical installer stores files in **%LOCALAPPDATA%\\JoyWallpaperSelector** and offers optional automatic startup.

Built with C#, WPF, Media Foundation, Direct3D 11 and WebView2.
