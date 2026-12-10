using System;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace TrackpadSettingsWinUI
{
    public enum GpuViewMode
    {
        Grid,
        Contours,
        Glow,
    }

    /// <summary>
    /// Direct3D 11 + HLSL GPU surface adapted from casab/MagicTrackpadVisualizer,
    /// hosted as a native Win32 child HWND inside WinUI 3 MainWindow.
    /// </summary>
    public sealed class GpuTrackpadSurface : IDisposable
    {
        const int MaxTouches = 8;
        const int GridColumns = 240, GridRows = 172;
        const int ConstantFloats = 160;
        const double StaleMs = 1000;
        const float PulseSeconds = 1.5f;
        const float ChargeSeconds = 2.5f;

        static readonly (GpuViewMode Mode, string File, string Vertex, string Pixel, bool Mesh)[] Views =
        [
            (GpuViewMode.Grid, "Grid.hlsl", "GridVS", "GridPS", true),
            (GpuViewMode.Contours, "Contours.hlsl", "FullscreenVS", "ContoursPS", false),
            (GpuViewMode.Glow, "Glow.hlsl", "FullscreenVS", "GlowPS", false),
        ];

        struct Target
        {
            public uint Id;
            public float X, Y, Pressure, Rx, Ry, Angle;
            public bool Tip, Palm, Forced;
        }

        struct Well
        {
            public bool Used, Seen, Palm, Forced;
            public uint Id;
            public float X, Y, Pressure, Presence, Rx, Ry, Angle;
            public float Charge, WaveX, WaveY;
            public double WaveStart;
        }

        readonly object _sync = new();
        readonly Target[] _targets = new Target[MaxTouches];
        int _targetCount;
        long _targetTime;
        bool _button;
        float _padAspect = 160f / 114.9f;
        volatile int _mode;
        volatile bool _running;
        volatile bool _visible;

        IntPtr _hwnd;
        Thread? _thread;
        bool _disposed;

        public event Action<string>? Failed;

        public GpuViewMode Mode
        {
            get => (GpuViewMode)_mode;
            set => _mode = (int)value;
        }

        public GpuTrackpadSurface(IntPtr parentHwnd)
        {
            // WS_CHILD (initially hidden until the Live tab is selected)
            _hwnd = CreateWindowExW(0, "STATIC", "", WS_CHILD, 0, 0, 16, 16,
                parentHwnd, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            _running = true;
            _thread = new Thread(RenderLoop) { IsBackground = true, Name = "D3D11 Trackpad Renderer" };
            _thread.Start();
        }

        public void SetVisible(bool visible)
        {
            if (_hwnd == IntPtr.Zero) return;
            _visible = visible;
            ShowWindow(_hwnd, visible ? SW_SHOWNA : SW_HIDE);
        }

        public void SetBounds(int x, int y, int width, int height)
        {
            if (_hwnd == IntPtr.Zero) return;
            if (width < 2 || height < 2) return;
            MoveWindow(_hwnd, x, y, width, height, true);
        }

        public void SetFrame(TrackpadFrame frame, int forceThreshold, bool forceVisualEnabled)
        {
            lock (_sync)
            {
                _padAspect = (float)frame.MaxX / Math.Max(1, frame.MaxY);
                _button = frame.ButtonDown;
                _targetTime = Stopwatch.GetTimestamp();
                int idx = 0;
                for (int i = 0; i < frame.Fingers.Length && idx < MaxTouches; i++)
                {
                    var c = frame.Fingers[i];
                    if (!c.Active) continue;
                    ref var t = ref _targets[idx++];
                    t.Id = c.Id;
                    t.X = Math.Clamp((float)c.X / frame.MaxX, 0, 1);
                    t.Y = Math.Clamp((float)c.Y / frame.MaxY, 0, 1);
                    t.Pressure = Math.Clamp(c.Pressure / 255f, 0, 1);
                    t.Tip = true;
                    t.Palm = false;
                    t.Forced = forceVisualEnabled && c.Pressure >= forceThreshold;
                    t.Angle = 0;
                    if (c.Width > 0 && c.Height > 0)
                    {
                        t.Rx = Math.Clamp(c.Width / 2f / frame.MaxX, 0.02f, 0.25f);
                        t.Ry = Math.Clamp(c.Height / 2f / frame.MaxY / _padAspect, 0.02f, 0.25f);
                    }
                    else
                    {
                        t.Rx = t.Ry = 0.032f;
                    }
                }
                _targetCount = idx;
            }
        }

        void RenderLoop()
        {
            try { Render(); }
            catch (Exception e) { Failed?.Invoke(e.Message); }
        }

        void Render()
        {
            D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
                [FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0],
                out ID3D11Device device, out ID3D11DeviceContext context).CheckError();
            using var _1 = device;
            using var _2 = context;

            GetClientRect(_hwnd, out RECT client);
            int width = Math.Max(client.Right, 16), height = Math.Max(client.Bottom, 16);
            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory2>();
            using var swapChain = factory.CreateSwapChainForHwnd(device, _hwnd, new SwapChainDescription1
            {
                Width = (uint)width,
                Height = (uint)height,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                BufferUsage = Usage.RenderTargetOutput,
                BufferCount = 2,
                Scaling = Scaling.Stretch,
                SwapEffect = SwapEffect.FlipDiscard,
                AlphaMode = AlphaMode.Ignore,
            });
            factory.MakeWindowAssociation(_hwnd, WindowAssociationFlags.IgnoreAll);

            static string Shader(string file)
            {
                using var stream = typeof(GpuTrackpadSurface).Assembly.GetManifestResourceStream("Shaders/" + file)
                    ?? throw new InvalidOperationException($"{file} is missing from embedded resources");
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            }

            string common = Shader("Common.hlsl");
            var vertexShaders = new ID3D11VertexShader[Views.Length];
            var pixelShaders = new ID3D11PixelShader[Views.Length];
            ID3D11InputLayout? meshLayout = null;
            for (int i = 0; i < Views.Length; i++)
            {
                string source = common + "\n" + Shader(Views[i].File);
                using var vertexCode = Compile(source, Views[i].File, Views[i].Vertex, "vs_4_0");
                using var pixelCode = Compile(source, Views[i].File, Views[i].Pixel, "ps_4_0");
                vertexShaders[i] = device.CreateVertexShader(vertexCode, null);
                pixelShaders[i] = device.CreatePixelShader(pixelCode, null);
                if (Views[i].Mesh)
                    meshLayout ??= device.CreateInputLayout(
                        [new InputElementDescription("POSITION", 0, Format.R32G32_Float, 0, 0)], vertexCode);
            }

            var vertices = new float[(GridColumns + 1) * (GridRows + 1) * 2];
            for (int row = 0, v = 0; row <= GridRows; row++)
                for (int column = 0; column <= GridColumns; column++)
                {
                    vertices[v++] = (float)column / GridColumns;
                    vertices[v++] = (float)row / GridRows;
                }
            var indices = new uint[GridColumns * GridRows * 6];
            for (int row = 0, n = 0; row < GridRows; row++)
                for (int column = 0; column < GridColumns; column++)
                {
                    uint a = (uint)(row * (GridColumns + 1) + column), b = a + 1;
                    uint c = a + GridColumns + 1, d = c + 1;
                    indices[n++] = a; indices[n++] = b; indices[n++] = c;
                    indices[n++] = b; indices[n++] = d; indices[n++] = c;
                }
            using var vertexBuffer = device.CreateBuffer(vertices, BindFlags.VertexBuffer);
            using var indexBuffer = device.CreateBuffer(indices, BindFlags.IndexBuffer);
            using var constantBuffer = device.CreateBuffer(ConstantFloats * sizeof(float), BindFlags.ConstantBuffer);
            using var noCulling = device.CreateRasterizerState(RasterizerDescription.CullNone);

            ID3D11RenderTargetView? target = null;
            var constants = new float[ConstantFloats];
            var wells = new Well[MaxTouches];
            var snapshot = new Target[MaxTouches];
            var background = new Color4(0x0F / 255f, 0x11 / 255f, 0x15 / 255f, 1);
            float click = 0, force = 0;
            int stillFrames = 0, drawnMode = -1;
            var clock = Stopwatch.StartNew();
            double last = 0;

            try
            {
                while (_running)
                {
                    if (!_visible)
                    {
                        Thread.Sleep(50);
                        stillFrames = 0;
                        continue;
                    }

                    GetClientRect(_hwnd, out client);
                    if (client.Right < 2 || client.Bottom < 2)
                    {
                        Thread.Sleep(50);
                        continue;
                    }
                    bool resized = target == null || client.Right != width || client.Bottom != height;
                    if (resized)
                    {
                        target?.Dispose();
                        context.ClearState();
                        (width, height) = (client.Right, client.Bottom);
                        swapChain.ResizeBuffers(0, (uint)width, (uint)height, Format.Unknown).CheckError();
                        using var backBuffer = swapChain.GetBuffer<ID3D11Texture2D>(0);
                        target = device.CreateRenderTargetView(backBuffer, null);
                    }

                    double now = clock.Elapsed.TotalSeconds;
                    float dt = (float)Math.Min(now - last, 0.1);
                    last = now;

                    int count;
                    bool button;
                    float padAspect;
                    lock (_sync)
                    {
                        bool stale = Stopwatch.GetElapsedTime(_targetTime).TotalMilliseconds > StaleMs;
                        count = stale ? 0 : _targetCount;
                        Array.Copy(_targets, snapshot, count);
                        button = !stale && _button;
                        padAspect = _padAspect;
                    }

                    UpdateWells(wells, snapshot, count, dt, now);

                    bool moving = count > 0 || click > 0.002f || force > 0.002f || _mode != drawnMode;
                    for (int i = 0; i < MaxTouches && !moving; i++) moving = wells[i].Used;
                    stillFrames = moving || resized ? 0 : stillFrames + 1;
                    if (stillFrames > 2)
                    {
                        Thread.Sleep(15);
                        continue;
                    }
                    click += ((button ? 1 : 0) - click) * (1 - MathF.Exp(-dt / 0.05f));
                    bool anyForced = false;
                    float charge = 0;
                    for (int i = 0; i < MaxTouches; i++)
                    {
                        if (!wells[i].Used) continue;
                        anyForced |= wells[i].Forced;
                        charge = Math.Max(charge, wells[i].Charge);
                    }
                    force += ((anyForced ? 1 : 0) - force) * (1 - MathF.Exp(-dt / 0.06f));

                    float padWidth = Math.Min(width, height * padAspect), padHeight = padWidth / padAspect;
                    var viewProjection = SheetCamera(padAspect, (float)width / height);
                    MemoryMarshal.Cast<Matrix4x4, float>(MemoryMarshal.CreateSpan(ref viewProjection, 1)).CopyTo(constants);
                    for (int i = 0; i < MaxTouches; i++)
                    {
                        ref var w = ref wells[i];
                        Set(constants, 16 + i * 4, w.X, w.Y, w.Used ? w.Pressure : 0, w.Used ? w.Presence : 0);
                        Set(constants, 48 + i * 4, w.Rx, w.Ry, w.Angle, w.Palm ? 1 : 0);
                        float waveAge = w.Used ? (float)(now - w.WaveStart) : PulseSeconds;
                        Set(constants, 80 + i * 4, w.WaveX, w.WaveY, waveAge, Math.Clamp(1 - waveAge / PulseSeconds, 0, 1));
                        Set(constants, 112 + i * 4, w.Used ? w.Charge : 0, 0, 0, 0);
                    }
                    Set(constants, 144, width, height, (float)(now % 1000), padAspect);
                    Set(constants, 148, click, force, charge, 0);
                    Set(constants, 152, background.R, background.G, background.B, 1);
                    Set(constants, 156, (width - padWidth) / 2, (height - padHeight) / 2, padWidth, padHeight);
                    context.UpdateSubresource(constants, constantBuffer);

                    int view = drawnMode = Math.Clamp(_mode, 0, Views.Length - 1);
                    context.OMSetRenderTargets(target!, null);
                    context.RSSetViewport(0, 0, width, height, 0, 1);
                    context.RSSetState(noCulling);
                    context.ClearRenderTargetView(target, background);
                    context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
                    context.VSSetShader(vertexShaders[view]);
                    context.PSSetShader(pixelShaders[view]);
                    context.VSSetConstantBuffer(0, constantBuffer);
                    context.PSSetConstantBuffer(0, constantBuffer);
                    if (Views[view].Mesh)
                    {
                        context.IASetInputLayout(meshLayout);
                        context.IASetVertexBuffer(0, vertexBuffer, 2 * sizeof(float), 0);
                        context.IASetIndexBuffer(indexBuffer, Format.R32_UInt, 0);
                        context.DrawIndexed((uint)indices.Length, 0, 0);
                    }
                    else
                    {
                        context.IASetInputLayout(null);
                        context.Draw(3, 0);
                    }
                    swapChain.Present(1);
                }
            }
            finally
            {
                context.ClearState();
                target?.Dispose();
                meshLayout?.Dispose();
                foreach (var shader in vertexShaders) shader?.Dispose();
                foreach (var shader in pixelShaders) shader?.Dispose();
            }
        }

        static Blob Compile(string source, string file, string entry, string profile)
        {
            var result = Compiler.Compile(source, entry, file, profile, out Blob code, out Blob errors);
            if (result.Failure)
            {
                string message = (errors?.AsString() ?? result.ToString()).Trim().Split('\n')[0].Trim();
                errors?.Dispose();
                int name = message.IndexOf(file, StringComparison.OrdinalIgnoreCase);
                throw new InvalidOperationException(name >= 0 ? message[name..] : $"{file}: {message}");
            }
            errors?.Dispose();
            return code;
        }

        static void UpdateWells(Well[] wells, Target[] targets, int count, float dt, double now)
        {
            for (int i = 0; i < wells.Length; i++) wells[i].Seen = false;

            for (int t = 0; t < count; t++)
            {
                ref var target = ref targets[t];
                int slot = -1;
                for (int i = 0; i < wells.Length && slot < 0; i++)
                    if (wells[i].Used && wells[i].Id == target.Id) slot = i;
                if (slot < 0)
                {
                    for (int i = 0; i < wells.Length && slot < 0; i++)
                        if (!wells[i].Used) slot = i;
                    if (slot < 0) continue;
                    wells[slot] = new Well
                    {
                        Used = true, Id = target.Id, Rx = target.Rx, Ry = target.Ry, Angle = target.Angle,
                        WaveStart = now - PulseSeconds,
                    };
                }

                ref var w = ref wells[slot];
                w.Seen = true;
                w.Palm = target.Palm;
                if (target.Forced && !w.Forced) (w.WaveX, w.WaveY, w.WaveStart) = (target.X, target.Y, now);
                w.Forced = target.Forced;
                w.Charge = w.Forced
                    ? Math.Min(w.Charge + dt / ChargeSeconds, 1)
                    : w.Charge * MathF.Exp(-dt / 0.12f);
                (w.X, w.Y) = (target.X, target.Y);
                w.Pressure += (target.Pressure - w.Pressure) * (1 - MathF.Exp(-dt / 0.045f));
                w.Presence += ((target.Tip ? 1 : 0.15f) - w.Presence) * (1 - MathF.Exp(-dt / 0.05f));
                float shape = 1 - MathF.Exp(-dt / 0.09f);
                w.Rx += (target.Rx - w.Rx) * shape;
                w.Ry += (target.Ry - w.Ry) * shape;
                float turn = MathF.IEEERemainder(target.Angle - w.Angle, MathF.PI);
                w.Angle += turn * shape * 0.5f;
            }

            float fade = MathF.Exp(-dt / 0.14f);
            for (int i = 0; i < wells.Length; i++)
            {
                ref var w = ref wells[i];
                if (!w.Used || w.Seen) continue;
                w.Presence *= fade;
                w.Pressure *= fade;
                w.Forced = false;
                w.Charge *= MathF.Exp(-dt / 0.12f);
                if (w.Presence < 0.004f && now - w.WaveStart > PulseSeconds) w.Used = false;
            }
        }

        static Matrix4x4 SheetCamera(float padAspect, float viewAspect)
        {
            const float elevation = 40 * MathF.PI / 180, fieldOfView = 32 * MathF.PI / 180;
            var lookAt = new Vector3(0, 0.02f, -0.07f);
            var direction = new Vector3(0, -MathF.Cos(elevation), MathF.Sin(elevation));
            var projection = Matrix4x4.CreatePerspectiveFieldOfView(fieldOfView, viewAspect, 0.05f, 50);

            Matrix4x4 At(float distance) =>
                Matrix4x4.CreateLookAt(lookAt + direction * distance, lookAt, Vector3.UnitZ) * projection;

            bool Fits(float distance)
            {
                var matrix = At(distance);
                for (int corner = 0; corner < 4; corner++)
                {
                    var point = new Vector4((corner & 1) == 0 ? -padAspect / 2 : padAspect / 2, (corner & 2) == 0 ? -0.5f : 0.5f, 0, 1);
                    var clip = Vector4.Transform(point, matrix);
                    if (clip.W <= 0 || MathF.Abs(clip.X / clip.W) > 0.95f || MathF.Abs(clip.Y / clip.W) > 0.9f) return false;
                }
                return true;
            }

            float near = 0.5f, far = 20;
            for (int i = 0; i < 24; i++)
            {
                float middle = (near + far) / 2;
                if (Fits(middle)) far = middle; else near = middle;
            }
            return At(far);
        }

        static void Set(float[] values, int index, float x, float y, float z, float w) =>
            (values[index], values[index + 1], values[index + 2], values[index + 3]) = (x, y, z, w);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _running = false;
            _thread?.Join(1000);
            if (_hwnd != IntPtr.Zero)
            {
                DestroyWindow(_hwnd);
                _hwnd = IntPtr.Zero;
            }
        }

        const uint WS_CHILD = 0x40000000;
        const int SW_HIDE = 0, SW_SHOWNA = 8;

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowExW(uint exStyle, string className, string windowName, uint style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport("user32.dll")]
        static extern bool DestroyWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hwnd, int nCmdShow);

        [DllImport("user32.dll")]
        static extern bool MoveWindow(IntPtr hwnd, int x, int y, int width, int height, bool repaint);

        [DllImport("user32.dll")]
        static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
    }
}
