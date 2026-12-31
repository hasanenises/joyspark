<div align="center">

# ⚡ JoySpark — Live Wallpaper Manager
**Your desktop, one shortcut away.**

A lightweight Windows wallpaper manager designed for smooth, effortless desktop customization.

[Download JoySpark for Windows x64](https://github.com/hasanenises/joyspark/releases/latest/download/JoySpark-Setup-x64.exe) · [Release history](https://github.com/hasanenises/joyspark/releases) · [How to install](#quick-start) · [Features](#features)

![JoySpark animated wallpaper carousel](https://raw.githubusercontent.com/hasanenises/joyspark/5cb8489dc906feea30c02ed9eab526e4b536e011/docs/carousel-demo.gif)

[Watch the full-quality demo (MP4)](docs/joyspark-demo.mp4) · [View a static screenshot](docs/preview.png)

</div>

## Quick start

1. Download [JoySpark-Setup-x64.exe](https://github.com/hasanenises/joyspark/releases/latest/download/JoySpark-Setup-x64.exe).
2. If JoySpark is running, exit it from the system tray. Double-click the setup file and choose **Install** or **Update**. Updating keeps your wallpaper library and settings.
3. Open JoySpark from your desktop or press **Alt + W**.

No command prompt, administrator rights, account or subscription required. JoySpark starts automatically when you sign in by default on new installations. Uncheck the startup option in Setup to opt out; updates preserve your previous choice. To change your keyboard shortcut, right-click the JoySpark tray icon and choose **Keyboard shortcut**.

JoySpark includes five static and three silent live wallpapers. Add your own using **+ Add**.

> Designed for Windows 10 and Windows 11 (x64) with .NET Framework 4.8. Some web/GIF wallpapers require Microsoft Edge WebView2 Runtime. Actual playback depends on your graphics hardware and codecs.

## Controls

| Key / button | Action |
| --- | --- |
| Alt + W | Open the selector (default; customizable) |
| ← / → or A / D | Browse wallpapers |
| ↑ / ↓ or W / S | Switch Live / Static |
| Mouse hover | Reveal small previous/next arrows at the card sides |
| Enter | Apply |
| Esc | Close without changes |
| + Add | Import wallpapers |
| Manage | Library and archive |
| Slideshow | Automatic wallpaper rotation |

## Features

### Animated carousel
Browse static and live wallpapers in a fluid, keyboard-friendly carousel using arrow keys or WASD. Hover in the space just outside either edge of the selected card to reveal a small circular navigation arrow with a smooth fade; click to move to the previous or next wallpaper.

### Automatic slideshow
Let JoySpark rotate your wallpapers every 1, 5, 10, 15, 30 or 60 minutes. Choose Static, Live, Mixed or Custom. Scroll through your own wallpapers in Custom, select the ones you want, and save. Turn the slideshow off any time.

### Library & archive
Import your own files, search and filter the collection, select multiple items, archive, restore, or delete application copies. External originals are not removed.

![JoySpark visual library](docs/library.png)

![JoySpark multi-selection](docs/library-selection.png)

![JoySpark archive](docs/archive.png)

### Hardware-accelerated live wallpapers
Enjoy live wallpapers behind your apps with hardware acceleration where available. Switching to a static wallpaper stops the live player to save resources.

### Smart Loop
Designed to make video loops smoother without re-encoding your original files. Results depend on the source video.

### Update notifications
JoySpark checks its official GitHub release feed shortly after sign-in and once every 24 hours while running. The tray menu also lets you check manually or turn automatic checks off. A new stable release with a verified installer asset appears as a notification and in the tray menu. Choose to download it, then confirm before interactive Setup opens; downloaded installers are checked against the SHA-256 digest provided by GitHub and normal Windows security checks remain in place. Draft and prerelease builds, older versions, and assets without a valid digest are not offered.

**Release maintainers:** For each approved public release, set `JoySparkSetup.CurrentVersion` to the same numeric version as the release's `vMAJOR.MINOR.PATCH` tag. The public release must provide `JoySpark-Setup-x64.exe` with its GitHub-generated SHA-256 digest. Keep unapproved installer builds and release drafts unpublished.

## Compatibility

Import common local image, video and supported self-contained HTML wallpaper files. Playback depends on the installed codecs and graphics hardware. Your library stays on your device.

## Technologies

C#, WPF, Media Foundation, Direct3D 11, WebView2.
