# RightPanel

**English** · [Русский](README.ru.md)

RightPanel fits the Windows desktop into the part of a damaged monitor you can still see. Mark the usable area directly on your monitor with the full-screen setup wizard, try the new mode, and confirm it within 15 seconds. If the trial expires, RightPanel attempts to restore the previous display settings.

[**Download RightPanel 0.5.0 for Windows x64**](https://github.com/Rajos12/RightPanel/releases/download/v0.5.0/RightPanel.exe) · [Release notes](https://github.com/Rajos12/RightPanel/releases/tag/v0.5.0) · [Changelog](CHANGELOG.md)

**Requirements.** Windows 11 x64, .NET Framework 4.8 and an NVIDIA GPU with a compatible driver. Use Extend for multiple displays. The executable is unsigned.

Choose **Monitor** in the top card to select the screen to adjust. Only one monitor can have an active correction at a time. Restore always targets the monitor saved with the original configuration. You can retest an existing RightPanel mode on the same monitor at the same size, including a mode saved by 0.3.0. Restore before changing the corrected monitor or resolution. Keep displays connected during the trial.

## Screenshots

| Russian · Mint | English · Lavender |
| --- | --- |
| ![RightPanel in Russian with the mint accent](screenshot.png) | ![RightPanel in English with the lavender accent](screenshots/rightpanel-en.png) |

**Full-screen setup wizard**

![Full-screen setup wizard showing the selected area, shaded edges, and keyboard shortcuts](screenshots/setup-wizard.png)

Captured from the application with simulated display readings.

## Quick start

1. Open **Setup wizard** from the main window or tray. When the desktop fills the monitor, the wizard opens full-screen. Drag a rectangle around the area you can see, use **Tab** to select an edge, and adjust it with the arrow keys. Arrows move 10 pixels, **Shift** moves 50, and **Ctrl** moves 1. Press **Enter** to review or **Esc** to leave full-screen calibration. If the desktop is already shifted, restore the original mode to calibrate the full monitor.
2. Start the trial and confirm only if the full selected area is visible. The main window also accepts manual coordinates and refresh rate.
3. Use **Restore** or **Ctrl+Alt+F11** to request the original configuration. RightPanel reports if the shortcut is already in use.
4. Use **Diagnostics → Copy report and log** to share display readings, trial results or errors. The local journal is stored in `%LOCALAPPDATA%\RightPanel\diagnostic.log`.

RightPanel remembers your language, accent color and saved profiles. Closing the window hides it in the system tray. Autostart is optional. The app refuses to overwrite an existing NVIDIA custom mode with the requested dimensions.

## NVIDIA replays in 16:9 (experimental)

New in 0.5.0. This option is off by default. It corrects black borders caused by a shifted desktop.

1. Confirm a RightPanel mode. Enable NVIDIA Instant Replay with H.264.
2. Open **Replays 16:9** at the bottom of the window, check the recording folder and enable **Replace new NVIDIA replays in place**. The tray also has a toggle.
3. Keep RightPanel running and use the usual NVIDIA save shortcut. Diagnostics logs processing time.

**Replacements do not keep a backup.** RightPanel watches new `*.DVR.mp4` files in the chosen folder and its subfolders, including files moved there. It does not scan existing clips on startup. It checks NVIDIA metadata, the active monitor region and dark borders in the first frame. Dark scenes and games with their own borders can lead to skipped clips or incorrect cropping.

RightPanel changes the H.264 cropping window and the pixel aspect ratio in both H.264 and MP4. It preserves encoded video and audio samples, the path and NVIDIA tags. Requires progressive 4:2:0 AVC with a trailing `moov` box and a Windows Media Foundation decoder. Display aspect is 16:9 even when file properties show different pixel dimensions. Players may ignore these flags. Missing footage, clipped elements and misplaced cursors cannot be recovered.

Run `tests\run.ps1` for geometry, border and AVC tests. Pass `-Clips` with paths to original NVIDIA AVC recordings from a 1881 × 1080 desktop at X=679 on a 2560 × 1080 signal for optional file tests on temporary copies.

## Test results and limitations

- Tested on a GeForce GTX 1650, C30SK PRO, Windows 11 and HDMI at 180 Hz. Windows reported 1881 × 1080 logical and 2560 × 1080 physical, with the desktop image region at X=679. Physical pixel placement was not independently measured.
- Trial timeout and manual restoration after confirmation were tested. This does not guarantee recovery after power loss, a driver hang or a topology change.
- A DXGI borderless test retained the CCD configuration. Browser and player fullscreen video, reboot persistence, input latency and FPS have not been verified.
- In a DXGI exclusive fullscreen test the driver centered the 1881-pixel source at X=339, exposing part of the image to the damaged area. This release does not correct that behavior.
- The tested HDMI connection reports 60, 120 and 180 Hz at 2560 × 1080. 200 Hz depends on the monitor input, cable and driver modes and was not tested.
- For 0.4.0, Windows validated a proposed 1881 × 1080 desktop with X=679 on the C30SK PRO at 180 Hz alongside an E2242 at 1920 × 1080 and 60 Hz. Actual mode switching and timeout recovery with both monitors connected still need hardware validation.

## Build from source

From a Windows PowerShell prompt in this directory, run `.\build.ps1`. The script prefers the .NET Framework 4.8 Developer Pack reference assemblies and can fall back to the installed .NET Framework 4.8 or newer runtime.

## Background

The left side of my monitor broke. I still had plenty of room to work on the right, but Windows kept using the whole screen. I spent a long time tweaking settings to keep windows out of the damaged area and find a way to watch videos in full screen without losing part of the picture.

While looking for a solution, I came across [ScreenShift](https://github.com/Bluremind/ScreenShift). The source code was public, so I shared it with ChatGPT and started explaining what I wanted to do differently. That's how RightPanel came about.

From there, it was pure vibe coding. I described what I needed, ChatGPT wrote the code, and I ran the app on my PC to see what still needed work. More than anything, I wanted to draw a box around the part of the screen I could see and immediately try out my desktop inside it.

I ended up with an app I use every day. It works the way I wanted it to on my setup. If something similar happened to your monitor, you might find it useful too.

RightPanel uses Windows CCD and NVIDIA NVAPI. If you use ScreenShift's original code or binaries, review the [ScreenShift license](https://github.com/Bluremind/ScreenShift/blob/main/LICENSE) separately.

The repository currently has no declared open-source license.
