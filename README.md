# RightPanel

RightPanel fits the Windows desktop into the part of a damaged monitor you can still see. Mark the usable area directly on your monitor with the full-screen setup wizard, try the new mode, and confirm it within 15 seconds. If the trial expires, RightPanel attempts to restore the previous display settings.

[**Download RightPanel 0.3.0**](https://github.com/Rajos12/RightPanel/releases/tag/v0.3.0) · [Changelog](CHANGELOG.md)

**Requirements.** Windows 11 x64, .NET Framework 4.8, an NVIDIA GPU with a compatible driver, and a single active display. The executable is unsigned.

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

## Test results and limitations

- Tested on a GeForce GTX 1650, C30SK PRO, Windows 11 and HDMI at 180 Hz. Windows reported 1881 × 1080 logical and 2560 × 1080 physical, with the desktop image region at X=679. Physical pixel placement was not independently measured.
- Trial timeout and manual restoration after confirmation were tested. This does not guarantee recovery after power loss, a driver hang or a topology change.
- A DXGI borderless test retained the CCD configuration. Browser and player fullscreen video, reboot persistence, input latency and FPS have not been verified.
- In a DXGI exclusive fullscreen test the driver centered the 1881-pixel source at X=339, exposing part of the image to the damaged area. This release does not correct that behavior.
- The tested HDMI connection reports 60, 120 and 180 Hz at 2560 × 1080. 200 Hz depends on the monitor input, cable and driver modes and was not tested.
- The latest test build applied and saved an 1881 × 1080 desktop with X=679 on the C30SK PRO at 180 Hz. Other monitors and the wizard’s timeout behavior in this build still need hardware validation.

## Build from source

From a Windows PowerShell prompt in this directory, run `.\build.ps1`. Install the .NET Framework 4.8 Developer Pack for the SDK reference assemblies.

## Background

This experiment was motivated by [ScreenShift](https://github.com/Bluremind/ScreenShift). Review the [ScreenShift license](https://github.com/Bluremind/ScreenShift/blob/main/LICENSE) separately when using its original code or binaries. RightPanel uses Windows CCD and NVIDIA NVAPI.

The repository currently has no declared open-source license.
