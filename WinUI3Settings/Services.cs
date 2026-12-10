using System;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace TrackpadSettingsWinUI
{
    public sealed class DriverSettings
    {
        public int ButtonDisabled;
        public int FeedbackClick = 0x08081E;
        public int FeedbackRelease = 0x020218;
        public int StopPressure = -1;
        public int StopSize = -1;
        public int IgnoreButtonFinger;
        public int IgnoreNearFingers = 1;
        public int PalmRejection;
        public int InvertMovement;
        public int AllowNonAdminAccess;

        public DriverSettings Clone() => (DriverSettings)MemberwiseClone();
    }

    public static class DriverRegistry
    {
        private const string UmdfPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\WUDF\Services\AmtPtpDeviceUsbUm\Parameters";
        private const string FilterPath = @"SYSTEM\CurrentControlSet\Services\AmtPtpHidFilter\Parameters";
        private const string WudfBase = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\WUDF\Services";
        private const string SysBase = @"SYSTEM\CurrentControlSet\Services";

        public static DriverSettings Load()
        {
            var s = new DriverSettings();
            try
            {
                using var usb = Registry.LocalMachine.OpenSubKey(UmdfPath);
                using var bt = Registry.LocalMachine.OpenSubKey(FilterPath);
                int Get(string name, int def) => GetInt(usb, name) ?? GetInt(bt, name) ?? def;

                s.ButtonDisabled = Get("ButtonDisabled", s.ButtonDisabled);
                s.FeedbackClick = Get("FeedbackClick", s.FeedbackClick);
                s.FeedbackRelease = Get("FeedbackRelease", s.FeedbackRelease);
                s.StopPressure = Get("StopPressure", s.StopPressure);
                s.StopSize = Get("StopSize", s.StopSize);
                s.IgnoreButtonFinger = Get("IgnoreButtonFinger", s.IgnoreButtonFinger);
                s.IgnoreNearFingers = Get("IgnoreNearFingers", s.IgnoreNearFingers);
                s.PalmRejection = Get("PalmRejection", s.PalmRejection);
                s.InvertMovement = Get("InvertMovement", s.InvertMovement);
                s.AllowNonAdminAccess = Get("AllowNonAdminAccess", s.AllowNonAdminAccess);
            }
            catch { }
            return s;
        }

        public static void Save(DriverSettings s)
        {
            SaveTo(WudfBase, "AmtPtpDeviceUsbUm", s);
            SaveTo(SysBase, "AmtPtpHidFilter", s);
        }

        private static void SaveTo(string basePath, string svc, DriverSettings s)
        {
            using var services = Registry.LocalMachine.OpenSubKey(basePath, true);
            if (services == null) return;
            using var dev = services.CreateSubKey(svc, true);
            using var p = dev.CreateSubKey("Parameters", true);
            p.SetValue("ButtonDisabled", s.ButtonDisabled, RegistryValueKind.DWord);
            p.SetValue("FeedbackClick", s.FeedbackClick, RegistryValueKind.DWord);
            p.SetValue("FeedbackRelease", s.FeedbackRelease, RegistryValueKind.DWord);
            p.SetValue("StopPressure", s.StopPressure, RegistryValueKind.DWord);
            p.SetValue("StopSize", s.StopSize, RegistryValueKind.DWord);
            p.SetValue("IgnoreButtonFinger", s.IgnoreButtonFinger, RegistryValueKind.DWord);
            p.SetValue("IgnoreNearFingers", s.IgnoreNearFingers, RegistryValueKind.DWord);
            p.SetValue("PalmRejection", s.PalmRejection, RegistryValueKind.DWord);
            p.SetValue("InvertMovement", s.InvertMovement, RegistryValueKind.DWord);
            p.SetValue("AllowNonAdminAccess", s.AllowNonAdminAccess, RegistryValueKind.DWord);
        }

        private static int? GetInt(RegistryKey? key, string name)
        {
            if (key?.GetValue(name) is int i) return i;
            return null;
        }
    }

    public static class DriverControl
    {
        private const string BtCtrlDevice = @"\\.\AmtPtpControlDeviceUm";
        private const string BtHapticDevice = @"\\.\AmtPtpHapticDeviceUm";
        private const string UsbPipe = "AmtPtpControlPanelUsbUmInterface";

        private const uint IOCTL_RELOAD_SETTINGS = 0x00222000;
        private const uint IOCTL_GET_BATTERY = 0x00222004;
        private const uint IOCTL_PTPFILTER_ACTUATE = 0x0022A008;

        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_RW = 3;
        private const uint OPEN_EXISTING = 3;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inBuf, uint inSz, IntPtr outBuf, uint outSz, out uint ret, IntPtr ovl);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref uint inVal, int inSz, IntPtr outBuf, int outSz, out int ret, IntPtr ovl);

        public static bool ReloadDrivers(out string detail)
        {
            bool btOk = SendBtIoctl(IOCTL_RELOAD_SETTINGS, out _, false);
            bool usbOk = SendUsbCmd(0x00, out _);
            if (btOk && usbOk) { detail = L10n.T("蓝牙 + USB 驱动已即时重载", "Bluetooth + USB drivers reloaded"); return true; }
            if (btOk) { detail = L10n.T("蓝牙驱动已即时重载", "Bluetooth driver reloaded"); return true; }
            if (usbOk) { detail = L10n.T("USB 驱动已即时重载", "USB driver reloaded"); return true; }
            detail = L10n.T("注册表已保存（重连触控板后自动生效）", "Registry saved (reconnect trackpad to apply)");
            return false;
        }

        public static (bool connected, string text, int percent) ReadBatteryStatus()
        {
            if (SendBtIoctl(IOCTL_GET_BATTERY, out uint val, true))
                return (true, L10n.T($"蓝牙已连接 · {val}%", $"Bluetooth · {val}%"), (int)val);
            if (SendUsbCmd(0x01, out val))
                return (true, L10n.T($"USB 已连接 · {val}%", $"USB · {val}%"), (int)val);
            return (false, L10n.T("未读取到电量", "Battery unavailable"), -1);
        }

        public static bool TestHaptic(uint strength)
        {
            using (var h = CreateFileW(BtHapticDevice, GENERIC_WRITE, FILE_SHARE_RW, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
            {
                if (!h.IsInvalid)
                    return DeviceIoControl(h, IOCTL_PTPFILTER_ACTUATE, ref strength, sizeof(uint), IntPtr.Zero, 0, out _, IntPtr.Zero);
            }
            try
            {
                using var pipe = new NamedPipeClientStream(".", UsbPipe, PipeDirection.InOut);
                pipe.Connect(250);
                byte[] cmd = { 0x02, (byte)strength, (byte)(strength >> 8), (byte)(strength >> 16) };
                pipe.Write(cmd, 0, cmd.Length);
                byte[] ack = new byte[2];
                return pipe.Read(ack, 0, 2) == 2 && ack[0] == 0;
            }
            catch { return false; }
        }

        private static bool SendBtIoctl(uint code, out uint result, bool expectData)
        {
            result = 0;
            IntPtr outBuf = IntPtr.Zero;
            try
            {
                using var h = CreateFileW(BtCtrlDevice, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_RW, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                if (h.IsInvalid) return false;
                uint outSz = expectData ? 4u : 0u;
                if (expectData) outBuf = Marshal.AllocHGlobal(4);
                bool ok = DeviceIoControl(h, code, IntPtr.Zero, 0, outBuf, outSz, out _, IntPtr.Zero);
                if (ok && expectData) result = (uint)Marshal.ReadInt32(outBuf);
                return ok;
            }
            catch { return false; }
            finally { if (outBuf != IntPtr.Zero) Marshal.FreeHGlobal(outBuf); }
        }

        private static bool SendUsbCmd(byte cmd, out uint payload)
        {
            payload = 0;
            try
            {
                using var pipe = new NamedPipeClientStream(".", UsbPipe, PipeDirection.InOut);
                pipe.Connect(150);
                pipe.WriteByte(cmd);
                pipe.Flush();
                byte[] resp = new byte[2];
                if (pipe.Read(resp, 0, 2) == 2 && resp[0] == 0)
                {
                    payload = resp[1];
                    return true;
                }
            }
            catch { }
            return false;
        }
    }

    public sealed class ForcePeekConfig
    {
        public int ForceThreshold = 155;
        public int ReleaseThreshold = 95;
        public int MaxMove = 250;
        public int HoldMs = 30;
        public bool RequireButtonClick = true;
        public bool SuppressClickOnForce = false;
        public bool SyncWithPeek = true;
        public bool ExitWhenPeekCloses = false;
        public string FileManagerProcesses = "Files";
        public bool BrowserForceClickEnabled = true;
        public string BrowserForceAction = "CtrlClick";
        public string BrowserProcesses = "msedge, chrome, firefox, brave, arc, vivaldi, opera, zen";
        public bool ForceCopyPasteEnabled = true;
        public int CopyCheckDelayMs = 75;
        public bool ThreeFingerForcePasteEnabled = true;
        public int ThreeFingerForceThreshold = 200;
        public bool FourFingerForceClipboardEnabled = true;
        public int FourFingerForceThreshold = 220;
        public bool HapticEnabled = true;
        public uint HapticStrength = 0x18183C;
        public bool HapticReleaseTick = false;
        public uint HapticReleaseStrength = 0x0C0C24;
        public bool MultiFingerSwipeHaptic = true;
        public bool MultiFingerTapHaptic = true;
        public int ThreeFingerSwipeStep = 245;
        public int ThreeFingerRepeatStep = 285;
        public int ThreeFingerSwipeCooldownMs = 0;
        public int FourFingerSwipeStep = 170;
        public int FourFingerRepeatStep = 320;
        public int FourFingerSwipeCooldownMs = 0;
        public uint ThreeFingerHapticStrength = 0x000014;
        public uint FourFingerHapticStrength = 0x000014;
        public bool PinchZoomHaptic = true;
        public int PinchStep = 450;

        public ForcePeekConfig Clone() => (ForcePeekConfig)MemberwiseClone();

        public static uint ParseHaptic(string s, uint defVal)
        {
            if (string.IsNullOrWhiteSpace(s)) return defVal;
            s = s.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                uint.TryParse(s[2..], NumberStyles.HexNumber, null, out uint v))
                return v;
            return s.ToLowerInvariant() switch
            {
                "tick" => 0x010108,
                "soft" => 0x02020C,
                "light" => 0x040415,
                "medium" => 0x06061A,
                "firm" => 0x08081E,
                "strong" => 0x10102D,
                "heavy" => 0x18183C,
                _ => defVal
            };
        }

        public static ForcePeekConfig Load(string path)
        {
            var c = new ForcePeekConfig();
            if (!File.Exists(path)) return c;
            try
            {
                string j = File.ReadAllText(path, Encoding.UTF8);
                c.ForceThreshold = RInt(j, "ForceThreshold", c.ForceThreshold);
                c.ReleaseThreshold = RInt(j, "ReleaseThreshold", c.ReleaseThreshold);
                c.MaxMove = RInt(j, "MaxMove", c.MaxMove);
                c.HoldMs = RInt(j, "HoldMs", c.HoldMs);
                c.RequireButtonClick = RBool(j, "RequireButtonClick", c.RequireButtonClick);
                c.SuppressClickOnForce = RBool(j, "SuppressClickOnForce", c.SuppressClickOnForce);
                c.SyncWithPeek = RBool(j, "SyncWithPeek", c.SyncWithPeek);
                c.ExitWhenPeekCloses = RBool(j, "ExitWhenPeekCloses", c.ExitWhenPeekCloses);
                c.FileManagerProcesses = RArr(j, "FileManagerProcesses", c.FileManagerProcesses);
                c.BrowserForceClickEnabled = RBool(j, "BrowserForceClickEnabled", c.BrowserForceClickEnabled);
                c.BrowserForceAction = RStr(j, "BrowserForceAction", c.BrowserForceAction);
                c.BrowserProcesses = RArr(j, "BrowserProcesses", c.BrowserProcesses);
                c.ForceCopyPasteEnabled = RBool(j, "ForceCopyPasteEnabled", c.ForceCopyPasteEnabled);
                c.CopyCheckDelayMs = RInt(j, "CopyCheckDelayMs", c.CopyCheckDelayMs);
                c.ThreeFingerForcePasteEnabled = RBool(j, "ThreeFingerForcePasteEnabled", c.ThreeFingerForcePasteEnabled);
                c.ThreeFingerForceThreshold = RInt(j, "ThreeFingerForceThreshold", c.ThreeFingerForceThreshold);
                c.FourFingerForceClipboardEnabled = RBool(j, "FourFingerForceClipboardEnabled", c.FourFingerForceClipboardEnabled);
                c.FourFingerForceThreshold = RInt(j, "FourFingerForceThreshold", c.FourFingerForceThreshold);
                c.HapticEnabled = RBool(j, "HapticEnabled", c.HapticEnabled);
                c.HapticStrength = ParseHaptic(RStr(j, "HapticStrength", ""), c.HapticStrength);
                c.HapticReleaseTick = RBool(j, "HapticReleaseTick", c.HapticReleaseTick);
                c.HapticReleaseStrength = ParseHaptic(RStr(j, "HapticReleaseStrength", ""), c.HapticReleaseStrength);
                c.MultiFingerSwipeHaptic = RBool(j, "MultiFingerSwipeHaptic", c.MultiFingerSwipeHaptic);
                c.MultiFingerTapHaptic = RBool(j, "MultiFingerTapHaptic", c.MultiFingerTapHaptic);
                c.ThreeFingerSwipeStep = RInt(j, "ThreeFingerSwipeStep", c.ThreeFingerSwipeStep);
                c.ThreeFingerRepeatStep = RInt(j, "ThreeFingerRepeatStep", c.ThreeFingerRepeatStep);
                c.ThreeFingerSwipeCooldownMs = RInt(j, "ThreeFingerSwipeCooldownMs", c.ThreeFingerSwipeCooldownMs);
                c.FourFingerSwipeStep = RInt(j, "FourFingerSwipeStep", c.FourFingerSwipeStep);
                c.FourFingerRepeatStep = RInt(j, "FourFingerRepeatStep", c.FourFingerRepeatStep);
                c.FourFingerSwipeCooldownMs = RInt(j, "FourFingerSwipeCooldownMs", c.FourFingerSwipeCooldownMs);
                c.ThreeFingerHapticStrength = ParseHaptic(RStr(j, "ThreeFingerHapticStrength", ""), c.ThreeFingerHapticStrength);
                c.FourFingerHapticStrength = ParseHaptic(RStr(j, "FourFingerHapticStrength", ""), c.FourFingerHapticStrength);
                c.PinchZoomHaptic = RBool(j, "PinchZoomHaptic", c.PinchZoomHaptic);
                c.PinchStep = RInt(j, "PinchStep", c.PinchStep);
            }
            catch { }
            return c;
        }

        public void Save(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine($"  \"ForceThreshold\": {ForceThreshold},");
            sb.AppendLine($"  \"ReleaseThreshold\": {ReleaseThreshold},");
            sb.AppendLine($"  \"MaxMove\": {MaxMove},");
            sb.AppendLine($"  \"HoldMs\": {HoldMs},");
            sb.AppendLine($"  \"RequireButtonClick\": {B(RequireButtonClick)},");
            sb.AppendLine($"  \"SuppressClickOnForce\": {B(SuppressClickOnForce)},");
            sb.AppendLine($"  \"SyncWithPeek\": {B(SyncWithPeek)},");
            sb.AppendLine($"  \"ExitWhenPeekCloses\": {B(ExitWhenPeekCloses)},");
            sb.AppendLine($"  \"FileManagerProcesses\": {ToJsonArr(FileManagerProcesses)},");
            sb.AppendLine($"  \"BrowserForceClickEnabled\": {B(BrowserForceClickEnabled)},");
            sb.AppendLine($"  \"BrowserForceAction\": \"{BrowserForceAction}\",");
            sb.AppendLine($"  \"BrowserProcesses\": {ToJsonArr(BrowserProcesses)},");
            sb.AppendLine($"  \"ForceCopyPasteEnabled\": {B(ForceCopyPasteEnabled)},");
            sb.AppendLine($"  \"CopyCheckDelayMs\": {CopyCheckDelayMs},");
            sb.AppendLine($"  \"ThreeFingerForcePasteEnabled\": {B(ThreeFingerForcePasteEnabled)},");
            sb.AppendLine($"  \"ThreeFingerForceThreshold\": {ThreeFingerForceThreshold},");
            sb.AppendLine($"  \"FourFingerForceClipboardEnabled\": {B(FourFingerForceClipboardEnabled)},");
            sb.AppendLine($"  \"FourFingerForceThreshold\": {FourFingerForceThreshold},");
            sb.AppendLine($"  \"HapticEnabled\": {B(HapticEnabled)},");
            sb.AppendLine($"  \"HapticStrength\": \"0x{HapticStrength:X6}\",");
            sb.AppendLine($"  \"HapticReleaseTick\": {B(HapticReleaseTick)},");
            sb.AppendLine($"  \"HapticReleaseStrength\": \"0x{HapticReleaseStrength:X6}\",");
            sb.AppendLine($"  \"MultiFingerSwipeHaptic\": {B(MultiFingerSwipeHaptic)},");
            sb.AppendLine($"  \"MultiFingerTapHaptic\": {B(MultiFingerTapHaptic)},");
            sb.AppendLine($"  \"ThreeFingerSwipeStep\": {ThreeFingerSwipeStep},");
            sb.AppendLine($"  \"ThreeFingerRepeatStep\": {ThreeFingerRepeatStep},");
            sb.AppendLine($"  \"ThreeFingerSwipeCooldownMs\": {ThreeFingerSwipeCooldownMs},");
            sb.AppendLine($"  \"FourFingerSwipeStep\": {FourFingerSwipeStep},");
            sb.AppendLine($"  \"FourFingerRepeatStep\": {FourFingerRepeatStep},");
            sb.AppendLine($"  \"FourFingerSwipeCooldownMs\": {FourFingerSwipeCooldownMs},");
            sb.AppendLine($"  \"ThreeFingerHapticStrength\": \"0x{ThreeFingerHapticStrength:X6}\",");
            sb.AppendLine($"  \"FourFingerHapticStrength\": \"0x{FourFingerHapticStrength:X6}\",");
            sb.AppendLine($"  \"PinchZoomHaptic\": {B(PinchZoomHaptic)},");
            sb.AppendLine($"  \"PinchStep\": {PinchStep}");
            sb.AppendLine("}");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        private static string B(bool v) => v ? "true" : "false";
        private static string ToJsonArr(string csv)
        {
            var items = (csv ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => "\"" + x.Trim().Replace("\"", "") + "\"").ToArray();
            return "[" + string.Join(", ", items) + "]";
        }
        private static int RInt(string j, string k, int d)
        {
            var m = Regex.Match(j, $"\"{k}\"\\s*:\\s*(-?\\d+)");
            return m.Success && int.TryParse(m.Groups[1].Value, out int v) ? v : d;
        }
        private static bool RBool(string j, string k, bool d)
        {
            var m = Regex.Match(j, $"\"{k}\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase) : d;
        }
        private static string RStr(string j, string k, string d)
        {
            var m = Regex.Match(j, $"\"{k}\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : d;
        }
        private static string RArr(string j, string k, string d)
        {
            var m = Regex.Match(j, $"\"{k}\"\\s*:\\s*\\[([^\\]]*)\\]");
            if (!m.Success) return d;
            return string.Join(", ", Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"").Select(x => x.Groups[1].Value));
        }
    }
}
