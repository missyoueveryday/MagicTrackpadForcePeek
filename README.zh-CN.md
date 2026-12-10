# MagicTrackpadForcePeek

[English](README.md) | 简体中文

Windows 11（ARM64 / x64）下 Apple Magic Trackpad 的 **Force Click 重按增强 + 多指手势 Taptic Engine 震动 + WinUI 3 统一设置中心** 套件。

基于 [vitoplantamura/MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) v2.3 微软签名驱动的底层压感与用户态马达接口，无需修改内核驱动、无需关闭安全启动/开启测试签名，在 Windows 11 上补齐接近 macOS 的压感交互与触觉反馈体验。

---

## 核心功能

### 1. 无感后台守护进程（`TrackpadForcePeek.exe`）
极轻量单文件后台进程（零窗口、零任务栏、零系统托盘），支持 `config.json` 每 2 秒自动热重载：

- **单指重按（Force Click，二段强震反馈）**：
  - **桌面 / 资源管理器 / Files**：自动触发 **PowerToys Peek** 快速预览（自动读取 PowerToys Peek 的快捷键设置，且可配置仅在 Peek 运行时生效）
  - **浏览器链接**（识别手型光标 `IDC_HAND`）：`Ctrl+Click` 后台新标签页打开链接
  - **文本区 / 其他应用**：选中文字时自动 `Ctrl+C` 复制（未选中时静默不误触发）
- **三指重按**：直接 `Ctrl+V` 覆盖粘贴（不取消全选状态，零右键菜单冲突）
- **四指重按**：唤起 Windows 剪贴板历史（`Win+V`）
- **多指手势与缩放 Taptic 震动**（质心追踪 + 折返重锚定 + 抬手防误触）：
  - **三指滑动**：多任务切换 / 任务视图步进轻震
  - **四指滑动**：切换虚拟桌面步进轻震
  - **三指 / 四指轻点**：轻点微震反馈
  - **双指捏合缩放**：按步进触发刻度微震（`Tick`）

### 2. WinUI 3 统一设置中心（`WinUI3Settings`）
原生 Fluent Design + Mica 材质 + 跟随系统主题色：

1. **驱动与原生点按**：整合官方 2.3 驱动全部注册表参数、实时电量显示、原生按下/抬起三段精细波形滑块 + 即时试震 + 一键重载驱动
2. **重按增强（Force Click）**：阈值、延迟、单指复制 / 三指粘贴 / 四指剪贴板历史开关与力度调节、二段震动试震
3. **多指与手势震动**：三指/四指滑动步进、冷却间隔、自定义波形强度、双指捏合刻度调节
4. **实时触控视图**：内嵌 **Direct3D 11 + HLSL GPU 着色器**（3D 网格凹陷 / 压感等高线 / 柔和光晕 + 重按冲击波与蓄力震颤 + 五指实时压力/面积/坐标面板）
5. **后台服务与工具**：守护进程启停/重启、开机自启管理、压力校准与滑动诊断入口

---

## 运行前提

