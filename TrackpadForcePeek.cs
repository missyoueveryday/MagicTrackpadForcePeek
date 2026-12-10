using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace TrackpadForcePeek
{
    public class AppConfig
    {
        // Force Click thresholds
        public int ForceThreshold = 125;
        public int ReleaseThreshold = 85;
        public int MaxMove = 250;
        public int HoldMs = 30;
        public bool RequireButtonClick = true;
        public bool SuppressClickOnForce = true;

        // Peek & Lifecycle
        public bool SyncWithPeek = true;
        public bool ExitWhenPeekCloses = false;
        public List<string> FileManagerProcesses = new List<string> { "Files" };

        // Browser Force Click
        public bool BrowserForceClickEnabled = true;
        public string BrowserForceAction = "CtrlClick"; // CtrlClick (new background tab, clean) | MiddleClick
        public List<string> BrowserProcesses = new List<string> { "msedge", "chrome", "firefox", "brave", "arc", "vivaldi", "opera", "zen" };

        // Smart Copy / Multi-finger Force Paste & Clipboard History
        public bool ForceCopyPasteEnabled = true;
        public int CopyCheckDelayMs = 75;
        public bool ThreeFingerForcePasteEnabled = true;
        public int ThreeFingerForceThreshold = 200;
        public bool FourFingerForceClipboardEnabled = true;
        public int FourFingerForceThreshold = 220;

        // Haptic feedback
        public bool HapticEnabled = true;
        public string HapticStrength = "Heavy"; // Tick | Soft | Light | Medium | Firm | Strong | Heavy | 0x...
        public bool HapticReleaseTick = true;
        public string HapticReleaseStrength = "0x0C0C24"; // Crisp switch-rebound, slightly lighter than Heavy
        public bool MultiFingerSwipeHaptic = true;
        public bool MultiFingerTapHaptic = true;
        public int ThreeFingerSwipeStep = 230;
        public int ThreeFingerRepeatStep = 380;
        public int ThreeFingerSwipeCooldownMs = 0;
        public int FourFingerSwipeStep = 250;
        public int FourFingerRepeatStep = 450;
        public int FourFingerSwipeCooldownMs = 0;
        public string ThreeFingerHapticStrength = "Light"; // Tick | Soft | Light | Medium | Firm
        public string FourFingerHapticStrength = "Medium";
        public bool PinchZoomHaptic = true;
        public int PinchStep = 450;

        public static uint ParseHapticCode(string name, uint fallback)
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            if (name.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                uint hex;
                if (uint.TryParse(name.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out hex))
                    return hex;
            }
            if (string.Equals(name, "Tick", StringComparison.OrdinalIgnoreCase)) return HapticEngine.Tick;
            if (string.Equals(name, "Soft", StringComparison.OrdinalIgnoreCase)) return HapticEngine.Soft;
            if (string.Equals(name, "Light", StringComparison.OrdinalIgnoreCase)) return HapticEngine.Light;
            if (string.Equals(name, "Medium", StringComparison.OrdinalIgnoreCase)) return HapticEngine.Medium;
            if (string.Equals(name, "Firm", StringComparison.OrdinalIgnoreCase)) return HapticEngine.Firm;
            if (string.Equals(name, "Strong", StringComparison.OrdinalIgnoreCase)) return HapticEngine.Strong;
            if (string.Equals(name, "Heavy", StringComparison.OrdinalIgnoreCase)) return HapticEngine.Heavy;
            return fallback;
        }

        public uint GetHapticCode()
        {
            return ParseHapticCode(HapticStrength, HapticEngine.Heavy);
        }

        public static AppConfig Load(string path)
        {
            var cfg = new AppConfig();
            if (!File.Exists(path))
            {
                SaveDefault(path, cfg);
                return cfg;
            }
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                cfg.ForceThreshold = ReadInt(json, "ForceThreshold", cfg.ForceThreshold);
                cfg.ReleaseThreshold = ReadInt(json, "ReleaseThreshold", cfg.ReleaseThreshold);
                cfg.MaxMove = ReadInt(json, "MaxMove", cfg.MaxMove);
                cfg.HoldMs = ReadInt(json, "HoldMs", cfg.HoldMs);
                cfg.RequireButtonClick = ReadBool(json, "RequireButtonClick", cfg.RequireButtonClick);
                cfg.SuppressClickOnForce = ReadBool(json, "SuppressClickOnForce", cfg.SuppressClickOnForce);

                cfg.SyncWithPeek = ReadBool(json, "SyncWithPeek", cfg.SyncWithPeek);
                cfg.ExitWhenPeekCloses = ReadBool(json, "ExitWhenPeekCloses", cfg.ExitWhenPeekCloses);

                var fmList = ReadStringArray(json, "FileManagerProcesses") ?? ReadStringArray(json, "ExtraProcessNames");
                if (fmList != null) cfg.FileManagerProcesses = fmList;

                cfg.BrowserForceClickEnabled = ReadBool(json, "BrowserForceClickEnabled", cfg.BrowserForceClickEnabled);
                cfg.BrowserForceAction = ReadString(json, "BrowserForceAction", cfg.BrowserForceAction);
                var brList = ReadStringArray(json, "BrowserProcesses");
                if (brList != null) cfg.BrowserProcesses = brList;

                cfg.ForceCopyPasteEnabled = ReadBool(json, "ForceCopyPasteEnabled", cfg.ForceCopyPasteEnabled);
                cfg.CopyCheckDelayMs = ReadInt(json, "CopyCheckDelayMs", cfg.CopyCheckDelayMs);
                cfg.ThreeFingerForcePasteEnabled = ReadBool(json, "ThreeFingerForcePasteEnabled", cfg.ThreeFingerForcePasteEnabled);
                cfg.ThreeFingerForceThreshold = ReadInt(json, "ThreeFingerForceThreshold", cfg.ThreeFingerForceThreshold);
                cfg.FourFingerForceClipboardEnabled = ReadBool(json, "FourFingerForceClipboardEnabled", cfg.FourFingerForceClipboardEnabled);
                cfg.FourFingerForceThreshold = ReadInt(json, "FourFingerForceThreshold", cfg.FourFingerForceThreshold);

                cfg.HapticEnabled = ReadBool(json, "HapticEnabled", cfg.HapticEnabled);
                cfg.HapticStrength = ReadString(json, "HapticStrength", cfg.HapticStrength);
                cfg.HapticReleaseTick = ReadBool(json, "HapticReleaseTick", cfg.HapticReleaseTick);
                cfg.HapticReleaseStrength = ReadString(json, "HapticReleaseStrength", cfg.HapticReleaseStrength);
                cfg.MultiFingerSwipeHaptic = ReadBool(json, "MultiFingerSwipeHaptic", cfg.MultiFingerSwipeHaptic);
                cfg.MultiFingerTapHaptic = ReadBool(json, "MultiFingerTapHaptic", cfg.MultiFingerTapHaptic);
                cfg.ThreeFingerSwipeStep = ReadInt(json, "ThreeFingerSwipeStep", cfg.ThreeFingerSwipeStep);
                cfg.ThreeFingerRepeatStep = ReadInt(json, "ThreeFingerRepeatStep", cfg.ThreeFingerRepeatStep);
                cfg.ThreeFingerSwipeCooldownMs = ReadInt(json, "ThreeFingerSwipeCooldownMs", cfg.ThreeFingerSwipeCooldownMs);
                cfg.FourFingerSwipeStep = ReadInt(json, "FourFingerSwipeStep", cfg.FourFingerSwipeStep);
                cfg.FourFingerRepeatStep = ReadInt(json, "FourFingerRepeatStep", cfg.FourFingerRepeatStep);
                cfg.FourFingerSwipeCooldownMs = ReadInt(json, "FourFingerSwipeCooldownMs", cfg.FourFingerSwipeCooldownMs);
                cfg.ThreeFingerHapticStrength = ReadString(json, "ThreeFingerHapticStrength", cfg.ThreeFingerHapticStrength);
                cfg.FourFingerHapticStrength = ReadString(json, "FourFingerHapticStrength", cfg.FourFingerHapticStrength);
                cfg.PinchZoomHaptic = ReadBool(json, "PinchZoomHaptic", cfg.PinchZoomHaptic);
                cfg.PinchStep = ReadInt(json, "PinchStep", cfg.PinchStep);
            }
            catch { }
            return cfg;
        }

        private static void SaveDefault(string path, AppConfig cfg)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("{");
                sb.AppendLine("  \"ForceThreshold\": " + cfg.ForceThreshold + ",");
                sb.AppendLine("  \"ReleaseThreshold\": " + cfg.ReleaseThreshold + ",");
                sb.AppendLine("  \"MaxMove\": " + cfg.MaxMove + ",");
                sb.AppendLine("  \"HoldMs\": " + cfg.HoldMs + ",");
                sb.AppendLine("  \"RequireButtonClick\": " + (cfg.RequireButtonClick ? "true" : "false") + ",");
                sb.AppendLine("  \"SyncWithPeek\": " + (cfg.SyncWithPeek ? "true" : "false") + ",");
                sb.AppendLine("  \"ExitWhenPeekCloses\": " + (cfg.ExitWhenPeekCloses ? "true" : "false") + ",");
                sb.AppendLine("  \"FileManagerProcesses\": [\"Files\"],");
                sb.AppendLine("  \"BrowserForceClickEnabled\": " + (cfg.BrowserForceClickEnabled ? "true" : "false") + ",");
                sb.AppendLine("  \"BrowserForceAction\": \"" + cfg.BrowserForceAction + "\",");
                sb.AppendLine("  \"BrowserProcesses\": [\"msedge\", \"chrome\", \"firefox\", \"brave\", \"arc\", \"vivaldi\", \"opera\", \"zen\"],");
                sb.AppendLine("  \"HapticEnabled\": " + (cfg.HapticEnabled ? "true" : "false") + ",");
                sb.AppendLine("  \"HapticStrength\": \"" + cfg.HapticStrength + "\",");
                sb.AppendLine("  \"HapticReleaseTick\": " + (cfg.HapticReleaseTick ? "true" : "false") + ",");
                sb.AppendLine("  \"MultiFingerSwipeHaptic\": " + (cfg.MultiFingerSwipeHaptic ? "true" : "false") + ",");
                sb.AppendLine("  \"MultiFingerTapHaptic\": " + (cfg.MultiFingerTapHaptic ? "true" : "false") + ",");
                sb.AppendLine("  \"PinchZoomHaptic\": " + (cfg.PinchZoomHaptic ? "true" : "false") + ",");
                sb.AppendLine("  \"PinchStep\": " + cfg.PinchStep);
                sb.AppendLine("}");
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        private static int ReadInt(string json, string key, int defVal)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?\\d+)");
            int v;
            return (m.Success && int.TryParse(m.Groups[1].Value, out v)) ? v : defVal;
        }

        private static bool ReadBool(string json, string key, bool defVal)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase) : defVal;
        }

        private static string ReadString(string json, string key, string defVal)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : defVal;
        }

        private static List<string> ReadStringArray(string json, string key)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\\[([^\\]]*)\\]");
            if (!m.Success) return null;
            var result = new List<string>();
            foreach (Match item in Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\""))
            {
                result.Add(item.Groups[1].Value);
            }
            return result;
        }
    }

    public struct PeekShortcut
    {
        public bool Win;
        public bool Ctrl;
        public bool Alt;
        public bool Shift;
        public ushort VkCode;

        public static PeekShortcut LoadFromPowerToys()
        {
            var sc = new PeekShortcut { Ctrl = true, VkCode = 0x20 };
            try
            {
                string path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Microsoft\PowerToys\Peek\settings.json");
                if (!File.Exists(path)) return sc;

                string json = File.ReadAllText(path, Encoding.UTF8);
                var m = Regex.Match(json, "\"ActivationShortcut\"\\s*:\\s*\\{([^\\}]+)\\}");
                if (!m.Success) return sc;
                string block = m.Groups[1].Value;

                sc.Win = ReadBool(block, "win", false);
                sc.Ctrl = ReadBool(block, "ctrl", false);
                sc.Alt = ReadBool(block, "alt", false);
                sc.Shift = ReadBool(block, "shift", false);
                int code = ReadInt(block, "code", 0x20);
                if (code > 0 && code <= 0xFFFF) sc.VkCode = (ushort)code;
            }
            catch { }
            return sc;
        }

        private static bool ReadBool(string s, string k, bool d)
        {
            var m = Regex.Match(s, "\"" + k + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase) : d;
        }

        private static int ReadInt(string s, string k, int d)
        {
            var m = Regex.Match(s, "\"" + k + "\"\\s*:\\s*(\\d+)");
            int v;
            return (m.Success && int.TryParse(m.Groups[1].Value, out v)) ? v : d;
        }
    }

    public enum HapticStatus
    {
        Unknown,
        ReadyBluetooth,
        ReadyUsb,
        AccessDenied,
        Unavailable
    }

    internal sealed class HapticEngine : IDisposable
    {
        public const uint Tick   = 0x010108; // ultra-light detent
        public const uint Soft   = 0x02020C; // subtle tap/swipe
        public const uint Light  = 0x040415; // crisp click
        public const uint Medium = 0x06061A; // medium-firm click
        public const uint Firm   = 0x08081E; // driver default firm click
        public const uint Strong = 0x10102D; // punchy force-click
        public const uint Heavy  = 0x18183C; // heavy deep force-click

        private const string BluetoothDevice = @"\\.\AmtPtpHapticDeviceUm";
        private const string UsbPipe = "AmtPtpControlPanelUsbUmInterface";
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 1;
        private const uint FILE_SHARE_WRITE = 2;
        private const uint OPEN_EXISTING = 3;
        private const int ERROR_ACCESS_DENIED = 5;
        private const uint IOCTL_PTPFILTER_ACTUATE = 0x0022A008;

        private readonly BlockingCollection<uint> _queue = new BlockingCollection<uint>(2);
        private readonly Thread _thread;
        private SafeFileHandle _btHandle;
        private volatile HapticStatus _status = HapticStatus.Unknown;

        public HapticStatus Status { get { return _status; } }

        public HapticEngine()
        {
            _thread = new Thread(RunLoop) { IsBackground = true, Name = "HapticEngine" };
            _thread.Start();
        }

        public void Fire(uint strength)
        {
            if (!_queue.IsAddingCompleted)
                _queue.TryAdd(strength);
        }

        private void RunLoop()
        {
            Connect();
            while (!_queue.IsCompleted)
            {
                uint strength;
                if (!_queue.TryTake(out strength, 3000))
                {
                    if (_status != HapticStatus.ReadyBluetooth && _status != HapticStatus.ReadyUsb)
                        Connect();
                    continue;
                }
                if (_status != HapticStatus.ReadyBluetooth && _status != HapticStatus.ReadyUsb)
                    Connect();
                if (_status == HapticStatus.ReadyBluetooth || _status == HapticStatus.ReadyUsb)
                    Send(strength);
            }
            if (_btHandle != null) _btHandle.Dispose();
        }

        private void Connect()
        {
            if (_btHandle != null)
            {
                _btHandle.Dispose();
                _btHandle = null;
            }

            var handle = CreateFileW(BluetoothDevice, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            int err = Marshal.GetLastWin32Error();
            if (!handle.IsInvalid)
            {
                _btHandle = handle;
                _status = HapticStatus.ReadyBluetooth;
                return;
            }
            handle.Dispose();

            if (err == ERROR_ACCESS_DENIED)
            {
                _status = HapticStatus.AccessDenied;
                return;
            }

            try
            {
                using (var pipe = new NamedPipeClientStream(".", UsbPipe, PipeDirection.InOut))
                {
                    pipe.Connect(100);
                    _status = HapticStatus.ReadyUsb;
                    return;
                }
            }
            catch (UnauthorizedAccessException) { _status = HapticStatus.AccessDenied; }
            catch { _status = HapticStatus.Unavailable; }
        }

        private void Send(uint strength)
        {
            if (_btHandle != null && !_btHandle.IsInvalid)
            {
                int returned;
                DeviceIoControl(_btHandle, IOCTL_PTPFILTER_ACTUATE, ref strength, sizeof(uint),
                    IntPtr.Zero, 0, out returned, IntPtr.Zero);
                return;
            }

            try
            {
                using (var pipe = new NamedPipeClientStream(".", UsbPipe, PipeDirection.InOut))
                {
                    pipe.Connect(300);
                    byte[] cmd = new byte[] { 0x02, (byte)strength, (byte)(strength >> 8), (byte)(strength >> 16) };
                    pipe.Write(cmd, 0, cmd.Length);
                    byte[] ack = new byte[2];
                    pipe.Read(ack, 0, 2);
                }
            }
            catch
            {
                _status = HapticStatus.Unknown;
            }
        }

        public void Dispose()
        {
            _queue.CompleteAdding();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint code, ref uint input, int inputSize,
            IntPtr output, int outputSize, out int returned, IntPtr overlapped);
    }

    internal static class Native
    {
        public const int WM_INPUT = 0x00FF;
        public const int RID_INPUT = 0x10000003;
        public const int RIDEV_INPUTSINK = 0x00000100;
        public const int RIDEV_REMOVE = 0x00000001;
        public const uint RIDI_PREPARSEDDATA = 0x20000005;
        public const uint RIDI_DEVICEINFO = 0x2000000B;
        public const int RIM_TYPEHID = 2;
        public const int HidP_Input = 0;
        public const int HIDP_STATUS_SUCCESS = 0x00110000;

        public const ushort INPUT_MOUSE = 0;
        public const ushort INPUT_KEYBOARD = 1;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        public const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        public const int WH_MOUSE_LL = 14;
        public const int WM_LBUTTONUP = 0x0202;
        public const uint WM_CANCELMODE = 0x001F;

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTHEADER
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWHID
        {
            public uint dwSizeHid;
            public uint dwCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RID_DEVICE_INFO_HID
        {
            public uint dwVendorId;
            public uint dwProductId;
            public uint dwVersionNumber;
            public ushort usUsagePage;
            public ushort usUsage;
        }

        [StructLayout(LayoutKind.Explicit, Size = 32)]
        public struct RID_DEVICE_INFO
        {
            [FieldOffset(0)] public uint cbSize;
            [FieldOffset(4)] public uint dwType;
            [FieldOffset(8)] public RID_DEVICE_INFO_HID hid;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        [StructLayout(LayoutKind.Explicit, Size = 32)]
        public struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public int left, top, right, bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand, IntPtr pData, ref uint pcbSize);

        [DllImport("hid.dll")]
        public static extern int HidP_GetUsageValue(
            int ReportType, ushort UsagePage, ushort LinkCollection, ushort Usage,
            out uint UsageValue, IntPtr PreparsedData, IntPtr Report, uint ReportLength);

        [DllImport("hid.dll")]
        public static extern int HidP_GetUsages(
            int ReportType, ushort UsagePage, ushort LinkCollection,
            [Out] ushort[] UsageList, ref uint UsageLength, IntPtr PreparsedData, IntPtr Report, uint ReportLength);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct CURSORINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public POINT ptScreenPos;
        }

        [DllImport("user32.dll")]
        public static extern bool GetCursorInfo(ref CURSORINFO pci);

        [DllImport("user32.dll")]
        public static extern IntPtr LoadCursor(IntPtr hInstance, IntPtr lpCursorName);

        [DllImport("user32.dll")]
        public static extern uint GetClipboardSequenceNumber();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT Point);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("kernel32.dll")]
        public static extern bool AllocConsole();
    }

    internal enum ForegroundContext
    {
        Other,
        FileManager,
        BrowserLink,
        TextOrApp
    }

    internal class TrackpadWindow : NativeWindow, IDisposable
    {
        private AppConfig _cfg;
        private readonly string _cfgPath;
        private DateTime _cfgLastWriteUtc;
        private readonly bool _calibrateMode;
        private readonly bool _swipeDebugMode;
        private IntPtr _lastDebugFgHwnd = IntPtr.Zero;
        private long _lastSwipeLogMs = 0;
        private readonly HapticEngine _haptic;
        private readonly Dictionary<IntPtr, bool> _isMagicTrackpadCache = new Dictionary<IntPtr, bool>();
        private readonly Dictionary<IntPtr, IntPtr> _preparsedCache = new Dictionary<IntPtr, IntPtr>();

        private bool _registered = false;
        private bool _peekRunning = false;
        private bool _peekWasRunning = false;
        private PeekShortcut _shortcut;
        private System.Windows.Forms.Timer _pollTimer;

        // Force-click state machine
        private bool _prevActive = false;
        private bool _triggered = false;
        private bool _releaseTickFired = false;
        private ForegroundContext _triggeredContext = ForegroundContext.Other;
        private bool _holdingCtrlForBrowser = false;
        private long _holdingCtrlSinceMs = 0;
        private int _stillAnchorX = 0;
        private int _stillAnchorY = 0;
        private long _overThresholdSinceMs = 0;
        // Three-finger Force Click (Paste Ctrl+V) & Four-finger Force Click (Clipboard History Win+V)
        private bool _tfTriggered = false;
        private long _tfOverSinceMs = 0;
        private bool _ffTriggered = false;
        private long _ffOverSinceMs = 0;
        private int _copyPasteBusy = 0;
        private static readonly IntPtr _handCursor = Native.LoadCursor(IntPtr.Zero, new IntPtr(32649)); // IDC_HAND

        // Low-level mouse hook to swallow WM_LBUTTONUP after Force Click (only when SuppressClickOnForce=true)
        private IntPtr _mouseHook = IntPtr.Zero;
        private Native.LowLevelMouseProc _mouseProc;
        private volatile bool _swallowNextLButtonUp = false;
        private long _swallowUntilMs = 0;

        // Multi-finger swipe & tap haptic state
        private int _mfCount = 0;
        private int _mfPrevTouchCount = 0;
        private long _mfStartMs = 0;
        private int _mfStartX = 0;
        private int _mfStartY = 0;
        private int _mfPeakX = 0;
        private int _mfDirX = 0;
        private int _mfAxis = 0; // 0 = unlocked, 1 = horizontal (X), 2 = vertical (Y)
        private bool _mfSwipeFired = false;
        private long _lastMfSwipeTickMs = 0;
        private bool _mfMoved = false;
        private bool _mfHadButton = false;

        // Two-finger pinch zoom haptic state
        private bool _twoFingerActive = false;
        private double _pinchAnchorDist = 0;
        private long _lastPinchTickMs = 0;
        private long _mfLastEndMs = 0;

        // Calibrate mode stats
        private int _maxTipSeen = 0;
        private int _maxForceSeen = 0;
        private long _lastPrintMs = 0;
        private readonly Stopwatch _sw = Stopwatch.StartNew();

        public TrackpadWindow(AppConfig cfg, string cfgPath, bool calibrateMode, bool swipeDebugMode)
        {
            _cfg = cfg;
            _cfgPath = cfgPath;
            _cfgLastWriteUtc = File.Exists(cfgPath) ? File.GetLastWriteTimeUtc(cfgPath) : DateTime.MinValue;
            _calibrateMode = calibrateMode;
            _swipeDebugMode = swipeDebugMode;
            _shortcut = PeekShortcut.LoadFromPowerToys();
            _haptic = new HapticEngine();

            var cp = new CreateParams
            {
                Caption = "TrackpadForcePeek_Hidden",
                Parent = new IntPtr(-3) // HWND_MESSAGE
            };
            CreateHandle(cp);

            if (_calibrateMode || _swipeDebugMode)
            {
                Thread.Sleep(150);
                RegisterRawInput(true);
                if (_swipeDebugMode)
                {
                    Console.WriteLine("=== 三指 / 四指滑动读数诊断模式 ===");
                    Console.WriteLine("请依次测试：1) 三指横滑切窗口  2) 三指上滑任务视图  3) 四指横滑切桌面");
                    Console.WriteLine("程序会实时记录 dx/dy、手指数、时间戳及 Windows 前台窗口切换瞬间。按 Ctrl+C 退出。\n");
                }
                else
                {
                    Console.WriteLine("=== Magic Trackpad 压力与震动校准模式 ===");
                    Console.WriteLine("当前阈值: ForceThreshold=" + _cfg.ForceThreshold + ", ReleaseThreshold=" + _cfg.ReleaseThreshold);
                    Console.WriteLine("马达震动接口状态: " + _haptic.Status);
                    Console.WriteLine("重按超过阈值会自动触发一次测试震动，按 Ctrl+C 退出。\n");
                }
            }
            else
            {
                InstallMouseHook();
                CheckPeekAndConfig();
                _pollTimer = new System.Windows.Forms.Timer { Interval = 2000 };
                _pollTimer.Tick += (s, e) => CheckPeekAndConfig();
                _pollTimer.Start();
            }
        }

        private void InstallMouseHook()
        {
            if (_mouseHook != IntPtr.Zero) return;
            _mouseProc = MouseHookCallback;
            using (var proc = Process.GetCurrentProcess())
            using (var mod = proc.MainModule)
            {
                _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, Native.GetModuleHandle(mod.ModuleName), 0);
            }
        }

        private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && wParam == (IntPtr)Native.WM_LBUTTONUP && _swallowNextLButtonUp)
            {
                _swallowNextLButtonUp = false;
                if (_sw.ElapsedMilliseconds <= _swallowUntilMs)
                {
                    return (IntPtr)1; // Swallow LBUTTONUP so the pending left-click is cancelled cleanly
                }
            }
            return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private void ArmSuppressNextClick()
        {
            if (!_cfg.SuppressClickOnForce) return;

            // Cancel in-progress mouse capture on the target window so swallowing LBUTTONUP never leaves it stuck
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != IntPtr.Zero)
                Native.PostMessage(fg, Native.WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero);

            var ci = new Native.CURSORINFO { cbSize = Marshal.SizeOf(typeof(Native.CURSORINFO)) };
            if (Native.GetCursorInfo(ref ci))
            {
                IntPtr under = Native.WindowFromPoint(ci.ptScreenPos);
                if (under != IntPtr.Zero && under != fg)
                    Native.PostMessage(under, Native.WM_CANCELMODE, IntPtr.Zero, IntPtr.Zero);
            }

            _swallowUntilMs = _sw.ElapsedMilliseconds + 2500;
            _swallowNextLButtonUp = true;
        }

        private void CheckPeekAndConfig()
        {
            // Hot-reload config.json if modified
            try
            {
                if (File.Exists(_cfgPath))
                {
                    var wt = File.GetLastWriteTimeUtc(_cfgPath);
                    if (wt != _cfgLastWriteUtc)
                    {
                        _cfgLastWriteUtc = wt;
                        _cfg = AppConfig.Load(_cfgPath);
                    }
                }
            }
            catch { }

            // Safety release if Ctrl was held for browser force-click > 2s
            if (_holdingCtrlForBrowser && _sw.ElapsedMilliseconds - _holdingCtrlSinceMs > 2000)
            {
                ReleaseHeldCtrl();
            }

            // Always keep RawInput active for browser force-click, copy/paste, and multi-finger haptics;
            // SyncWithPeek only gates the FileManager -> Peek preview trigger.
            if (!_registered) RegisterRawInput(true);

            bool running = Process.GetProcessesByName("PowerToys.Peek.UI").Length > 0;
            _peekRunning = running;
            if (running)
            {
                _peekWasRunning = true;
                _shortcut = PeekShortcut.LoadFromPowerToys();
            }
            else if (_cfg.ExitWhenPeekCloses && _peekWasRunning)
            {
                Application.Exit();
            }
        }

        private void RegisterRawInput(bool enable)
        {
            var rid = new Native.RAWINPUTDEVICE[1];
            rid[0].usUsagePage = 0x000D;
            rid[0].usUsage = 0x0005;
            rid[0].dwFlags = enable ? (uint)Native.RIDEV_INPUTSINK : (uint)Native.RIDEV_REMOVE;
            rid[0].hwndTarget = enable ? this.Handle : IntPtr.Zero;

            if (Native.RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE))))
            {
                _registered = enable;
            }
        }

        private void ResetState()
        {
            ReleaseHeldCtrl();
            _prevActive = false;
            _triggered = false;
            _releaseTickFired = false;
            _tfTriggered = false;
            _tfOverSinceMs = 0;
            _ffTriggered = false;
            _ffOverSinceMs = 0;
            _triggeredContext = ForegroundContext.Other;
            _overThresholdSinceMs = 0;
            _mfCount = 0;
            _twoFingerActive = false;
        }

        private void ReleaseHeldCtrl()
        {
            if (!_holdingCtrlForBrowser) return;
            _holdingCtrlForBrowser = false;
            var up = new Native.INPUT[] { MakeKey(0x11, true) };
            Native.SendInput(1, up, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_INPUT)
            {
                ProcessRawInput(m.LParam);
            }
            base.WndProc(ref m);
        }

        private bool IsMagicTrackpad(IntPtr hDevice)
        {
            bool cached;
            if (_isMagicTrackpadCache.TryGetValue(hDevice, out cached))
                return cached;

            var info = new Native.RID_DEVICE_INFO();
            uint sz = (uint)Marshal.SizeOf(typeof(Native.RID_DEVICE_INFO));
            info.cbSize = sz;
            IntPtr ptr = Marshal.AllocHGlobal((int)sz);
            bool match = false;
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                if (Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_DEVICEINFO, ptr, ref sz) != 0xFFFFFFFF)
                {
                    info = (Native.RID_DEVICE_INFO)Marshal.PtrToStructure(ptr, typeof(Native.RID_DEVICE_INFO));
                    if (info.dwType == Native.RIM_TYPEHID &&
                        info.hid.usUsagePage == 0x000D &&
                        info.hid.usUsage == 0x0005 &&
                        (info.hid.dwVendorId == 0x8910 || info.hid.dwVendorId == 0x05AC || info.hid.dwVendorId == 0x004C))
                    {
                        match = true;
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }

            _isMagicTrackpadCache[hDevice] = match;
            return match;
        }

        private IntPtr GetPreparsedData(IntPtr hDevice)
        {
            IntPtr ppd;
            if (_preparsedCache.TryGetValue(hDevice, out ppd))
                return ppd;

            uint sz = 0;
            Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_PREPARSEDDATA, IntPtr.Zero, ref sz);
            if (sz == 0) return IntPtr.Zero;

            ppd = Marshal.AllocHGlobal((int)sz);
            if (Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_PREPARSEDDATA, ppd, ref sz) == 0xFFFFFFFF)
            {
                Marshal.FreeHGlobal(ppd);
                return IntPtr.Zero;
            }
            _preparsedCache[hDevice] = ppd;
            return ppd;
        }

        private void ProcessRawInput(IntPtr hRawInput)
        {
            uint sz = 0;
            uint hdrSz = (uint)Marshal.SizeOf(typeof(Native.RAWINPUTHEADER));
            Native.GetRawInputData(hRawInput, Native.RID_INPUT, IntPtr.Zero, ref sz, hdrSz);
            if (sz == 0) return;

            IntPtr buf = Marshal.AllocHGlobal((int)sz);
            try
            {
                if (Native.GetRawInputData(hRawInput, Native.RID_INPUT, buf, ref sz, hdrSz) != sz)
                    return;

                var hdr = (Native.RAWINPUTHEADER)Marshal.PtrToStructure(buf, typeof(Native.RAWINPUTHEADER));
                if (hdr.dwType != Native.RIM_TYPEHID) return;
                if (!IsMagicTrackpad(hdr.hDevice)) return;

                IntPtr ppd = GetPreparsedData(hdr.hDevice);
                if (ppd == IntPtr.Zero) return;

                IntPtr hidPtr = new IntPtr(buf.ToInt64() + hdrSz);
                var rawHid = (Native.RAWHID)Marshal.PtrToStructure(hidPtr, typeof(Native.RAWHID));
                IntPtr reportBase = new IntPtr(hidPtr.ToInt64() + Marshal.SizeOf(typeof(Native.RAWHID)));

                for (uint i = 0; i < rawHid.dwCount; i++)
                {
                    IntPtr report = new IntPtr(reportBase.ToInt64() + i * rawHid.dwSizeHid);
                    HandleReport(ppd, report, rawHid.dwSizeHid);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        private void HandleReport(IntPtr ppd, IntPtr report, uint reportLen)
        {
            ushort[] usages = new ushort[8];
            uint usageLen = (uint)usages.Length;
            bool btnDown = false;
            if (Native.HidP_GetUsages(Native.HidP_Input, 0x0009, 0, usages, ref usageLen, ppd, report, reportLen) == Native.HIDP_STATUS_SUCCESS)
            {
                for (int i = 0; i < usageLen; i++)
                {
                    if (usages[i] == 1) { btnDown = true; break; }
                }
            }

            uint contactCount = 0;
            Native.HidP_GetUsageValue(Native.HidP_Input, 0x000D, 0, 0x0054, out contactCount, ppd, report, reportLen);

            // Count actual touching fingers via Tip Switch (UP=0x000D, U=0x0042) across links 1..5
            // and compute their centroid (avgX, avgY) to prevent slot-swapping jumps!
            int touchingCount = 0;
            long sumX = 0, sumY = 0;
            uint x1 = 0, y1 = 0;
            bool gotFirst = false;
            int maxSlot = (int)Math.Min(contactCount, 5u);
            for (ushort link = 1; link <= maxSlot; link++)
            {
                uint tipLen = (uint)usages.Length;
                if (Native.HidP_GetUsages(Native.HidP_Input, 0x000D, link, usages, ref tipLen, ppd, report, reportLen) == Native.HIDP_STATUS_SUCCESS)
                {
                    bool tipOn = false;
                    for (int i = 0; i < tipLen; i++)
                    {
                        if (usages[i] == 0x0042) { tipOn = true; break; }
                    }
                    if (tipOn)
                    {
                        touchingCount++;
                        uint cx = 0, cy = 0;
                        Native.HidP_GetUsageValue(Native.HidP_Input, 0x0001, link, 0x0030, out cx, ppd, report, reportLen);
                        Native.HidP_GetUsageValue(Native.HidP_Input, 0x0001, link, 0x0031, out cy, ppd, report, reportLen);
                        sumX += cx;
                        sumY += cy;
                        if (!gotFirst) { x1 = cx; y1 = cy; gotFirst = true; }
                    }
                }
            }
            int avgX = touchingCount > 0 ? (int)(sumX / touchingCount) : (int)x1;
            int avgY = touchingCount > 0 ? (int)(sumY / touchingCount) : (int)y1;

            uint sensorForce = 0;
            Native.HidP_GetUsageValue(Native.HidP_Input, 0x0020, 0, 0x0494, out sensorForce, ppd, report, reportLen);

            uint tipPressure = 0;
            Native.HidP_GetUsageValue(Native.HidP_Input, 0x000D, 1, 0x0030, out tipPressure, ppd, report, reportLen);

            int pressure = (int)Math.Max(tipPressure, sensorForce);
            long now = _sw.ElapsedMilliseconds;

            if (_calibrateMode)
            {
                if ((int)tipPressure > _maxTipSeen) _maxTipSeen = (int)tipPressure;
                if ((int)sensorForce > _maxForceSeen) _maxForceSeen = (int)sensorForce;
                if (now - _lastPrintMs >= 60 && (touchingCount > 0 || btnDown || pressure > 0))
                {
                    _lastPrintMs = now;
                    Console.WriteLine(string.Format(
                        "Btn={0}  Touch={1}  Tip={2,3} (Max={3,3})  Force={4,3} (Max={5,3})  Haptic={6}",
                        btnDown ? 1 : 0, touchingCount, tipPressure, _maxTipSeen, sensorForce, _maxForceSeen, _haptic.Status));
                }
            }

            // Release held Ctrl shortly after physical button is released (for browser Ctrl+Click)
            if (_holdingCtrlForBrowser && !btnDown)
            {
                var timer = new System.Windows.Forms.Timer { Interval = 35 };
                timer.Tick += (s, e) => { timer.Stop(); timer.Dispose(); ReleaseHeldCtrl(); };
                timer.Start();
            }

            // --- 1. Multi-finger gesture & pinch haptics (non-calibrate) ---
            if (!_calibrateMode && (_cfg.HapticEnabled || _swipeDebugMode))
            {
                HandleMultiFingerHaptics(ppd, report, reportLen, touchingCount, btnDown, (int)x1, (int)y1, avgX, avgY, now);
            }

            // --- 2. Single-finger Force Click state machine ---
            bool activeCondition = _cfg.RequireButtonClick ? (btnDown && touchingCount == 1) : (touchingCount == 1);

            if (activeCondition)
            {
                if (!_prevActive)
                {
                    _stillAnchorX = (int)x1;
                    _stillAnchorY = (int)y1;
                    _overThresholdSinceMs = 0;
                }

                if (!_triggered)
                {
                    if (pressure >= _cfg.ForceThreshold)
                    {
                        if (_overThresholdSinceMs == 0)
                        {
                            _overThresholdSinceMs = now;
                            _stillAnchorX = (int)x1;
                            _stillAnchorY = (int)y1;
                        }
                        else if (Math.Abs((int)x1 - _stillAnchorX) > _cfg.MaxMove || Math.Abs((int)y1 - _stillAnchorY) > _cfg.MaxMove)
                        {
                            // Finger is actively moving/dragging while pressing hard -> reset timer
                            _overThresholdSinceMs = now;
                            _stillAnchorX = (int)x1;
                            _stillAnchorY = (int)y1;
                        }
                        else if (now - _overThresholdSinceMs >= _cfg.HoldMs)
                        {
                            _triggered = true;
                            _releaseTickFired = false;
                            if (_calibrateMode)
                            {
                                Console.WriteLine(">>> [FORCE CLICK 触发!] 震动: " + _cfg.HapticStrength + " (状态=" + _haptic.Status + ")");
                                if (_cfg.HapticEnabled) _haptic.Fire(_cfg.GetHapticCode());
                            }
                            else
                            {
                                HandleForceClick();
                            }
                        }
                    }
                    else
                    {
                        _overThresholdSinceMs = 0;
                    }
                }
            }
            else
            {
                // Fire release tick right on button lift (!btnDown) so it merges into one single switch rebound
                if (!btnDown && pressure < _cfg.ReleaseThreshold)
                {
                    if (_triggered && !_releaseTickFired && _cfg.HapticEnabled && _cfg.HapticReleaseTick && (_calibrateMode || _triggeredContext != ForegroundContext.Other))
                    {
                        _releaseTickFired = true;
                        _haptic.Fire(AppConfig.ParseHapticCode(_cfg.HapticReleaseStrength, 0x0C0C24));
                    }
                    _triggered = false;
                    _releaseTickFired = false;
                    _triggeredContext = ForegroundContext.Other;
                }
                _overThresholdSinceMs = 0;
            }

            // --- 3. Three-finger Force Click -> Clean Paste (Ctrl+V, zero right-click conflict!) ---
            if (!_calibrateMode && !_swipeDebugMode && _cfg.ThreeFingerForcePasteEnabled)
            {
                if (btnDown && touchingCount == 3)
                {
                    if (!_tfTriggered)
                    {
                        if (pressure >= _cfg.ThreeFingerForceThreshold)
                        {
                            if (_tfOverSinceMs == 0)
                                _tfOverSinceMs = now;
                            else if (now - _tfOverSinceMs >= _cfg.HoldMs)
                            {
                                _tfTriggered = true;
                                if (_cfg.HapticEnabled) _haptic.Fire(_cfg.GetHapticCode());
                                SendShortcut(new PeekShortcut { Ctrl = true, VkCode = 0x56 }); // Ctrl+V
                            }
                        }
                        else
                        {
                            _tfOverSinceMs = 0;
                        }
                    }
                }
                else
                {
                    if (!btnDown)
                    {
                        _tfTriggered = false;
                    }
                    _tfOverSinceMs = 0;
                }
            }

            // --- 4. Four-finger Force Click -> Clipboard History (Win+V) ---
            if (!_calibrateMode && !_swipeDebugMode && _cfg.FourFingerForceClipboardEnabled)
            {
                if (btnDown && touchingCount == 4)
                {
                    if (!_ffTriggered)
                    {
                        if (pressure >= _cfg.FourFingerForceThreshold)
                        {
                            if (_ffOverSinceMs == 0)
                                _ffOverSinceMs = now;
                            else if (now - _ffOverSinceMs >= _cfg.HoldMs)
                            {
                                _ffTriggered = true;
                                if (_cfg.HapticEnabled) _haptic.Fire(_cfg.GetHapticCode());
                                SendShortcut(new PeekShortcut { Win = true, VkCode = 0x56 }); // Win+V
                            }
                        }
                        else
                        {
                            _ffOverSinceMs = 0;
                        }
                    }
                }
                else
                {
                    if (!btnDown)
                    {
                        _ffTriggered = false;
                    }
                    _ffOverSinceMs = 0;
                }
            }

            _prevActive = activeCondition;
        }

        private void HandleMultiFingerHaptics(IntPtr ppd, IntPtr report, uint reportLen, int contactCount, bool btnDown, int x1, int y1, int avgX, int avgY, long now)
        {
            // A. Two-finger Pinch-to-Zoom detent ticks (blocked during/right after 3/4-finger gestures to prevent 3->2 lift ticks!)
            if (!_swipeDebugMode && _cfg.PinchZoomHaptic && contactCount == 2 && !btnDown && _mfCount == 0 && (now - _mfLastEndMs >= 250))
            {
                uint x2 = 0, y2 = 0;
                Native.HidP_GetUsageValue(Native.HidP_Input, 0x0001, 2, 0x0030, out x2, ppd, report, reportLen);
                Native.HidP_GetUsageValue(Native.HidP_Input, 0x0001, 2, 0x0031, out y2, ppd, report, reportLen);
                double dx = (double)x1 - (double)x2;
                double dy = (double)y1 - (double)y2;
                double dist = Math.Sqrt(dx * dx + dy * dy);

                if (!_twoFingerActive)
                {
                    _twoFingerActive = true;
                    _pinchAnchorDist = dist;
                }
                else if (Math.Abs(dist - _pinchAnchorDist) >= _cfg.PinchStep)
                {
                    _pinchAnchorDist = dist;
                    if (now - _lastPinchTickMs >= 85)
                    {
                        _lastPinchTickMs = now;
                        _haptic.Fire(HapticEngine.Tick);
                    }
                }
            }
            else
            {
                _twoFingerActive = false;
            }

            // B. Three / Four-finger Swipe & Tap haptics (using centroid avgX/avgY for smooth, jitter-free cadence)
            if (_swipeDebugMode)
            {
                IntPtr fg = Native.GetForegroundWindow();
                if (fg != _lastDebugFgHwnd && fg != IntPtr.Zero)
                {
                    _lastDebugFgHwnd = fg;
                    var sb = new StringBuilder(128);
                    Native.GetClassName(fg, sb, sb.Capacity);
                    Console.WriteLine(string.Format("[t={0,6}ms] *** 前台窗口切换 -> Class={1} (当前Touch={2}, avg=({3},{4}))", now, sb.ToString(), contactCount, avgX, avgY));
                }
            }

            if (contactCount >= 3)
            {
                if (btnDown) _mfHadButton = true;
                if (_mfCount < 3)
                {
                    _mfCount = contactCount;
                    _mfPrevTouchCount = contactCount;
                    _mfStartMs = now;
                    _mfStartX = avgX;
                    _mfStartY = avgY;
                    _mfPeakX = avgX;
                    _mfDirX = 0;
                    _mfAxis = 0;
                    _mfSwipeFired = false;
                    _mfMoved = false;
                    _mfHadButton = btnDown;
                    if (_swipeDebugMode)
                    {
                        Console.WriteLine(string.Format("\n[t={0,6}ms] --- 多指开始 Touch={1} Start=({2},{3}) ---", now, contactCount, avgX, avgY));
                    }
                }
                else
                {
                    // If finger count changes mid-gesture (e.g. 3 -> 4 or 4 -> 3), smoothly re-anchor centroid
                    if (contactCount != _mfPrevTouchCount)
                    {
                        if (_swipeDebugMode)
                        {
                            Console.WriteLine(string.Format("[t={0,6}ms]     指数量变化 {1} -> {2}, 重锚定 avg=({3},{4})", now, _mfPrevTouchCount, contactCount, avgX, avgY));
                        }
                        _mfPrevTouchCount = contactCount;
                        _mfStartX = avgX;
                        _mfStartY = avgY;
                        _mfPeakX = avgX;
                        _mfDirX = 0;
                        if (contactCount > _mfCount) _mfCount = contactCount;
                        return;
                    }

                    // Track turnaround peak on X axis so reversing direction re-anchors cleanly
                    int signedDx = avgX - _mfStartX;
                    if (_mfDirX == 0 && Math.Abs(signedDx) >= 25)
                    {
                        _mfDirX = signedDx > 0 ? 1 : -1;
                        _mfPeakX = avgX;
                    }
                    else if (_mfDirX > 0)
                    {
                        if (avgX > _mfPeakX) _mfPeakX = avgX;
                        else if (_mfPeakX - avgX >= 35)
                        {
                            _mfStartX = _mfPeakX;
                            _mfDirX = -1;
                            _mfPeakX = avgX;
                        }
                    }
                    else if (_mfDirX < 0)
                    {
                        if (avgX < _mfPeakX) _mfPeakX = avgX;
                        else if (avgX - _mfPeakX >= 35)
                        {
                            _mfStartX = _mfPeakX;
                            _mfDirX = 1;
                            _mfPeakX = avgX;
                        }
                    }

                    int dx = Math.Abs(avgX - _mfStartX);
                    int dy = Math.Abs(avgY - _mfStartY);
                    if (dx > 120 || dy > 120) _mfMoved = true;

                    if (_swipeDebugMode && now - _lastSwipeLogMs >= 35)
                    {
                        _lastSwipeLogMs = now;
                        Console.WriteLine(string.Format("[t={0,6}ms]     Touch={1} Axis={2} dx={3,4} dy={4,4} avg=({5},{6})", now, contactCount, _mfAxis, avgX - _mfStartX, avgY - _mfStartY, avgX, avgY));
                    }

                    // Lock dominant axis once movement exceeds 80 units
                    if (_mfAxis == 0 && (dx >= 80 || dy >= 80))
                    {
                        _mfAxis = (dx >= dy) ? 1 : 2;
                    }

                    if (_cfg.MultiFingerSwipeHaptic && !_mfHadButton && _mfAxis != 0)
                    {
                        int firstStep = _mfCount >= 4 ? _cfg.FourFingerSwipeStep : _cfg.ThreeFingerSwipeStep;
                        int repeatStep = _mfCount >= 4 ? _cfg.FourFingerRepeatStep : _cfg.ThreeFingerRepeatStep;
                        int step = _mfSwipeFired ? repeatStep : ((_mfAxis == 2) ? Math.Min(180, firstStep) : firstStep);
                        int cooldown = Math.Max(75, _mfCount >= 4 ? _cfg.FourFingerSwipeCooldownMs : _cfg.ThreeFingerSwipeCooldownMs);

                        bool hit = (_mfAxis == 1)
                            ? (dx >= step || (_mfSwipeFired && _mfCount == 3 && dy >= Math.Max(180, repeatStep - 60)))
                            : (dy >= step);

                        if (hit)
                        {
                            _mfSwipeFired = true;
                            _mfStartX = avgX;
                            _mfStartY = avgY;
                            _mfPeakX = avgX;
                            if (now - _lastMfSwipeTickMs >= cooldown)
                            {
                                _lastMfSwipeTickMs = now;
                                if (_swipeDebugMode)
                                {
                                    Console.WriteLine(string.Format("[t={0,6}ms] >>> (静音测试) 触发滑动震动 (Touch={1}, Axis={2}, dx={3}, dy={4}, step={5})", now, _mfCount, _mfAxis, dx, dy, step));
                                }
                                else
                                {
                                    uint strength = _mfCount >= 4
                                        ? AppConfig.ParseHapticCode(_cfg.FourFingerHapticStrength, HapticEngine.Soft)
                                        : AppConfig.ParseHapticCode(_cfg.ThreeFingerHapticStrength, HapticEngine.Soft);
                                    _haptic.Fire(strength);
                                }
                            }
                        }
                    }
                }
            }
            else if (_mfCount >= 3 && contactCount == 0)
            {
                long dur = now - _mfStartMs;
                if (_swipeDebugMode)
                {
                    Console.WriteLine(string.Format("[t={0,6}ms] --- 多指结束 MaxTouch={1} 耗时={2}ms ---", now, _mfCount, dur));
                }
                if (!_swipeDebugMode && _cfg.MultiFingerTapHaptic && !_mfSwipeFired && !_mfMoved && !_mfHadButton && dur >= 15 && dur <= 240)
                {
                    uint strength = _mfCount >= 4
                        ? AppConfig.ParseHapticCode(_cfg.FourFingerHapticStrength, HapticEngine.Soft)
                        : AppConfig.ParseHapticCode(_cfg.ThreeFingerHapticStrength, HapticEngine.Soft);
                    _haptic.Fire(strength);
                }
                _mfLastEndMs = now;
                _mfCount = 0;
                _mfPrevTouchCount = 0;
                _mfDirX = 0;
                _mfAxis = 0;
                _mfSwipeFired = false;
                _mfMoved = false;
                _mfHadButton = false;
            }
        }

        private void HandleForceClick()
        {
            var ctx = GetForegroundContext();
            _triggeredContext = ctx;

            if (ctx == ForegroundContext.FileManager)
            {
                if (_cfg.SyncWithPeek && !_peekRunning)
                {
                    _triggeredContext = ForegroundContext.Other;
                    return;
                }
                ArmSuppressNextClick();
                if (_cfg.HapticEnabled) _haptic.Fire(_cfg.GetHapticCode());
                SendShortcut(_shortcut);
            }
            else if (ctx == ForegroundContext.BrowserLink && _cfg.BrowserForceClickEnabled)
            {
                if (_cfg.HapticEnabled) _haptic.Fire(_cfg.GetHapticCode());

                if (string.Equals(_cfg.BrowserForceAction, "MiddleClick", StringComparison.OrdinalIgnoreCase))
                {
                    ArmSuppressNextClick();
                    SendMiddleClick();
                }
                else
                {
                    if (!_holdingCtrlForBrowser)
                    {
                        _holdingCtrlForBrowser = true;
                        _holdingCtrlSinceMs = _sw.ElapsedMilliseconds;
                        var down = new Native.INPUT[] { MakeKey(0x11, false) };
                        Native.SendInput(1, down, Marshal.SizeOf(typeof(Native.INPUT)));
                    }
                }
            }
            else if (ctx == ForegroundContext.TextOrApp && _cfg.ForceCopyPasteEnabled)
            {
                ArmSuppressNextClick();
                TriggerSmartCopyOrPaste();
            }
        }

        private void TriggerSmartCopyOrPaste()
        {
            if (Interlocked.CompareExchange(ref _copyPasteBusy, 1, 0) != 0)
                return;

            int delayMs = Math.Max(30, _cfg.CopyCheckDelayMs);
            bool hapticOn = _cfg.HapticEnabled;
            uint copyHaptic = _cfg.GetHapticCode();

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    uint seqBefore = Native.GetClipboardSequenceNumber();
                    // Try Ctrl+C first
                    SendShortcut(new PeekShortcut { Ctrl = true, VkCode = 0x43 }); // 'C'
                    Thread.Sleep(delayMs);
                    uint seqAfter = Native.GetClipboardSequenceNumber();

                    if (seqAfter != seqBefore)
                    {
                        // Text was selected and copied -> fire force-click haptic
                        if (hapticOn) _haptic.Fire(copyHaptic);
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _copyPasteBusy, 0);
                }
            });
        }

        private static bool IsHandCursor()
        {
            var ci = new Native.CURSORINFO { cbSize = Marshal.SizeOf(typeof(Native.CURSORINFO)) };
            if (Native.GetCursorInfo(ref ci) && ci.hCursor != IntPtr.Zero)
            {
                return ci.hCursor == _handCursor;
            }
            return false;
        }

        private ForegroundContext GetForegroundContext()
        {
            IntPtr hwnd = Native.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return ForegroundContext.Other;

            var sb = new StringBuilder(256);
            Native.GetClassName(hwnd, sb, sb.Capacity);
            string cls = sb.ToString();

            uint pid;
            uint tid = Native.GetWindowThreadProcessId(hwnd, out pid);

            // If focus is inside a text input (e.g. rename box / search box in Explorer or Files), allow Copy/Paste!
            var gti = new Native.GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(Native.GUITHREADINFO)) };
            if (Native.GetGUIThreadInfo(tid, ref gti) && gti.hwndFocus != IntPtr.Zero)
            {
                var fsb = new StringBuilder(256);
                Native.GetClassName(gti.hwndFocus, fsb, fsb.Capacity);
                string fcls = fsb.ToString();
                if (fcls == "Edit" || fcls == "RichEditD2DPT" || fcls.IndexOf("TextBox", StringComparison.OrdinalIgnoreCase) >= 0)
                    return ForegroundContext.TextOrApp;
            }

            if (cls == "CabinetWClass" || cls == "ExploreWClass" || cls == "Progman" || cls == "WorkerW")
                return ForegroundContext.FileManager;

            try
            {
                using (var proc = Process.GetProcessById((int)pid))
                {
                    string pname = proc.ProcessName;
                    if (_cfg.FileManagerProcesses != null)
                    {
                        foreach (var name in _cfg.FileManagerProcesses)
                        {
                            if (string.Equals(pname, name, StringComparison.OrdinalIgnoreCase))
                                return ForegroundContext.FileManager;
                        }
                    }
                    if (_cfg.BrowserProcesses != null)
                    {
                        foreach (var name in _cfg.BrowserProcesses)
                        {
                            if (string.Equals(pname, name, StringComparison.OrdinalIgnoreCase))
                            {
                                // On a browser link (hand cursor) -> open in new background tab; otherwise -> smart copy/paste
                                return IsHandCursor() ? ForegroundContext.BrowserLink : ForegroundContext.TextOrApp;
                            }
                        }
                    }
                }
            }
            catch { }

            return ForegroundContext.TextOrApp;
        }

        private static void SendMiddleClick()
        {
            var inputs = new Native.INPUT[2];
            inputs[0] = new Native.INPUT
            {
                type = Native.INPUT_MOUSE,
                u = new Native.INPUTUNION { mi = new Native.MOUSEINPUT { dwFlags = Native.MOUSEEVENTF_MIDDLEDOWN } }
            };
            inputs[1] = new Native.INPUT
            {
                type = Native.INPUT_MOUSE,
                u = new Native.INPUTUNION { mi = new Native.MOUSEINPUT { dwFlags = Native.MOUSEEVENTF_MIDDLEUP } }
            };
            Native.SendInput(2, inputs, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        private static void SendShortcut(PeekShortcut sc)
        {
            var inputs = new List<Native.INPUT>();
            var mods = new List<ushort>();
            if (sc.Ctrl) mods.Add(0x11);
            if (sc.Alt) mods.Add(0x12);
            if (sc.Shift) mods.Add(0x10);
            if (sc.Win) mods.Add(0x5B);

            foreach (var vk in mods) inputs.Add(MakeKey(vk, false));
            inputs.Add(MakeKey(sc.VkCode, false));
            inputs.Add(MakeKey(sc.VkCode, true));
            for (int i = mods.Count - 1; i >= 0; i--) inputs.Add(MakeKey(mods[i], true));

            Native.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(Native.INPUT)));
        }

        private static Native.INPUT MakeKey(ushort vk, bool keyUp)
        {
            return new Native.INPUT
            {
                type = Native.INPUT_KEYBOARD,
                u = new Native.INPUTUNION
                {
                    ki = new Native.KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = 0,
                        dwFlags = keyUp ? Native.KEYEVENTF_KEYUP : 0,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
        }

        public void Dispose()
        {
            ReleaseHeldCtrl();
            if (_mouseHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(_mouseHook); _mouseHook = IntPtr.Zero; }
            if (_pollTimer != null) { _pollTimer.Stop(); _pollTimer.Dispose(); }
            if (_registered) RegisterRawInput(false);
            if (_haptic != null) _haptic.Dispose();
            foreach (var ppd in _preparsedCache.Values)
            {
                if (ppd != IntPtr.Zero) Marshal.FreeHGlobal(ppd);
            }
            _preparsedCache.Clear();
            DestroyHandle();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool calibrate = false;
            bool swipeDebug = false;
            foreach (var a in args)
            {
                if (a.Equals("--calibrate", StringComparison.OrdinalIgnoreCase))
                    calibrate = true;
                else if (a.Equals("--swipe-debug", StringComparison.OrdinalIgnoreCase))
                    swipeDebug = true;
            }

            if (calibrate || swipeDebug)
            {
                Native.AllocConsole();
            }

            bool createdNew;
            string mutexName = calibrate ? "Local\\TrackpadForcePeek_Calibrate"
                : (swipeDebug ? "Local\\TrackpadForcePeek_SwipeDebug" : "Local\\TrackpadForcePeek_Main");
            using (var mutex = new Mutex(true, mutexName, out createdNew))
            {
                if (!createdNew) return;

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string cfgPath = Path.Combine(baseDir, "config.json");
                var cfg = AppConfig.Load(cfgPath);

                using (var win = new TrackpadWindow(cfg, cfgPath, calibrate, swipeDebug))
                {
                    Application.Run();
                }
            }
        }
    }
}
