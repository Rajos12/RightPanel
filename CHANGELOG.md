# Changelog

## 0.5.0

### Откаты NVIDIA в 16:9

RightPanel может автоматически убрать чёрные поля в новых мгновенных повторах NVIDIA и задать формат показа 16:9. Функция экспериментальная и по умолчанию выключена.

1. Скачайте **RightPanel.exe** из раздела **Assets**. Подтвердите режим экрана в RightPanel и выберите H.264 в настройках записи NVIDIA.
2. Откройте **Откаты 16:9** внизу окна. Проверьте папку и включите **Заменять новые откаты NVIDIA на месте**.
3. Оставьте RightPanel в трее. Сохраняйте повторы привычной комбинацией NVIDIA. Время обработки появится в диагностике.

**Новые файлы заменяются без резервной копии.** RightPanel проверяет первый кадр и область монитора. Он меняет параметры показа H.264 и MP4, сохраняя исходные видео и звук, имя файла и метки NVIDIA. FFmpeg устанавливать не нужно.

Поддерживаются совместимые записи H.264 `*.DVR.mp4` в выбранной папке и её подпапках. На тёмных сценах определение полей может ошибаться. Некоторые проигрыватели игнорируют настройки обрезки и пропорций. Длительность записи по-прежнему задаёт NVIDIA.

### NVIDIA replays in 16:9

RightPanel can now remove black borders caused by a shifted desktop and set a 16:9 display aspect ratio for new NVIDIA Instant Replays. This experimental feature is off by default.

1. Download **RightPanel.exe** under **Assets**. Confirm a display mode in RightPanel and select H.264 in NVIDIA capture settings.
2. Open **Replays 16:9** at the bottom of the window, check the recording folder and enable **Replace new NVIDIA replays in place**.
3. Leave RightPanel in the tray and use your usual NVIDIA replay shortcut. Diagnostics shows processing time.

**New files are replaced in place without a backup.** RightPanel checks the first frame against the monitor region. It updates H.264 and MP4 display parameters while preserving video and audio samples, filenames and NVIDIA tags. No FFmpeg installation is required.

Supports compatible H.264 `*.DVR.mp4` recordings in the selected folder and its subfolders. Dark scenes can confuse border detection. Some players ignore crop or aspect ratio flags. NVIDIA still controls the recording duration.

Windows 11 x64 · .NET Framework 4.8 · NVIDIA GPU · Unsigned executable

## 0.4.0

- Choose **Monitor** in the main window to adjust one screen on an extended Windows desktop. The preview, refresh rate, full-screen calibration and confirmation window follow your selection.
- RightPanel checks the other screens before saving a trial. Their resolution and refresh rate should stay unchanged. Windows desktop coordinates may shift to keep adjacent screens connected.
- Retest a mode saved by 0.3.0 on the same monitor at the same size, even after connecting another display. **Restore** targets the original monitor. Restore before switching the correction to another screen or size.
- Diagnostics now list all active monitors, their positions and available refresh rates.

Use **Extend** in Windows. One monitor can be corrected at a time. Confirm within 15 seconds only if the picture looks right on both screens. **Ctrl+Alt+F11** requests restoration.

Windows validated a proposed 1881 × 1080 desktop at 180 Hz on a C30SK PRO alongside an E2242 at 1920 × 1080 and 60 Hz. This check did not switch display modes. The executable is unsigned.

## 0.3.0

- Added full-screen calibration. Drag a rectangle directly over the usable part of the monitor. RightPanel shades the area outside it and opens the review step within the selected region where possible.
- Added keyboard adjustment. Tab selects an edge, arrows move it 10 pixels, Shift moves it 50, and Ctrl moves it 1. The same increments move the windowed wizard.
- Kept the windowed diagram available when the desktop is already shifted or scaled. Restore the original mode to calibrate the whole display.
- Added a screenshot of the full-screen wizard to the README.

## 0.2.6-alpha

I’m sorry I released 0.2.5 before I’d tested it thoroughly on Windows. Some buttons drew over each other, and a follow-up test build could fail to start when reading saved profiles. I should have caught both before sharing those builds.

- Reworked how Material You buttons are drawn to prevent neighboring labels and backgrounds from appearing over them.
- Fixed loading saved profiles on .NET Framework 4.8 and pinned the build to its reference assemblies.
- Added a copyable diagnostics log covering startup, display detection, trial confirmation and restoration.
- Updated the main window and the README screenshots.

## 0.2.5-alpha

### Added

- A bilingual setup wizard for selecting the visible part of a damaged display, reviewing the settings and testing the result.
- Arrow-key positioning for moving the wizard into view, plus a tray command and Ctrl+Shift+S in the main window.
- A confirmation screen with a 15-second countdown, manual cancellation and a result after the trial ends.

### Changed

- The preview, coordinate limits and display trial use the current physical signal dimensions instead of always assuming 2560 × 1080.
- The wizard uses the display's current refresh rate. The main panel retains manual refresh-rate control.
- Saved profiles that do not fit the current display are hidden from the picker and retained on disk.

### Compatibility

- Hardware mode changes still require a single supported NVIDIA display. Behavior depends on the display driver.
- The existing recovery worker handles trial rollback. A game in exclusive fullscreen may still change the image placement.
