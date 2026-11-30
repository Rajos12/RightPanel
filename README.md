# RightPanel

An experimental Windows utility for placing the desktop inside the working portion of a damaged monitor. It uses Windows Display Configuration and NVIDIA NVAPI to request a logical desktop and a separate physical image region.

![RightPanel showing the active mode and selected working area](screenshot.png)

**Experimental.** Display-driver behavior varies. A backup display or another way to recover display settings can be helpful. Fullscreen video in specific browsers and players has not yet been verified. Exclusive fullscreen games may reset or center the image.

## Download

[Download RightPanel.exe](https://github.com/Rajos12/RightPanel/releases) · Windows 11 x64, NVIDIA GPU and driver, one active display. The executable is unsigned.

## How to use

1. Run RightPanel.exe and open **Setup wizard** / **Мастер настройки**. Drag the frame around the part of the display you can see. Open the wizard with Ctrl+Shift+S from the main window or from the tray menu. Use the arrow keys to move its window if it opens in the damaged area. The main window also supports manual coordinates and refresh rate.
2. Start the test from the wizard, or select **Test mode** / **Проверить режим** in the main window. If the picture is usable, confirm within 15 seconds. A separate process requests restoration if the trial is not confirmed.
3. To restore a confirmed configuration, select **Restore** / **Восстановить** or press Ctrl+Alt+F11 while RightPanel is running. The interface reports when the hotkey cannot be registered.
4. Profiles are saved locally. Closing the window hides the application in the system tray. Autostart is optional. Use the **RU / EN** selector in the top-right corner to switch languages. RightPanel remembers your choice. Pick a preset under **Accent color** / **Акцентный цвет**, or use **+** to choose your own. The accent and matching dark palette update immediately and are saved locally.

The built-in example uses X=679, Y=0 and 1881 × 1080. You can enter another rectangle inside the current physical display dimensions. If a custom NVIDIA mode with the same dimensions already exists, the app refuses to overwrite it. The active state and backup are stored in %LOCALAPPDATA%\RightPanel.

## Test results and limitations

- Tested on a GeForce GTX 1650, C30SK PRO, Windows 11 and HDMI at 180 Hz. Windows reported 1881 × 1080 logical and 2560 × 1080 physical, with the desktop image region at X=679. Physical pixel placement was not independently measured.
- Trial timeout and manual restoration after confirmation were tested. This does not guarantee recovery after power loss, a driver hang or a topology change.
- A DXGI borderless test retained the CCD configuration. Browser and player fullscreen video, reboot persistence, input latency and FPS have not been verified.
- In a DXGI exclusive fullscreen test the driver centered the 1881-pixel source at X=339, exposing part of the image to the damaged area. This release does not correct that behavior.
- The tested HDMI connection reports 60, 120 and 180 Hz at 2560 × 1080. 200 Hz depends on the monitor input, cable and driver modes and was not tested.
- Multiple active monitors are not supported. The new wizard and arbitrary signal dimensions have not been verified on physical NVIDIA hardware.

## Build from source

From a Windows PowerShell prompt in this directory, run .\build.ps1. The build uses the Windows .NET Framework C# compiler and system assemblies.

## Background

This experiment was motivated by [ScreenShift](https://github.com/Bluremind/ScreenShift). Review the [ScreenShift license](https://github.com/Bluremind/ScreenShift/blob/main/LICENSE) separately when using its original code or binaries. RightPanel uses Windows CCD and NVIDIA NVAPI.

The repository currently has no declared open-source license.
