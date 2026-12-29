<div align="center">

# ⚡ JoySpark — Live Wallpaper Manager
**Your desktop, one shortcut away.**

A lightweight, independent Windows wallpaper selector for static and live backgrounds.

[Download for Windows](https://github.com/hasanenises/joyspark/releases/latest) · [How to install](#quick-start) · [Features](#features)

![JoySpark animated wallpaper carousel](https://raw.githubusercontent.com/hasanenises/joyspark/e9cfd6bc2f60b8eb1e8fa3bb1439c7d16918a16f/docs/carousel-demo.gif)

[Watch the full-quality demo (MP4)](docs/joyspark-demo.mp4) · [View a static screenshot](docs/preview.png)

</div>

## Quick start

1. Open [Releases](https://github.com/hasanenises/joyspark/releases/latest) and download **JoySpark-v0.1.0-Windows-x64.zip**.
2. Extract the ZIP, then double-click **install.cmd**.
3. Press **Ctrl + Alt + W** and choose a wallpaper.

That's it. No administrator rights, account, subscription, or Lively installation needed. Five static and three silent live sample wallpapers are included. You can add your own files using **+ Add**.

> Windows 10 x64 and .NET Framework 4.8 are required. Microsoft Edge WebView2 Runtime is needed for supported web/GIF wallpapers. Windows 11 and other graphics hardware have not yet been fully tested. If JoySpark is already installed, do not overwrite its library; back up your existing installation before updating.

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
Browse large wallpaper cards using the keyboard. Video cards retain their poster until an actual decoded frame is ready, rather than displaying an empty black surface.

### Library & archive
Import your own files, search and filter the collection, select multiple items, archive, restore, or delete application copies. External originals are not removed.

![JoySpark visual library](docs/library.png)

![JoySpark multi-selection](docs/library-selection.png)

![JoySpark archive](docs/archive.png)

### Hardware-accelerated live wallpapers
JoySpark uses native Windows Media Foundation and Direct3D 11 with display-sized GPU output, a texture ring, and direct GPU rendering when compatible. Static selection stops the live player. The selected live wallpaper continues behind open apps.

### Smart Loop
Automatically measures the first and last frames. A naturally continuous source is left alone; a discontinuous source gets an adaptive overlap. Original files are not re-encoded. A completely different start/end scene cannot be guaranteed invisible.

## Compatibility

Common local image/video formats and supported self-contained HTML wallpaper ZIPs can be imported. **Import support does not guarantee decoding support** on every machine. Web/GIF playback may use WebView2; unsupported previews retain their poster. New videos may initially use the buffered renderer while Smart Loop analyzes them. Compatible analyzed videos can use direct GPU drawing; the buffered renderer is retained as a safe fallback.

The application works locally and does not upload your media. Only demonstration assets and app-only screenshots are included in this repository; no personal wallpaper library or desktop files.

## Build from source

1. Clone or download the repository on Windows 10 x64.
2. Run **build.cmd** (requires .NET Framework 4.8 and a .NET SDK; it downloads and verifies the pinned official WebView2 SDK).
3. Run **test.cmd** for the archive safety regression.
4. Run **install.cmd** to install the built application for the current user.

The installer stores files in **%LOCALAPPDATA%\\JoyWallpaperSelector**. For automatic start, create a shortcut to **JoyWallpaperTrigger.exe** in **shell:startup**.

## Development status

Initial release candidate, tested on a Windows 10 laptop with Intel HD Graphics 620. The clean distribution passed its five static / three motion sample self-test. All 14 local live cards passed poster / first-frame tests during development. Real-world FPS and CPU load depend on the hardware, decoder, source and other running apps. Broader compatibility testing remains a goal.

Built with C#, WPF, Media Foundation, Direct3D 11 and WebView2.
