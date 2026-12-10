# MagicTrackpadForcePeek

English | [简体中文](README.zh-CN.md)

**Force Click enhancements, multi-finger Taptic Engine haptics, and a WinUI 3 unified settings center for Apple Magic Trackpad on Windows 11 (ARM64 / x64).**

Built on top of the Microsoft-signed [vitoplantamura/MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) v2.3 driver's raw pressure reports and user-mode haptic interface (`\\.\AmtPtpHapticDeviceUm`). No kernel driver modifications, no disabling Secure Boot, and no Test Signing required.

---

## Features

### 1. Silent Background Daemon (`TrackpadForcePeek.exe`)
An ultra-lightweight single-file background process (zero windows, zero taskbar icons, zero tray clutter) with automatic 2-second hot-reloading of `config.json`:

- **Single-Finger Force Click (2-stage deep Taptic feedback)**:
  - **Desktop / File Explorer / Files**: Triggers **PowerToys Peek** quick preview (automatically reads your PowerToys Peek shortcut, with an option to activate only while Peek is running)
  - **Browser Links** (detects `IDC_HAND` cursor): Opens links in a new background tab (`Ctrl+Click`)
  - **Text Fields / Other Apps**: Automatically copies (`Ctrl+C`) when text is selected (silent no-op when nothing is selected)
- **Three-Finger Force Click**: Clean overwrite paste (`Ctrl+V`) without cancelling active text selection or triggering right-click menus
- **Four-Finger Force Click**: Opens Windows Clipboard History (`Win+V`)
- **Multi-Finger Gesture & Pinch Taptic Haptics** (centroid tracking + turnaround re-anchoring + lift-off debounce):
  - **Three-Finger Swipe**: Stepwise tactile ticks for app switching / Task View
  - **Four-Finger Swipe**: Stepwise tactile ticks for switching virtual desktops
  - **Three- / Four-Finger Tap**: Subtle tap feedback
  - **Two-Finger Pinch-to-Zoom**: Crisp detent ticks (`Tick`) per zoom step

### 2. WinUI 3 Unified Settings Center (`WinUI3Settings`)
Native Windows 11 Fluent Design with Mica backdrop and system accent color:

1. **Driver & Native Click**: All official v2.3 driver registry parameters, live battery status, 3-band click/release waveform sliders with live haptic test, instant driver reload, and undo support
2. **Force Click Enhancements**: Pressure thresholds, hold delay, single-finger copy / three-finger paste / four-finger clipboard history toggles & force sliders, and custom Force Click haptic waveforms
3. **Multi-Finger & Gesture Haptics**: Step distances, cooldowns, custom haptic intensities for 3-/4-finger swipes, and pinch-to-zoom detent step tuning
4. **Live Touch Visualizer**: Embedded **Direct3D 11 + HLSL GPU renderer** (3D depressed mesh grid / pressure contours / soft glow + Force Click shockwaves & progressive charge buzz + real-time 5-finger telemetry)
5. **Service & Tools**: Start/stop/restart daemon, silent auto-start toggle, pressure calibration, and swipe diagnostics

---

## Requirements

- **OS**: Windows 11 (tested on ARM64; also supports x64)
- **Hardware**: Apple Magic Trackpad 2 / 3 (Bluetooth or USB-C)
- **Driver**: [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) **v2.3+** with `AllowNonAdminAccess` enabled (required for non-admin user-mode haptic actuation)
- **Optional**: [Microsoft PowerToys](https://github.com/microsoft/PowerToys) (with Peek enabled for file quick-preview)
- **Important (for 3- & 4-Finger Force Click)**: Disable Windows' built-in three-finger and four-finger tap actions to avoid conflicts — go to **Settings → Bluetooth & devices → Touchpad → Three-finger gestures / Four-finger gestures → Taps → Nothing**.

---

## Build Instructions

### 1. Build the Background Daemon (`TrackpadForcePeek.exe`)
Compiles directly with the built-in .NET Framework 4.x `csc.exe` (no external dependencies):

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /platform:anycpu /out:TrackpadForcePeek.exe /reference:System.Windows.Forms.dll /reference:System.Core.dll TrackpadForcePeek.cs
```

### 2. Build the WinUI 3 Settings Center (requires .NET 8 SDK)

```powershell
# ARM64
dotnet build WinUI3Settings\TrackpadSettingsWinUI.csproj -c Release -p:Platform=ARM64 -r win-arm64 -o WinUI3Settings\out

# x64
dotnet build WinUI3Settings\TrackpadSettingsWinUI.csproj -c Release -p:Platform=x64 -r win-x64 -o WinUI3Settings\out
```

### 3. Utility Scripts
- `manage_startup.ps1`: Install or uninstall silent auto-start (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`)
- `calibrate.bat`: Launch live pressure & haptic calibration console (`TrackpadForcePeek.exe --calibrate`)
- `debug_swipe.bat`: Launch 3-/4-finger swipe telemetry diagnostics (`TrackpadForcePeek.exe --swipe-debug`)

