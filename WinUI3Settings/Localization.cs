using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace TrackpadSettingsWinUI
{
    public static class L10n
    {
        public static bool IsChinese { get; set; } =
            CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        public static string T(string zh, string en) => IsChinese ? zh : en;

        private static readonly ConditionalWeakTable<object, Dictionary<string, string>> _originals = new();

        private static readonly Dictionary<string, string> ZhToEn = new(StringComparer.Ordinal)
        {
            // Window & Header
            ["Magic Trackpad 统一设置中心"] = "Magic Trackpad Settings Center",
            ["v2.3 驱动 + Force Click + Taptic 增强"] = "v2.3 Driver + Force Click + Taptic Enhancements",

            // NavigationView Menu
            ["驱动与原生点按"] = "Driver & Native Click",
            ["重按增强 (Force Click)"] = "Force Click",
            ["多指与手势震动"] = "Multi-Finger & Haptics",
            ["实时触控视图"] = "Live Touch Visualizer",
            ["后台服务与工具"] = "Service & Tools",
            ["正在读取电量..."] = "Reading battery...",
            ["刷新状态"] = "Refresh",

            // Page 1: Driver
            ["Taptic Engine 原生点按反馈（驱动底层 0ms 零延迟）"] = "Taptic Engine Native Click Feedback (0ms Driver-Level)",
            ["比官方控制面板更精细：可独立调节「按下」与「抬起回弹」三段波形，点击试震即时感受。"] = "Finer control than the official panel: tune 3-band click and release waveforms independently and test live.",
            ["macOS 轻"] = "macOS Light",
            ["macOS 中"] = "macOS Medium",
            ["macOS 重"] = "macOS Firm",
            ["清脆微动 (重按/轻弹)"] = "Crisp Switch (Firm/Light)",
            ["静默点按"] = "Quiet Click",
            ["驱动高级参数（同步写入蓝牙与 USB 驱动）"] = "Advanced Driver Parameters (Synced to Bluetooth & USB)",
            ["点击应用后会写入注册表并立即通知驱动重载（修改非管理员马达权限需重连触控板生效）。"] = "Writes to the registry and reloads both drivers immediately (toggling AllowNonAdminAccess requires reconnecting the trackpad).",
            ["允许非管理员程序控制马达 (AllowNonAdminAccess)"] = "Allow non-admin apps to trigger haptics (AllowNonAdminAccess)",
            ["已开启（二段震动必需）"] = "Enabled (required for Force Click haptics)",
            ["已关闭"] = "Disabled",
            ["驱动层防手掌误触 (PalmRejection)"] = "Driver-level palm rejection (PalmRejection)",
            ["开启"] = "On",
            ["关闭"] = "Off",
            ["忽略邻近误触手指 (IgnoreNearFingers)"] = "Ignore nearby accidental fingers (IgnoreNearFingers)",
            ["忽略物理按压手指的移动 (IgnoreButtonFinger)"] = "Ignore movement of clicking finger (IgnoreButtonFinger)",
            ["禁用物理按压左键 (ButtonDisabled)"] = "Disable physical click button (ButtonDisabled)",
            ["禁用"] = "Disabled",
            ["正常"] = "Normal",
            ["反转触控板方向 180° (InvertMovement)"] = "Invert trackpad orientation 180° (InvertMovement)",
            ["反转"] = "Inverted",
            ["高压力锁定光标 (StopPressure)"] = "Lock cursor at high pressure (StopPressure)",
            ["大面积锁定光标 (StopSize)"] = "Lock cursor at large contact area (StopSize)",
            ["应用驱动设置并立即重载"] = "Apply Driver Settings & Reload",
            ["撤销未保存修改"] = "Undo Unsaved Changes",

            // HapticEditorPanel
            ["原生按下反馈 (FeedbackClick)"] = "Native Press Feedback (FeedbackClick)",
            ["原生抬起回弹 (FeedbackRelease)"] = "Native Release Feedback (FeedbackRelease)",
            ["重按二段震动强度 (Force Click)"] = "Force Click Haptic Intensity",
            ["三指震动强度"] = "Three-Finger Haptic Intensity",
            ["四指震动强度"] = "Four-Finger Haptic Intensity",
            ["试震"] = "Test",
            ["震动强度"] = "Intensity",
            ["清脆度"] = "Sharpness",
            ["厚重感"] = "Depth",

            // Page 2: Force Click
            ["压感触发阈值与二段震动"] = "Force Thresholds & Secondary Haptic",
            ["妙控板普通轻单击约 25%~37%（64~93），推荐重按阈值 55%~70%（140~175）；括号内为原始传感器读数。"] = "Normal clicks typically read ~25%–37% (64–93). Recommended Force Click threshold: 55%–70% (140–175); raw sensor values shown in parentheses.",
            ["单指重按触发力度"] = "1-Finger Force Threshold",
            ["重按复位力度"] = "Release Reset Threshold",
            ["重按确认时间"] = "Force Hold Time",
            ["重按允许手指晃动"] = "Max Finger Drift",
            ["启用用户态 Taptic 震动反馈（总开关）"] = "Enable user-mode Taptic feedback (Master Switch)",
            ["文件管理器 → PowerToys Peek 预览"] = "File Managers → PowerToys Peek Preview",
            ["仅在 PowerToys Peek 运行时启用文件预览重按（不影响其他功能）"] = "Only trigger Peek when PowerToys Peek is running (other features stay active)",
            ["跟随 Peek"] = "Follow Peek",
            ["始终启用"] = "Always On",
            ["PowerToys Peek 关闭时退出后台进程"] = "Exit background daemon when PowerToys Peek closes",
            ["跟随退出"] = "Exit with Peek",
            ["保持后台"] = "Stay Resident",
            ["额外文件管理器进程名（逗号分隔，已内置桌面与原生资源管理器）"] = "Extra file manager process names (comma-separated; Desktop & Explorer built-in)",
            ["浏览器重按链接"] = "Browser Force Click on Links",
            ["在浏览器链接（手型光标）上重按打开链接"] = "Force Click on links (hand cursor) to open in background tab",
            ["打开方式"] = "Open Action",
            ["CtrlClick（后台新标签页，最干净）"] = "CtrlClick (Background tab, cleanest)",
            ["MiddleClick（模拟鼠标中键）"] = "MiddleClick (Simulate middle button)",
            ["浏览器进程名（逗号分隔）"] = "Browser process names (comma-separated)",
            ["单指复制 · 三指粘贴 · 四指剪贴板历史"] = "1-Finger Copy · 3-Finger Paste · 4-Finger Clipboard History",
            ["单指重按复制（有选中文字时自动 Ctrl+C，未选中不粘贴）"] = "1-Finger Force Click Copy (Ctrl+C when text selected; silent otherwise)",
            ["复制响应等待"] = "Copy Check Delay",
            ["三指重按直接粘贴 Ctrl+V（全选状态下直接覆盖替换，零右键冲突）"] = "3-Finger Force Click Paste Ctrl+V (overwrites selection cleanly, zero right-click conflict)",
            ["三指重按触发力度"] = "3-Finger Force Threshold",
            ["四指重按唤起剪贴板历史 (Win+V)"] = "4-Finger Force Click Clipboard History (Win+V)",
            ["四指重按触发力度"] = "4-Finger Force Threshold",

            // Page 3: Gestures
            ["三指手势（多任务切换 / 任务视图）"] = "Three-Finger Gestures (App Switcher / Task View)",
            ["启用三指 / 四指滑动震动反馈"] = "Enable 3- / 4-finger swipe haptic feedback",
            ["启用三指 / 四指轻点震动反馈"] = "Enable 3- / 4-finger tap haptic feedback",
            ["三指首次触发滑动距离"] = "3-Finger First Distance",
            ["三指连续切窗口距离"] = "3-Finger Repeat Distance",
            ["三指连续触发间隔"] = "3-Finger Cooldown",
            ["四指手势（切换虚拟桌面）"] = "Four-Finger Gestures (Virtual Desktops)",
            ["四指首次触发滑动距离"] = "4-Finger First Distance",
            ["四指连续切桌面距离"] = "4-Finger Repeat Distance",
            ["四指连续触发间隔"] = "4-Finger Cooldown",
            ["双指捏合缩放"] = "Two-Finger Pinch-to-Zoom",
            ["启用双指捏合缩放刻度震动"] = "Enable 2-finger pinch-to-zoom detent ticks",
            ["双指捏合每格距离"] = "Pinch Detent Distance",

            // Page 4: Live Visualizer
            ["实时触控与 3D 压感视图（GPU 渲染）"] = "Live Touch & 3D Pressure Visualizer (GPU Rendered)",
            ["3D 网格凹陷"] = "3D Mesh Grid",
            ["压感等高线"] = "Pressure Contours",
            ["柔和光晕"] = "Soft Glow",
            ["重按冲击波"] = "Force Shockwave",
            ["无冲击波"] = "No Shockwave",
            ["冲击波震动"] = "Shockwave Haptic",
            ["视图静音"] = "Visualizer Muted",
            ["等待触摸..."] = "Waiting for touch...",
            ["整板总压力"] = "Total Force",
            ["五指实时数据（压力 · 面积 · 坐标 · 状态）"] = "Live 5-Finger Telemetry (Pressure · Area · Coordinates · State)",
            ["请将手指放在妙控板上，轻触 / 单击 / 用力重按查看实时 3D 凹陷、冲击波与数值..."] = "Place fingers on your Magic Trackpad — touch, click, or Force Click to see live 3D deformation, shockwaves, and telemetry...",

            // Page 5: Service & Tools
            ["后台服务与诊断工具"] = "Background Service & Diagnostics",
            ["无感后台守护进程 (TrackpadForcePeek.exe)"] = "Silent Background Daemon (TrackpadForcePeek.exe)",
            ["正在检测后台状态..."] = "Checking daemon status...",
            ["启动后台"] = "Start Daemon",
            ["停止后台"] = "Stop Daemon",
            ["重启后台"] = "Restart Daemon",
            ["开机无感自启后台服务（零窗口、零任务栏、零托盘位）"] = "Start silently at Windows logon (no window, taskbar, or tray icon)",
            ["已开启"] = "Enabled",
            ["校准与诊断"] = "Calibration & Diagnostics",
            ["打开压力校准模式"] = "Pressure Calibration",
            ["打开滑动诊断模式"] = "Swipe Diagnostics",
            ["打开配置目录"] = "Open Config Folder",

            // Bottom Bar
            ["就绪（保存扩展设置后后台 2 秒内热重载生效）"] = "Ready (saved settings hot-reload in the background within 2s)",
            ["保存全部扩展设置"] = "Save All Settings",
        };

        private static string RememberAndMap(object owner, string prop, string? current)
        {
            if (string.IsNullOrEmpty(current)) return current ?? "";
            var dict = _originals.GetOrCreateValue(owner);
            if (!dict.TryGetValue(prop, out string? origZh))
            {
                origZh = current;
                dict[prop] = origZh;
            }
            if (IsChinese) return origZh;
            return ZhToEn.TryGetValue(origZh, out string? en) ? en : origZh;
        }

        public static void Apply(object? node)
        {
            if (node == null) return;

            if (node is TextBlock tb)
            {
                tb.Text = RememberAndMap(tb, "Text", tb.Text);
                return;
            }
            if (node is ToggleSwitch ts)
            {
                if (ts.Header is string h) ts.Header = RememberAndMap(ts, "Header", h);
                if (ts.OnContent is string on) ts.OnContent = RememberAndMap(ts, "On", on);
                if (ts.OffContent is string off) ts.OffContent = RememberAndMap(ts, "Off", off);
                return;
            }
            if (node is TextBox tbox)
            {
                if (tbox.Header is string h) tbox.Header = RememberAndMap(tbox, "Header", h);
                return;
            }
            if (node is ComboBox cb)
            {
                if (cb.Header is string h) cb.Header = RememberAndMap(cb, "Header", h);
                foreach (var item in cb.Items)
                {
                    if (item is ComboBoxItem cbi && cbi.Content is string s)
                        cbi.Content = RememberAndMap(cbi, "Content", s);
                }
                return;
            }
            if (node is NavigationViewItem nvi)
            {
                if (nvi.Content is string s) nvi.Content = RememberAndMap(nvi, "Content", s);
                return;
            }
            if (node is NavigationView nv)
            {
                foreach (var item in nv.MenuItems) Apply(item);
                Apply(nv.PaneFooter);
                Apply(nv.Content);
                return;
            }
            if (node is ContentControl cc)
            {
                if (cc.Content is string s) cc.Content = RememberAndMap(cc, "Content", s);
                else Apply(cc.Content);
                return;
            }
            if (node is Border b)
            {
                Apply(b.Child);
                return;
            }
            if (node is Panel p)
            {
                foreach (var child in p.Children) Apply(child);
                return;
            }
        }
    }
}
