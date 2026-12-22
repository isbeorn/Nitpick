# Nitpick design

Nitpick is a Windows 11 screenshot tool for PCs that mix HDR and SDR monitors. This document records the agreed behavior, the proposed architecture, and what the prototype must prove. Items marked **(prototype)** are unverified and can still change. Version 1 works, but it has no installer yet.

## Scope

Version 1 includes:

- Region, full-screen, and active-window screenshots.
- Tonemapped SDR files, plus PQ PNG files for HDR content.
- Automatic save, clipboard copy, sound, and notification.
- An annotation editor.

Video and GIF capture are planned after version 1. See [Preparing for video and GIF](#preparing-for-video-and-gif).

Scrolling capture, OCR, uploads, a gallery, and annotation on the region overlay are out of scope.

## Capture behavior

| Key | Desktop | Fullscreen game |
| --- | --- | --- |
| PrtScn | Select a region | Capture the game's monitor |
| Ctrl+Shift+PrtScn | Capture the monitor under the cursor | Select a region |
| Alt+PrtScn | Capture the active window | Capture the active window |

- All hotkeys can be changed. "Edit last capture" and "Repeat last region" have their own hotkeys, unassigned by default.
- The swap in fullscreen games can be turned off. PrtScn then selects a region there too, and Ctrl+Shift+PrtScn captures the game's monitor.
- In a fullscreen game, Shift+PrtScn and Ctrl+PrtScn act like PrtScn, because games use those modifiers for movement.
- The first start checks whether Windows sends PrtScn to Snipping Tool and offers to turn that off. The settings window can switch it back. A successful `RegisterHotKey` call does not prove that the key works.
- Region mode captures all monitors first, then shows the frozen image for selection. Esc or a right-click cancels. Losing focus does not cancel.
- A delay timer and cursor capture are optional. The cursor is off by default.

### Fullscreen and game detection

Detection runs only when a capture hotkey is pressed. There is no background watcher.

1. **Fullscreen**: the foreground window covers its whole monitor and is not a shell or cloaked window.
2. **Game**: check user overrides by full executable path, then Steam, Epic, GOG, and Xbox. Then check the list Windows keeps of recognized games, and finally look for game engine files. A fullscreen browser is not a game.
3. **Game name**: use the override, launcher name, product name, or executable name, in that order.

Overrides use the full path because two installs can share an executable name, such as live Tarkov and SPT.

## Color pipeline

Each monitor is captured as linear FP16 scRGB with its HDR state, SDR white level, bounds, and rotation. The captures are combined into one master image:

- SDR white is 1.0 on every monitor. HDR monitor pixels are divided by `sdr_white_nits / 80`.
- Coordinates are physical pixels. Nothing is resampled across monitors with different scaling.
- Areas inside a region that no monitor covers are transparent in PNG and filled in JPG.

### SDR output

One tone curve applies to the whole image. Per-monitor curves would create a visible seam.

- **Exact**, the desktop default: values up to SDR white are unchanged. Brighter values roll off to white with their hue preserved.
- **Balanced**, the game default: the BT.2390 roll-off. It adapts to the image's peak, so mild HDR scenes change little.
- **Soft**: a shoulder that starts at half of SDR white. It compresses the most and dims whites the most.

In every curve, colors whiten according to their luminance, so saturated colors such as a red HUD stay saturated.

Settings hold one curve for the desktop and one for games, and each game can override it. The editor can switch the curve and adjust exposure for a single image while it is open.

### PQ output

- PNG with BT.2020 primaries and PQ transfer, tagged with `cICP`.
- Values have 12-bit precision. PNG only offers 8 or 16 bits, so they are stored as 16-bit with the lowest 4 bits zero, which compresses about a third smaller. One 12-bit step is below the visible threshold.
- HDR monitor pixels keep their absolute brightness.
- SDR monitor white is placed at the HDR monitor's SDR white level, so both halves match.
- By default the file is written only if a pixel exceeds SDR white or the sRGB gamut. Settings also offer "always" and "never".

## Files

- **Base folder**: configurable, default `Pictures\Nitpick`.
- **Game subfolders**: optional, on by default. When off, every capture goes in the base folder.
- **File name**: configurable pattern, default `2026-12-21_22-40-15.png`, with `_hdr` added for the PQ file. Name collisions get a numeric suffix.
- **SDR format**: compressed PNG by default. It stores at most 256 colors, which makes files 2 to 3 times smaller. Images with more colors get fine dithering, and large flat areas keep their exact color. Lossless PNG and JPG are optional. Each JPG overwrite loses quality.
- The clipboard and the PQ file are never reduced to 256 colors. An image with partly transparent pixels is saved as lossless PNG.
- Files are written to a temporary file and then renamed, so a crash cannot leave a partial image.

## Clipboard

- The clipboard receives the SDR image. "Copy HDR" is a separate command, because some apps show PQ PNG files with wrong colors.
- A capture is copied before its files are encoded. The clipboard PNG uses fast compression and the saved file uses better compression.
- Each completed edit in the editor replaces the clipboard contents. Saving is not required. Drawing, moving, or resizing an object counts as one edit, on release. Text counts when text entry ends.
- The copy is made after a short pause, or at once when the user switches to another app, so it never interrupts drawing.
- Undo and redo also update the clipboard.
- The Copy button and Ctrl+C copy the finished image again, for when something else was copied in between.
- Automatic copies and in-progress edits are excluded from clipboard history and cloud sync. This keeps uncensored images and intermediate steps out of Win+V. Copies made on save, with the Copy button, or with Ctrl+C are allowed in history.

## Notifications

- A toast shows the thumbnail. Clicking it opens the editor. Buttons offer "Show in folder" and "Delete".
- A sound confirms the capture, because Windows can hide toasts during games. Nitpick ships its own sound, because Windows system sounds are silent when the sound scheme is "No Sounds". Any other WAV file can be chosen. `Assets\CREDITS.txt` names the author of the default sound.
- A previous toast is dismissed before the next capture, so it does not appear in the image.
- The tray menu also has "Edit last capture" and "Open folder".

## Settings

- The tray menu opens a settings window. Every change is saved and applied at once, and a change that cannot work is refused with the reason.
- Hotkeys are set by pressing them. A plain letter or navigation key is refused, because it would stop working in every other app.
- Single games can have their own name and tone curve, and an app can be marked as a game or not a game. Games are added from a list of open apps or by choosing the executable.
- Settings are stored in `settings.json`, which can also be edited by hand.

## Editor

- **Tools**: select, pencil, marker, arrow, rectangle, text, numbered items, censor, and crop.
- The editor opens with the last used drawing tool. The first time, that is the pencil.
- The toolbar holds the tools and colors. Options of the current tool, such as size, font, and fill, are in a small bar that floats below it. The bar is hidden when there is nothing to set, as with the select tool.
- A rectangle has an outline color and an optional fill color. The options bar shows both, and swatches change the one that is active there.
- Buttons show the capture in its folder and open the settings window.
- **Censor**: solid fill by default. Pixelate and blur are available, but they can sometimes be reversed.

### Editable objects

The captured image never changes while the editor is open. Each annotation is a separate vector object drawn on top of it:

- Every object can be selected, moved, restyled, reordered, duplicated, and deleted at any time.
- Arrows have draggable endpoints. Rectangles, markers, and censor areas have resize handles. Text can be retyped.
- Numbered items renumber automatically when one is removed. Click to place a number, drag to add a pointer, and type to add a caption.
- A pencil stroke is stored as points and drawn as a smoothed path. It is moved, scaled, and restyled as a whole; individual points are not editable.
- A crop can be adjusted until it is applied with the button or Enter. Esc cancels it. Choosing another tool, copying, or saving applies it too. Hidden areas can be restored later.
- Censor areas read from the captured image, so moving one reveals what it covered.

### Drawing and selecting

- A tool stays active after drawing. A new shape, text, or number shows its handles for immediate adjustment.
- With a drawing tool, dragging draws a new object, even when it starts on another one. This makes it easy to put shapes on top of each other.
- To move an object without changing the tool, click it first and then drag it. Handles that are visible can be dragged at once. The text tool moves existing text directly.
- The pencil and marker always draw, and show no handles afterwards. Holding Ctrl temporarily switches to the select tool.
- Holding Shift draws a straight pencil or marker line.
- Ctrl+C always copies the finished image. Ctrl+D duplicates the selected object.
- The canvas previews the SDR result by default, because that is what gets pasted. On an HDR monitor it can switch to the PQ result.

### Zoom

- The editor opens in fit mode: the whole image is visible, scaled down if needed but never above 100%.
- Fit mode recalculates continuously while the window is resized, when it moves to another monitor, and after a crop is applied.
- Zooming manually leaves fit mode. The chosen level then stays fixed during resizing, and the center of the view stays in place.
- Ctrl+wheel zooms toward the cursor. Ctrl+0 returns to fit mode, and Ctrl+1 sets 100%. Dragging with the middle mouse button pans.
- The current zoom level is always visible. Clicking it lists fit mode and preset levels.
- 100% means one image pixel per physical screen pixel, regardless of Windows display scaling.
- Handles and their grab areas keep the same on-screen size at every zoom level. Annotation sizes are in image pixels, so zooming never changes the saved result.
- The editor window's first size follows the image, limited to the monitor's work area.

### Color and size

Color and size work the same way for every tool that uses them:

- The color swatches are always on screen, and the size slider is visible for every tool that has a size. Neither is ever inside a menu or flyout.
- Keys 1 to 8 pick a swatch. The mouse wheel changes the size. Ctrl+wheel zooms.
- Right-clicking the canvas opens the same colors and sizes at the cursor.
- The cursor shows the current color and actual size before drawing.
- Swatches are editable. The last three picked or typed colors appear next to them.
- The eyedropper can be dragged from its button onto the image, or clicked and then used with a second click. A magnifier shows the pixels around the cursor and the color that will be picked.
- The size can be typed as a number. For text it is the font size, and text also has a font and a bold option. While text is being typed, color, size, and font change that text.
- Each tool remembers its last color and size, including after a restart. The first size follows the captured monitor's scaling.
- Otherwise, changes apply to the next object. If an object was explicitly selected by clicking it, changes apply to that object instead and leave the tool's settings alone.

The layout and look will be refined through daily use.

### Shortcuts

| Key | Action |
| --- | --- |
| V, P, M, A, R, T, N, X, C | Select, pencil, marker, arrow, rectangle, text, number, censor, crop |
| 1 to 8 | Pick a swatch |
| I | Pick a color from the image |
| Mouse wheel, `[` and `]` | Change the size |
| Shift while drawing | Straight line, square, or 45 degree steps |
| Ctrl while clicking | Select instead of draw |
| Ctrl+Z, Ctrl+Y | Undo, redo |
| Ctrl+S, Ctrl+C | Save, copy the finished image |
| Ctrl+D, Delete | Duplicate, delete the selected object |
| Arrow keys | Move the selected object by 1 pixel, or 10 with Shift |
| Page Up, Page Down | Bring forward, send backward |
| Enter | Apply the crop |
| Esc | Finish typing, cancel the crop, or clear the selection |
| Ctrl+wheel, Ctrl+0, Ctrl+1 | Zoom, fit, 100% |

Right-clicking a swatch stores the current color in it. While text or a caption is being typed, letters go to the text; Esc or a click elsewhere finishes it.

### Saving

- Saving overwrites the original SDR and PQ files. No unedited copy is kept.
- Objects stay editable after saving, and undo still works, until the editor closes. Closing makes the last saved result permanent.
- Closing with unsaved edits asks first.
- Each capture opens in its own editor window.
- Annotations and censoring apply to the SDR file, the PQ file, and the clipboard.
- If an edit removes all HDR content, saving also removes the PQ file, unless PQ output is set to "always".

## Architecture

- **Runtime**: C# on .NET 11.
- **Tray app**: Windows Forms for the message loop, tray icon, and overlay windows. The settings window uses WPF, like the editor.
- **Editor UI**: WPF with its Windows 11 theme, on a thread of its own. It is part of .NET, so it adds no dependency or packaging step, unlike WinUI 3. WPF cannot display HDR, so the canvas is a native child window with Direct2D on an FP16 swap chain, like the region overlay.
- **Canvas timing**: the canvas draws at most one frame per monitor refresh, always from the newest input. Redraws must not use a WPF priority of `Input` or lower, because WPF holds that work back while mouse messages arrive, which stalls drawing during every stroke.
- **Annotation rendering**: annotations are drawn in linear light over either the tone-mapped image or the HDR original. The canvas, SDR file, PQ file, and clipboard share this code, so they match. Annotation colors are exact in SDR and relative to SDR white in PQ.
- **Overlay**: one window per monitor, because monitors differ in HDR state and scaling.
- **Capture API**: Windows.Graphics.Capture, with Desktop Duplication as the fallback. Whether the fallback helps with exclusive fullscreen games is still open **(prototype)**.
- **No injection**: Nitpick never hooks or injects into games, because of anti-cheat software.

Known limits:

- Open Start menus and notification panels stay above the region overlay, because Windows places them in a higher layer.
- Exclusive fullscreen capture is best effort. Nitpick retries a black frame with the other API and warns if it stays black. It cannot detect a stale frame yet.
- Overlays such as RTSS appear in captures.
- DRM-protected windows are black.
- Region mode takes focus from a game, which can pause or minimize it.
- Only the most recent capture can be opened in the editor, and only until Nitpick exits. Earlier editor windows stay open.
- If the graphics driver restarts while an editor is open, that editor has to be reopened.

## Preparing for video and GIF

Version 1 contains no recording code. These four constraints avoid a rewrite later:

1. The capture layer delivers timestamped GPU frames. A screenshot takes one frame from it.
2. Tone mapping runs on the GPU, and its parameters are explicit inputs. Video needs fixed parameters, because a curve that adapts to each frame would flicker.
3. Region selection returns a region and does not perform the capture itself.
4. File naming and folder rules do not depend on the file type.

Decisions left for later: codecs, HDR video, audio sources, and GIF size limits. Recording also makes two capture questions more important: whether the border can be hidden, and whether capture disables variable refresh rate in games.

## Prototype

The prototype is `tools/Nitpick.Prototype`, a command-line tool plus test windows that draw known colors on the monitors. Run it without arguments for its commands. It saves raw FP16 captures, so curves can be compared again without a new capture.

Results on Windows 11 26H2 with one HDR monitor (SDR white 200 nits) and one rotated SDR monitor. Both capture APIs gave the same answers:

| Question | Result |
| --- | --- |
| Do all 256 SDR levels survive capture unchanged? | Yes, every tested pixel on both monitors, in gray, red, green, and blue |
| Does a window spanning both monitors show a seam? | No in SDR. In PQ the halves differ by less than 0.5 nits, about one 12-bit step |
| Do decoded PQ values match the known brightness? | Yes, within 0.1% from 50 to 1500 nits, including a color outside sRGB |
| Is the rotated monitor upright? | Yes |
| Can an unpackaged app hide the capture border? | Yes, so packaging is optional |
| What do real games return? | One borderless HDR game was captured correctly. Exclusive fullscreen is not tested yet |
| Which highlight curve looks best? | Too close to call in one game scene, so it is a setting. Balanced is the game default |

In that scene, 1.6% of pixels were brighter than SDR white. Balanced kept about as much highlight detail as Soft while visibly changing 2% of pixels instead of 6%. A shoulder starting at 0.75 kept the least detail and was dropped.

The prototype tone maps on the CPU. Version 1 moves this to the GPU, as described in [Preparing for video and GIF](#preparing-for-video-and-gif).

## Distribution

Nitpick is for personal use first, then friends or a GitHub release. Nothing may depend on one PC's paths or monitors. The prototype showed that packaging is not required for capture. Signing and installer choices are still open.