---

## Secondary Development (Adding New Features)

The project is intentionally kept simple and modular so you can easily add your own Force Click actions, multi-finger gestures, or UI settings.

### Project Structure
- `TrackpadForcePeek.cs` — Self-contained background daemon:
  - `AppConfig` — JSON config fields & hot-reload parser
  - `HapticEngine` — Non-blocking Taptic Engine actuation queue (`\\.\AmtPtpHapticDeviceUm` for Bluetooth, named pipe for USB)
  - `TrackpadWindow.HandleReport()` — Raw Input HID parser (`btnDown`, `touchingCount`, `pressure`, centroid `avgX`/`avgY`) & Force Click state machines
  - `TrackpadWindow.GetForegroundContext()` / `HandleForceClick()` — Context-aware single-finger Force Click dispatcher
  - `TrackpadWindow.HandleMultiFingerHaptics()` — Multi-finger swipe, tap, and pinch-to-zoom haptic logic
- `WinUI3Settings/` — WinUI 3 Unified Settings Center:
  - `Services.cs` — Driver registry/IOCTL bridge & `ForcePeekConfig` (`config.json` load/save)
  - `MainWindow.xaml` / `MainWindow.xaml.cs` — Fluent UI pages and bindings
  - `Localization.cs` — Chinese/English string map (`ZhToEn`)
  - `LiveVisualizer.cs` / `GpuTrackpadSurface.cs` — Raw Input live reader & Direct3D 11 HLSL renderer

### How to Add a New Feature

1. **Add a context-aware Single-Finger Force Click action** (e.g., `F12` Go to Definition in VS Code, or toggle Always-on-Top on titlebars):
   - Add a new enum entry to `ForegroundContext` in `TrackpadForcePeek.cs`.
   - Detect the target process/window/cursor inside `GetForegroundContext()`.
   - Dispatch your action (e.g. `SendShortcut(...)` + `_haptic.Fire(...)`) inside `HandleForceClick()`.

2. **Add a new Multi-Finger Force Click or Gesture**:
   - Add your toggle/threshold fields to `AppConfig` and `AppConfig.Load()` in `TrackpadForcePeek.cs` (and add defaults to `config.json`).
   - Implement the trigger logic in `HandleReport()` (using `btnDown`, `touchingCount`, `pressure`) or `HandleMultiFingerHaptics()` (using centroid `avgX`, `avgY`).
   - Recompile `TrackpadForcePeek.exe` with `csc.exe` (takes ~1 second).

3. **Expose the new setting in the WinUI 3 Settings Center** *(optional)*:
   - Add the same fields to `ForcePeekConfig` (`Load` and `Save`) in `WinUI3Settings/Services.cs`.
   - Add controls (`ToggleSwitch` / `Slider`) in `WinUI3Settings/MainWindow.xaml` and bind them in `MainWindow.xaml.cs` (`SyncDaemonControlsFromModel`, `BtnSaveConfig_Click`, `HasUnsavedConfigChanges`).
   - Add English translations for any new UI labels in `WinUI3Settings/Localization.cs` (`ZhToEn`).

4. **Custom Taptic Engine Waveforms**:
   - Waveforms are 24-bit hex values `0xDDSSMM` (`MM` = main pulse `0x00–0x50`, `SS` = sharpness `0x00–0x20`, `DD` = low-freq depth `0x00–0x40`).
   - Call `_haptic.Fire(0x08081E)` (or use presets like `HapticEngine.Tick`, `Soft`, `Light`, `Medium`, `Firm`, `Strong`, `Heavy`).

---

## Credits & License

- **Underlying Precision Touchpad Driver & Haptic Interface**: [vitoplantamura/MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows)
- **Embedded HLSL GPU Shaders** (`MagicTrackpadVisualizer/src/Shaders/*.hlsl`): [casab/MagicTrackpadVisualizer](https://github.com/casab/MagicTrackpadVisualizer) (GPLv2)
- **Co-developed with**: **Antigravity** (Google DeepMind's agentic AI coding assistant) — *Note: the WinUI 3 Settings Center UI was written by Antigravity, so occasional quirky UI glitches may occur; issues and PRs are very welcome!*

This project is licensed under the **GNU General Public License v2.0 (GPLv2)** — see [LICENSE](LICENSE) for details.