- **系统**：Windows 11（已实测 ARM64，同时支持 x64）
- **硬件**：Apple Magic Trackpad 2 / 3（蓝牙或 USB-C）
- **驱动**：已安装 [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) **v2.3+**，并在驱动设置中开启 `AllowNonAdminAccess`（允许非管理员进程通过 `\\.\AmtPtpHapticDeviceUm` 驱动马达）
- **可选**：[Microsoft PowerToys](https://github.com/microsoft/PowerToys)（启用 Peek 模块用于文件重按预览）
- **注意（使用三指 / 四指重按前必看）**：需要关闭 Windows 系统默认的三指、四指轻击功能以免触发冲突——前往 **设置 → 蓝牙和其他设备 → 触控板 → 三指手势 / 四指手势 → 轻击 → 设为「无操作」**。

---

## 编译方法

### 1. 编译无感后台守护进程（`TrackpadForcePeek.exe`）
使用系统自带的 .NET Framework 4.x `csc.exe` 即可直接编译，无需额外依赖：

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /platform:anycpu /out:TrackpadForcePeek.exe /reference:System.Windows.Forms.dll /reference:System.Core.dll TrackpadForcePeek.cs
```

### 2. 编译 WinUI 3 设置中心（需要 .NET 8 SDK）

```powershell
# ARM64
dotnet build WinUI3Settings\TrackpadSettingsWinUI.csproj -c Release -p:Platform=ARM64 -r win-arm64 -o WinUI3Settings\out

# x64
dotnet build WinUI3Settings\TrackpadSettingsWinUI.csproj -c Release -p:Platform=x64 -r win-x64 -o WinUI3Settings\out
```

### 3. 常用工具脚本
- `manage_startup.ps1`：安装 / 卸载开机无感自启（`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`）
- `calibrate.bat`：启动压力与震动校准控制台（`TrackpadForcePeek.exe --calibrate`）
- `debug_swipe.bat`：启动三指/四指滑动读数诊断控制台（`TrackpadForcePeek.exe --swipe-debug`）

---

## 二次开发指南（如何新增功能）

项目结构刻意保持极简、单文件无第三方依赖（后台进程部分），非常方便按自己的习惯扩展新的重按动作、手势震动或设置项。

### 核心代码结构
- `TrackpadForcePeek.cs` — 独立的后台守护进程：
  - `AppConfig`：`config.json` 配置项定义与热重载解析
  - `HapticEngine`：非阻塞 Taptic Engine 震动队列（蓝牙走 `\\.\AmtPtpHapticDeviceUm`，USB 走命名管道）
  - `TrackpadWindow.HandleReport()`：Raw Input HID 报告解析（`btnDown`、`touchingCount`、`pressure`、质心 `avgX`/`avgY`）以及单指/三指/四指重按状态机
  - `TrackpadWindow.GetForegroundContext()` / `HandleForceClick()`：单指重按的场景识别与分发
  - `TrackpadWindow.HandleMultiFingerHaptics()`：多指滑动、轻点、双指捏合震动逻辑
- `WinUI3Settings/` — WinUI 3 统一设置中心：
  - `Services.cs`：驱动注册表/IOCTL 通信与 `ForcePeekConfig`（`config.json` 读写）
  - `MainWindow.xaml` / `MainWindow.xaml.cs`：界面布局与控件绑定
  - `Localization.cs`：中/英双语文案映射表（`ZhToEn`）
  - `LiveVisualizer.cs` / `GpuTrackpadSurface.cs`：实时触控读取器与 Direct3D 11 HLSL 渲染器

### 新增功能的常见步骤

1. **新增单指重按的场景动作**（例如：在 VS Code 里重按发 `F12` 跳转定义、在窗口标题栏重按置顶窗口）：
   - 在 `TrackpadForcePeek.cs` 的 `ForegroundContext` 枚举里新增一个场景类型；
   - 在 `GetForegroundContext()` 里根据进程名、窗口类名或光标类型判断并返回该场景；
   - 在 `HandleForceClick()` 里加上对应的触发分支（调用 `_haptic.Fire(...)` + `SendShortcut(...)` 或 Win32 API）。

2. **新增多指重按或手势震动**：
   - 在 `AppConfig` 及 `AppConfig.Load()` 中添加新开关/阈值字段（并在 `config.json` 中补上默认值）；
   - 在 `HandleReport()`（判断 `btnDown`、`touchingCount`、`pressure`）或 `HandleMultiFingerHaptics()`（基于质心 `avgX`/`avgY`）中编写触发状态机；
   - 用 `csc.exe` 重编译 `TrackpadForcePeek.exe`（约 1 秒完成）。

3. **把新配置接入 WinUI 3 设置中心**（可选）：
   - 在 `WinUI3Settings/Services.cs` 的 `ForcePeekConfig`（`Load` / `Save`）中同步添加字段；
   - 在 `WinUI3Settings/MainWindow.xaml` 添加 `ToggleSwitch` / `Slider` 控件，并在 `MainWindow.xaml.cs` 的 `SyncDaemonControlsFromModel`、`BtnSaveConfig_Click`、`HasUnsavedConfigChanges` 中绑定；
   - 在 `WinUI3Settings/Localization.cs` 的 `ZhToEn` 字典里补上新增文案的英文翻译。

4. **自定义 Taptic 震动波形**：
   - 波形编码为 24 位十六进制 `0xDDSSMM`（`MM` = 主脉冲 `0x00–0x50`，`SS` = 高频清脆度 `0x00–0x20`，`DD` = 低频余震 `0x00–0x40`）；
   - 代码里直接调用 `_haptic.Fire(0x08081E)`，或使用内置预设 `HapticEngine.Tick` / `Soft` / `Light` / `Medium` / `Firm` / `Strong` / `Heavy`。

---

## 致谢与协议（Credits & License）

- **底层触控板驱动与用户态马达接口**：[vitoplantamura/MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows)
- **实时视图内嵌的 HLSL 着色器**（`MagicTrackpadVisualizer/src/Shaders/*.hlsl`）：[casab/MagicTrackpadVisualizer](https://github.com/casab/MagicTrackpadVisualizer)（GPLv2）
- **AI 协作开发**：**Antigravity**（Google DeepMind）—— *注：WinUI 3 设置中心的 UI 由 Antigravity 编写，偶尔可能会出现一些奇怪的 UI 小 bug，欢迎提 Issue 或 PR 一起完善！*

本项目遵循 **GNU General Public License v2.0（GPLv2）** 开源协议，详见 [LICENSE](LICENSE)。
