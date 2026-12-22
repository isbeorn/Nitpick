<img src="src/Nitpick.App/Assets/nitpick.png" alt="" width="96">

# Nitpick

Nitpick takes screenshots and records clips on Windows 11, with correct colors on HDR monitors. You can annotate a screenshot or trim a clip right after taking it, then paste it into a chat.

![The screenshot editor with an arrow, a text, a rectangle, and two numbers on a picture of a sunset](docs/images/editor.png)

## Why HDR screenshots look wrong

Windows stores the picture of an HDR monitor in a brighter and wider color format than ordinary image files. Older ways of taking a screenshot cut off everything that does not fit, so colors turn pale and bright areas become white.

Nitpick captures the full HDR picture and knows how bright white is on each monitor. It converts the picture to normal colors and keeps the detail in bright areas. Both halves show the same HDR window:

![Left: an ordinary screenshot with pale colors and a white sky around the sun. Right: Nitpick's screenshot with the original colors](docs/images/hdr-comparison.png)

If a screenshot contains HDR content, Nitpick can also save a second PNG that keeps the full brightness. A capture can span HDR and SDR monitors.

## Screenshots

- Select a region, or capture a whole screen or the active window.
- In a fullscreen game, the same key captures the whole screen without interrupting the game.
- Each capture is saved and copied to the clipboard. Game captures get a folder of their own.
- The editor has a pencil, marker, arrows, rectangles, text, numbers, censoring, and crop. Everything you draw can be moved and changed until you close the editor.

## Clips

Press one key to start recording and again to stop. A clip can show a region or a whole monitor, at 30 or 60 frames per second, with the sound of the game, of the whole PC, or none.

![The clip editor with a trimmed clip, a timeline, and the export settings](docs/images/clip-editor.png)

- Trim, crop, and mute the clip, then save it or copy it as a file.
- Presets keep a file below a size limit, such as 20 MB, 50 MB, or 1 GB for Discord. You can add your own.
- Clips use AV1 if your graphics card can encode it, and H.264 otherwise. A clip can also stay in HDR.
- The editor has a tab for each recording. It opens after a recording, or once the game has closed. New recordings become new tabs.
- The original is kept until you close its tab. If you close the whole window, recordings that you have not exported come back the next time. **Open clip editor** in the menu of the tray icon also shows them.
- A recording stops by itself after 5 minutes. You can change the limit or turn it off.

## Hindsight

Hindsight saves a moment that is already over. It keeps the last 60 seconds of a fullscreen game in memory. Press `Alt+F10` after something happened, and those seconds become a clip.

Hindsight is off at first. There are two ways to use it:

- **For every game**: switch on **Turn on automatically when a game runs** in **Settings > Games**.
- **For one game**: turn it on in the menu of the tray icon. It turns off again when the game closes. If Hindsight is automatic, the same menu item turns it off for one game.

Good to know:

- It runs only while a fullscreen game has the focus. When you switch to another window, it pauses, and your desktop does not become part of the clip.
- You can keep 15 seconds to 5 minutes. In 4K at 60 frames per second, 60 seconds need about 600 MB of memory. Nothing is written to the drive until you save.
- Clips have the same quality and sound as other recordings. If you record the microphone, it stays on while Hindsight runs.
- You can leave out single games in **Settings > Games**.
- Hindsight pauses while NVIDIA Instant Replay or AMD Instant Replay is on, and leaves `Alt+F10` to them. Turn off the other one to use Hindsight. The overlays themselves can stay on.

## Default hotkeys

| Key | On the desktop | In a fullscreen game |
| --- | --- | --- |
| `PrtScn` | Select a region | Capture the whole screen |
| `Ctrl+Shift+PrtScn` | Capture the whole screen | Select a region |
| `Alt+PrtScn` | Capture the active window | Capture the active window |
| `Ctrl+Alt+PrtScn` | Record a region, or stop | Record the whole screen, or stop |
| `Alt+F10` | Save the last moments of the previous game | Save the last moments of the game |

`Alt+F10` only works while Hindsight is on. You can change every hotkey in the settings. The tray icon offers the same commands, and a click on it selects a region.

![The settings window next to the menu of the tray icon](docs/images/settings-and-tray.png)

## Install Nitpick from source

There is no finished download yet. To build Nitpick, you need:

- Windows 11 22H2 or later. 24H2 or later records with the most even motion.
- The [.NET 11 SDK](https://dotnet.microsoft.com/download).
- [Visual Studio Build Tools](https://visualstudio.microsoft.com/downloads/) with the "Desktop development with C++" workload, for the small helper described below.

Run the install script in the project folder, with a folder of your choice:

```powershell
powershell -ExecutionPolicy Bypass -File tools\Install.ps1 C:\Tools\Nitpick
```

Then start `Nitpick.exe` from that folder. To update, get the new source and run the same command again. The script closes a running Nitpick and starts it again afterwards.

### Use PrtScn over administrator windows

While a program that runs as administrator has the focus, Windows does not pass `PrtScn` on to Nitpick. To change that, turn on **Settings > Hotkeys > Work over administrator windows**. Windows asks for permission once and installs a helper that reports only hotkeys. Nitpick itself runs without administrator rights.

### Files and settings

- **Screenshots**: `Pictures\Nitpick`. You can change the folder in the settings.
- **Clips**: `Videos\Nitpick`. Original recordings wait in the `Scratch` folder inside it.
- **Settings**: `%LOCALAPPDATA%\Nitpick\settings.json`. If a `settings.json` is next to `Nitpick.exe`, Nitpick uses that folder instead.

### Uninstall Nitpick

1. In the settings, turn off **Start with Windows** and **Work over administrator windows**.
2. Choose **Exit** in the menu of the tray icon.
3. Delete the program folder and `%LOCALAPPDATA%\Nitpick`.

## Known limits

- Recording has only been tested with an NVIDIA RTX 4090. It needs a graphics card that can encode HEVC video.
- Games in exclusive fullscreen mode have not been tested. Borderless fullscreen works.
- If Nitpick or Windows crashes during a recording, that recording is lost.

## Development

Build and test the solution with the .NET SDK:

```powershell
dotnet build Nitpick.slnx
dotnet test Nitpick.slnx
```

Tests that need a hardware video encoder are skipped on PCs without one. [DESIGN.md](DESIGN.md) explains how Nitpick behaves and why, including the color pipeline and measurements.

## License and credits

Nitpick is available under the [MIT License](LICENSE). The capture sound is [Camera Shutter Snap](https://freesound.org/s/784946/) by SecureSubset (CC0). The approach for administrator windows comes from [Mellowcap](https://github.com/isbeorn/mellowcap).
