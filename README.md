<div align="center">

# ⚡ JoySpark — Live Wallpaper Manager
**Your desktop, one shortcut away.**

A lightweight Windows wallpaper manager designed for smooth, effortless desktop customization.

[Download for Windows](https://github.com/hasanenises/joyspark/releases/latest) · [How to install](#quick-start) · [Features](#features)

![JoySpark animated wallpaper carousel](https://raw.githubusercontent.com/hasanenises/joyspark/e9cfd6bc2f60b8eb1e8fa3bb1439c7d16918a16f/docs/carousel-demo.gif)

[Watch the full-quality demo (MP4)](docs/joyspark-demo.mp4) · [View a static screenshot](docs/preview.png)

</div>

## Quick start

1. Open [Releases](https://github.com/hasanenises/joyspark/releases/latest) and download **JoySpark-v0.1.0-Windows-x64.zip**.
2. Extract the ZIP, then double-click **install.cmd**.
3. Press **Ctrl + Alt + W** and choose a wallpaper.

That's it. No administrator rights, account, subscription, or Lively installation needed. Five static and three silent live sample wallpapers are included. You can add your own files using **+ Add**.

> Windows 10 x64 and .NET Framework 4.8 are required. Microsoft Edge WebView2 Runtime is needed for supported web/GIF wallpapers. Windows 11 compatibility is not yet confirmed. If JoySpark is already installed, do not overwrite its library; back up your existing installation before updating.

## Controls

| Key / button | Action |
| --- | --- |
| Ctrl + Alt + W | Open the selector |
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

Common local image/video formats and supported self-contained HTML wallpaper ZIPs can be imported. **Import support does not guarantee decoding support** on every machine. Web/GIF playback may use WebView2; unsupported previews retain their poster. New videos may initially use the buffered renderer while Smart Loop analyzes them. Compatible analyzed videos can use direct GPU drawing; the buffered renderer is retained as a safe fallback.

The application works locally and does not upload your media. Only demonstration assets and app-only screenshots are included in this repository; no personal wallpaper library or desktop files.

## Build from source

1. Clone or download the repository on Windows 10 x64.
2. Run **build.cmd** (requires .NET Framework 4.8 and a .NET SDK; it downloads and verifies the pinned official WebView2 SDK).
3. Run **test.cmd** for the archive safety regression.
4. Run **install.cmd** to install the built application for the current user.

The installer stores files in **%LOCALAPPDATA%\\JoyWallpaperSelector**. For automatic start, create a shortcut to **JoyWallpaperTrigger.exe** in **shell:startup**.

Built with C#, WPF, Media Foundation, Direct3D 11 and WebView2.
