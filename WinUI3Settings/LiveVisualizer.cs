using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace TrackpadSettingsWinUI
{
    public struct FingerContact
    {
        public bool Active;
        public uint Id;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int Pressure;
    }

    public sealed class TrackpadFrame
    {
        public bool ButtonDown;
        public int SensorForce;
        public int TouchCount;
        public int MaxX = 7612;
        public int MaxY = 5065;
        public readonly FingerContact[] Fingers = new FingerContact[5];
    }

    public sealed class TrackpadLiveReader : IDisposable
    {
        private const int WM_INPUT = 0x00FF;
        private const int RID_INPUT = 0x10000003;
        private const int RIDEV_INPUTSINK = 0x00000100;
        private const int RIDEV_REMOVE = 0x00000001;
        private const uint RIDI_PREPARSEDDATA = 0x20000005;
        private const uint RIDI_DEVICEINFO = 0x2000000B;
        private const int RIM_TYPEHID = 2;
        private const int HidP_Input = 0;
        private const int HIDP_STATUS_SUCCESS = 0x00110000;
        private const nuint SubclassId = 0x4D545032; // "MTP2"

        private delegate IntPtr SubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, nuint uIdSubclass, nuint dwRefData);

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTHEADER { public uint dwType, dwSize; public IntPtr hDevice, wParam; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWHID { public uint dwSizeHid, dwCount; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RID_DEVICE_INFO_HID { public uint dwVendorId, dwProductId, dwVersionNumber; public ushort usUsagePage, usUsage; }

        [StructLayout(LayoutKind.Explicit, Size = 32)]
        private struct RID_DEVICE_INFO
        {
            [FieldOffset(0)] public uint cbSize;
            [FieldOffset(4)] public uint dwType;
            [FieldOffset(8)] public RID_DEVICE_INFO_HID hid;
        }

        [DllImport("comctl32.dll")]
        private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass, nuint dwRefData);

        [DllImport("comctl32.dll")]
        private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass);

        [DllImport("comctl32.dll")]
        private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand, IntPtr pData, ref uint pcbSize);

        [DllImport("hid.dll")]
        private static extern int HidP_GetUsageValue(int reportType, ushort usagePage, ushort link, ushort usage, out uint val, IntPtr ppd, IntPtr report, uint len);

        [DllImport("hid.dll")]
        private static extern int HidP_GetUsages(int reportType, ushort usagePage, ushort link, [Out] ushort[] list, ref uint listLen, IntPtr ppd, IntPtr report, uint len);

        private readonly IntPtr _hwnd;
        private readonly SubclassProc _proc;
        private readonly Dictionary<IntPtr, bool> _isMtCache = new();
        private readonly Dictionary<IntPtr, IntPtr> _ppdCache = new();
        private bool _active;
        private bool _disposed;

        public event Action<TrackpadFrame>? FrameReceived;

        public TrackpadLiveReader(IntPtr hwnd)
        {
            _hwnd = hwnd;
            _proc = WndProc;
            SetWindowSubclass(_hwnd, _proc, SubclassId, 0);
        }

        public void SetActive(bool enable)
        {
            if (_active == enable) return;
            var rid = new[]
            {
                new RAWINPUTDEVICE
                {
                    usUsagePage = 0x000D,
                    usUsage = 0x0005,
                    dwFlags = enable ? (uint)RIDEV_INPUTSINK : (uint)RIDEV_REMOVE,
                    hwndTarget = enable ? _hwnd : IntPtr.Zero
                }
            };
            if (RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
                _active = enable;
        }

        private IntPtr WndProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, nuint uIdSubclass, nuint dwRefData)
        {
            if (uMsg == WM_INPUT && _active)
            {
                try { ProcessRawInput(lParam); } catch { }
            }
            return DefSubclassProc(hWnd, uMsg, wParam, lParam);
        }

        private bool IsMagicTrackpad(IntPtr hDev)
        {
            if (_isMtCache.TryGetValue(hDev, out bool cached)) return cached;
            uint sz = (uint)Marshal.SizeOf<RID_DEVICE_INFO>();
            var info = new RID_DEVICE_INFO { cbSize = sz };
            IntPtr ptr = Marshal.AllocHGlobal((int)sz);
            bool ok = false;
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                if (GetRawInputDeviceInfo(hDev, RIDI_DEVICEINFO, ptr, ref sz) != 0xFFFFFFFF)
                {
                    info = Marshal.PtrToStructure<RID_DEVICE_INFO>(ptr);
                    ok = info.dwType == RIM_TYPEHID &&
                         info.hid.usUsagePage == 0x000D &&
                         info.hid.usUsage == 0x0005 &&
                         (info.hid.dwVendorId == 0x8910 || info.hid.dwVendorId == 0x05AC || info.hid.dwVendorId == 0x004C);
                }
            }
            finally { Marshal.FreeHGlobal(ptr); }
            _isMtCache[hDev] = ok;
            return ok;
        }

        private IntPtr GetPpd(IntPtr hDev)
        {
            if (_ppdCache.TryGetValue(hDev, out IntPtr ppd)) return ppd;
            uint sz = 0;
            GetRawInputDeviceInfo(hDev, RIDI_PREPARSEDDATA, IntPtr.Zero, ref sz);
            if (sz == 0) return IntPtr.Zero;
            ppd = Marshal.AllocHGlobal((int)sz);
            if (GetRawInputDeviceInfo(hDev, RIDI_PREPARSEDDATA, ppd, ref sz) == 0xFFFFFFFF)
            {
                Marshal.FreeHGlobal(ppd);
                return IntPtr.Zero;
            }
            _ppdCache[hDev] = ppd;
            return ppd;
        }

        private void ProcessRawInput(IntPtr hRaw)
        {
            uint sz = 0;
            uint hdrSz = (uint)Marshal.SizeOf<RAWINPUTHEADER>();
            GetRawInputData(hRaw, RID_INPUT, IntPtr.Zero, ref sz, hdrSz);
            if (sz == 0) return;

            IntPtr buf = Marshal.AllocHGlobal((int)sz);
            try
            {
                if (GetRawInputData(hRaw, RID_INPUT, buf, ref sz, hdrSz) != sz) return;
                var hdr = Marshal.PtrToStructure<RAWINPUTHEADER>(buf);
                if (hdr.dwType != RIM_TYPEHID || !IsMagicTrackpad(hdr.hDevice)) return;

                IntPtr ppd = GetPpd(hdr.hDevice);
                if (ppd == IntPtr.Zero) return;

                IntPtr hidPtr = IntPtr.Add(buf, (int)hdrSz);
                var rawHid = Marshal.PtrToStructure<RAWHID>(hidPtr);
                IntPtr reportBase = IntPtr.Add(hidPtr, Marshal.SizeOf<RAWHID>());

                for (uint i = 0; i < rawHid.dwCount; i++)
                {
                    IntPtr report = IntPtr.Add(reportBase, (int)(i * rawHid.dwSizeHid));
                    ParseReport(ppd, report, rawHid.dwSizeHid);
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        private void ParseReport(IntPtr ppd, IntPtr report, uint len)
        {
            var frame = new TrackpadFrame();
            ushort[] usages = new ushort[8];
            uint uLen = (uint)usages.Length;
            if (HidP_GetUsages(HidP_Input, 0x0009, 0, usages, ref uLen, ppd, report, len) == HIDP_STATUS_SUCCESS)
            {
                for (int i = 0; i < uLen; i++)
                    if (usages[i] == 1) { frame.ButtonDown = true; break; }
            }

            HidP_GetUsageValue(HidP_Input, 0x000D, 0, 0x0054, out uint contactCount, ppd, report, len);
            HidP_GetUsageValue(HidP_Input, 0x0020, 0, 0x0494, out uint sensorForce, ppd, report, len);
            frame.SensorForce = (int)sensorForce;

            int slots = (int)Math.Min(contactCount, 5u);
            for (int i = 0; i < slots; i++)
            {
                ushort link = (ushort)(i + 1);
                uLen = (uint)usages.Length;
                bool tip = false;
                if (HidP_GetUsages(HidP_Input, 0x000D, link, usages, ref uLen, ppd, report, len) == HIDP_STATUS_SUCCESS)
                {
                    for (int k = 0; k < uLen; k++)
                        if (usages[k] == 0x0042) { tip = true; break; }
                }
                if (!tip) continue;

                HidP_GetUsageValue(HidP_Input, 0x000D, link, 0x0051, out uint id, ppd, report, len);
                HidP_GetUsageValue(HidP_Input, 0x0001, link, 0x0030, out uint x, ppd, report, len);
                HidP_GetUsageValue(HidP_Input, 0x0001, link, 0x0031, out uint y, ppd, report, len);
                HidP_GetUsageValue(HidP_Input, 0x000D, link, 0x0048, out uint w, ppd, report, len);
                HidP_GetUsageValue(HidP_Input, 0x000D, link, 0x0049, out uint h, ppd, report, len);
                HidP_GetUsageValue(HidP_Input, 0x000D, link, 0x0030, out uint p, ppd, report, len);

                frame.Fingers[i] = new FingerContact
                {
                    Active = true,
                    Id = id,
                    X = (int)x,
                    Y = (int)y,
                    Width = (int)w,
                    Height = (int)h,
                    Pressure = (int)p
                };
                frame.TouchCount++;
            }

            FrameReceived?.Invoke(frame);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SetActive(false);
            RemoveWindowSubclass(_hwnd, _proc, SubclassId);
            foreach (var p in _ppdCache.Values)
                if (p != IntPtr.Zero) Marshal.FreeHGlobal(p);
            _ppdCache.Clear();
        }
    }

    public enum VisualizerMode { GridDent, Contour, Glow }

    public sealed class TrackpadVisualizerRenderer
    {
        private sealed class Shockwave
        {
            public double Nx, Ny;
            public double Progress; // 0..1
        }

        private readonly Canvas _canvas;
        private readonly List<Shockwave> _waves = new();
        private readonly HashSet<uint> _forceEngaged = new();

        public VisualizerMode Mode { get; set; } = VisualizerMode.GridDent;
        public int ForceThreshold { get; set; } = 155;
        public bool FireHapticOnForce { get; set; } = false;

        public TrackpadVisualizerRenderer(Canvas canvas)
        {
            _canvas = canvas;
        }

        public void Render(TrackpadFrame frame)
        {
            double w = _canvas.ActualWidth;
            double h = _canvas.ActualHeight;
            if (w < 40 || h < 40) return;

            // Update force-click shockwave triggers per finger
            var currentEngaged = new HashSet<uint>();
            foreach (var f in frame.Fingers)
            {
                if (!f.Active) continue;
                if (f.Pressure >= ForceThreshold)
                {
                    currentEngaged.Add(f.Id);
                    if (!_forceEngaged.Contains(f.Id))
                    {
                        _waves.Add(new Shockwave
                        {
                            Nx = Math.Clamp((double)f.X / frame.MaxX, 0, 1),
                            Ny = Math.Clamp((double)f.Y / frame.MaxY, 0, 1),
                            Progress = 0
                        });
                        if (FireHapticOnForce) DriverControl.TestHaptic(0x08081E);
                    }
                }
            }
            _forceEngaged.Clear();
            foreach (var id in currentEngaged) _forceEngaged.Add(id);

            // Advance shockwaves
            for (int i = _waves.Count - 1; i >= 0; i--)
            {
                _waves[i].Progress += 0.055;
                if (_waves[i].Progress >= 1.0) _waves.RemoveAt(i);
            }

            _canvas.Children.Clear();

            // 1. Background Grid (with 3D dent deformation in GridDent mode!)
            if (Mode == VisualizerMode.GridDent)
                DrawDeformedGrid(frame, w, h);
            else
                DrawSubtleGrid(w, h);

            // 2. Shockwaves
            foreach (var sw in _waves)
            {
                double r = 20 + sw.Progress * Math.Min(w, h) * 0.42;
                byte alpha = (byte)(220 * (1.0 - sw.Progress));
                var el = new Ellipse
                {
                    Width = r * 2,
                    Height = r * 2,
                    Stroke = new SolidColorBrush(Color.FromArgb(alpha, 0xFF, 0x5C, 0xA8)),
                    StrokeThickness = 3.0 * (1.0 - sw.Progress * 0.6)
                };
                Canvas.SetLeft(el, sw.Nx * w - r);
                Canvas.SetTop(el, sw.Ny * h - r);
                _canvas.Children.Add(el);
            }

            // 3. Per-finger visuals
            foreach (var f in frame.Fingers)
            {
                if (!f.Active) continue;
                double cx = Math.Clamp((double)f.X / frame.MaxX, 0, 1) * w;
                double cy = Math.Clamp((double)f.Y / frame.MaxY, 0, 1) * h;
                double pNorm = Math.Clamp(f.Pressure / 253.0, 0, 1);
                bool isForce = f.Pressure >= ForceThreshold;
                Color baseCol = GetPressureColor(pNorm, isForce);

                if (Mode == VisualizerMode.Contour)
                {
                    int rings = 2 + (int)(pNorm * 5);
                    for (int rIdx = rings; rIdx >= 1; rIdx--)
                    {
                        double rad = 12 + rIdx * (9 + pNorm * 8);
                        byte a = (byte)(40 + (rings - rIdx + 1) * 28);
                        var ring = new Ellipse
                        {
                            Width = rad * 2,
                            Height = rad * 2,
                            Stroke = new SolidColorBrush(Color.FromArgb(a, baseCol.R, baseCol.G, baseCol.B)),
                            StrokeThickness = rIdx == 1 ? 2.5 : 1.5,
                            Fill = rIdx == 1 ? new SolidColorBrush(Color.FromArgb(75, baseCol.R, baseCol.G, baseCol.B)) : null
                        };
                        Canvas.SetLeft(ring, cx - rad);
                        Canvas.SetTop(ring, cy - rad);
                        _canvas.Children.Add(ring);
                    }
                }
                else
                {
                    // Glow / GridDent contact footprint
                    double rx = Math.Max(16, (f.Width / 1020.0) * 65 + pNorm * 24);
                    double ry = Math.Max(16, (f.Height / 1020.0) * 65 + pNorm * 24);
                    var outer = new Ellipse
                    {
                        Width = rx * 2.4,
                        Height = ry * 2.4,
                        Fill = new SolidColorBrush(Color.FromArgb((byte)(35 + pNorm * 65), baseCol.R, baseCol.G, baseCol.B))
                    };
                    Canvas.SetLeft(outer, cx - rx * 1.2);
                    Canvas.SetTop(outer, cy - ry * 1.2);
                    _canvas.Children.Add(outer);

                    var core = new Ellipse
                    {
                        Width = rx * 1.3,
                        Height = ry * 1.3,
                        Fill = new SolidColorBrush(Color.FromArgb(170, baseCol.R, baseCol.G, baseCol.B)),
                        Stroke = new SolidColorBrush(Colors.White),
                        StrokeThickness = isForce ? 2.5 : 1.2
                    };
                    Canvas.SetLeft(core, cx - rx * 0.65);
                    Canvas.SetTop(core, cy - ry * 0.65);
                    _canvas.Children.Add(core);
                }

                // Pressure label on finger
                var lbl = new TextBlock
                {
                    Text = isForce ? $"FORCE {f.Pressure}" : f.Pressure.ToString(),
                    FontSize = isForce ? 12 : 11,
                    FontFamily = new FontFamily("Consolas"),
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = new SolidColorBrush(Colors.White)
                };
                Canvas.SetLeft(lbl, cx - (isForce ? 32 : 12));
                Canvas.SetTop(lbl, cy - 8);
                _canvas.Children.Add(lbl);
            }
        }

        private void DrawDeformedGrid(TrackpadFrame frame, double w, double h)
        {
            const int cols = 20, rows = 13;
            var pts = new Point[cols + 1, rows + 1];

            for (int ix = 0; ix <= cols; ix++)
            {
                for (int iy = 0; iy <= rows; iy++)
                {
                    double px = (double)ix / cols * w;
                    double py = (double)iy / rows * h;
                    double ox = 0, oy = 0;

                    foreach (var f in frame.Fingers)
                    {
                        if (!f.Active) continue;
                        double fx = Math.Clamp((double)f.X / frame.MaxX, 0, 1) * w;
                        double fy = Math.Clamp((double)f.Y / frame.MaxY, 0, 1) * h;
                        double dx = fx - px;
                        double dy = fy - py;
                        double d2 = dx * dx + dy * dy;
                        double sigma = 4200 + f.Pressure * 28;
                        double pull = Math.Exp(-d2 / sigma) * (0.14 + (f.Pressure / 253.0) * 0.42);
                        ox += dx * pull;
                        oy += dy * pull + (f.Pressure / 253.0) * 14 * Math.Exp(-d2 / sigma); // 3D depth drop
                    }
                    pts[ix, iy] = new Point(px + ox, py + oy);
                }
            }

            var stroke = new SolidColorBrush(Color.FromArgb(65, 0x70, 0xB8, 0xFF));
            for (int iy = 0; iy <= rows; iy++)
            {
                var pl = new Polyline { Stroke = stroke, StrokeThickness = 1 };
                for (int ix = 0; ix <= cols; ix++) pl.Points.Add(pts[ix, iy]);
                _canvas.Children.Add(pl);
            }
            for (int ix = 0; ix <= cols; ix++)
            {
                var pl = new Polyline { Stroke = stroke, StrokeThickness = 1 };
                for (int iy = 0; iy <= rows; iy++) pl.Points.Add(pts[ix, iy]);
                _canvas.Children.Add(pl);
            }
        }

        private void DrawSubtleGrid(double w, double h)
        {
            var stroke = new SolidColorBrush(Color.FromArgb(28, 0xFF, 0xFF, 0xFF));
            for (int i = 1; i < 8; i++)
            {
                _canvas.Children.Add(new Line { X1 = w * i / 8, Y1 = 0, X2 = w * i / 8, Y2 = h, Stroke = stroke, StrokeThickness = 1 });
            }
            for (int j = 1; j < 5; j++)
            {
                _canvas.Children.Add(new Line { X1 = 0, Y1 = h * j / 5, X2 = w, Y2 = h * j / 5, Stroke = stroke, StrokeThickness = 1 });
            }
        }

        private static Color GetPressureColor(double pNorm, bool isForce)
        {
            if (isForce) return Color.FromArgb(255, 0xFF, 0x3B, 0x8D); // vivid Force Click pink/crimson
            if (pNorm < 0.35) return Color.FromArgb(255, 0x38, 0xBD, 0xF8); // light touch cyan
            return Color.FromArgb(255, 0xA8, 0x55, 0xF7); // normal click purple
        }
    }
}
