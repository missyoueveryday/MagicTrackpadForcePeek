using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using Windows.Graphics;
using WinRT.Interop;

namespace TrackpadSettingsWinUI
{
    public sealed class HapticEditorPanel : StackPanel
    {
        private readonly Slider _slMain, _slSharp, _slDeep;
        private readonly TextBlock _txtHex, _txtMain, _txtSharp, _txtDeep;

        public uint Value
        {
            get => ((uint)Math.Round(_slDeep.Value) << 16)
                 | ((uint)Math.Round(_slSharp.Value) << 8)
                 | (uint)Math.Round(_slMain.Value);
            set
            {
                _slMain.Value = Math.Min(80, value & 0xFF);
                _slSharp.Value = Math.Min(32, (value >> 8) & 0xFF);
                _slDeep.Value = Math.Min(64, (value >> 16) & 0xFF);
                UpdateLabels();
            }
        }

        public HapticEditorPanel(string title, uint initial)
        {
            Spacing = 4;
            Margin = new Thickness(0, 4, 0, 6);

            var header = new Grid { ColumnSpacing = 10 };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var lblTitle = new TextBlock { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            _txtHex = new TextBlock { FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8 };
            var btnTest = new Button { Content = "试震", Padding = new Thickness(12, 4, 12, 4) };
            btnTest.Click += (s, e) => DriverControl.TestHaptic(Value);

            Grid.SetColumn(lblTitle, 0);
            Grid.SetColumn(_txtHex, 1);
            Grid.SetColumn(btnTest, 2);
            header.Children.Add(lblTitle);
            header.Children.Add(_txtHex);
            header.Children.Add(btnTest);
            Children.Add(header);

            _slMain = AddRow("震动强度", 0, 80, out _txtMain);
            _slSharp = AddRow("清脆度", 0, 32, out _txtSharp);
            _slDeep = AddRow("厚重感", 0, 64, out _txtDeep);

            Value = initial;
        }

        private Slider AddRow(string label, double min, double max, out TextBlock valTxt)
        {
            var g = new Grid { ColumnSpacing = 10 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });

            var t = new TextBlock { Text = label, FontSize = 12, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center };
            var sl = new Slider { Minimum = min, Maximum = max, StepFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
            var vt = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            valTxt = vt;

            sl.ValueChanged += (s, e) => UpdateLabels();
            Grid.SetColumn(t, 0); Grid.SetColumn(sl, 1); Grid.SetColumn(vt, 2);
            g.Children.Add(t); g.Children.Add(sl); g.Children.Add(vt);
            Children.Add(g);
            return sl;
        }

        private void UpdateLabels()
        {
            uint v = Value;
            _txtHex.Text = $"0x{v:X6}";
            uint mainV = v & 0xFF;
            uint sharpV = (v >> 8) & 0xFF;
            uint deepV = (v >> 16) & 0xFF;
            _txtMain.Text = $"{(int)Math.Round(mainV * 100.0 / 80.0)}% ({mainV})";
            _txtSharp.Text = $"{(int)Math.Round(sharpV * 100.0 / 32.0)}% ({sharpV})";
            _txtDeep.Text = $"{(int)Math.Round(deepV * 100.0 / 64.0)}% ({deepV})";
        }
    }

    public sealed partial class MainWindow : Window
    {
        private readonly string _workDir;
        private readonly string _cfgPath;
        private readonly string _daemonExe;

        private DriverSettings _drv;
        private ForcePeekConfig _cfg;
        private readonly Stack<DriverSettings> _drvUndoStack = new();
        private readonly Stack<ForcePeekConfig> _cfgUndoStack = new();

        private readonly HapticEditorPanel _edDrvClick;
        private readonly HapticEditorPanel _edDrvRelease;
        private readonly HapticEditorPanel _edForceHaptic;
        private readonly HapticEditorPanel _ed3Haptic;
        private readonly HapticEditorPanel _ed4Haptic;

        private bool _initializing = true;
        private readonly DispatcherTimer _timer;
        private readonly TrackpadLiveReader _liveReader;
        private readonly GpuTrackpadSurface _gpuSurface;
        private TrackpadFrame _latestFrame = new();
        private readonly DispatcherTimer _vizTimer;
        private readonly Dictionary<uint, double> _vizForceSince = new();
        private readonly Stopwatch _vizClock = Stopwatch.StartNew();
        private double _nextBuzzSec = 0;
        private readonly System.Collections.Concurrent.BlockingCollection<uint> _vizHapticQueue = new(2);
        private bool _isLiveTabActive = false;

        public MainWindow()
        {
            InitializeComponent();

            // Resolve c:\1\TrackpadForcePeek (works whether run from publish dir or root dir)
            _workDir = ResolveWorkDir();
            _cfgPath = Path.Combine(_workDir, "config.json");
            _daemonExe = Path.Combine(_workDir, "TrackpadForcePeek.exe");

            // Setup Fluent TitleBar + Window size
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            var hWnd = WindowNative.GetWindowHandle(this);
            var appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(hWnd));
            appWindow.Resize(new SizeInt32(980, 720));

            _drv = DriverRegistry.Load();
            _cfg = ForcePeekConfig.Load(_cfgPath);

            _edDrvClick = new HapticEditorPanel("原生按下反馈 (FeedbackClick)", (uint)_drv.FeedbackClick);
            _edDrvRelease = new HapticEditorPanel("原生抬起回弹 (FeedbackRelease)", (uint)_drv.FeedbackRelease);
            HostDrvHaptics.Children.Add(_edDrvClick);
            HostDrvHaptics.Children.Add(_edDrvRelease);

            _edForceHaptic = new HapticEditorPanel("重按二段震动强度 (Force Click)", _cfg.HapticStrength);
            HostForceHaptic.Children.Add(_edForceHaptic);

            _ed3Haptic = new HapticEditorPanel("三指震动强度", _cfg.ThreeFingerHapticStrength);
            Host3Haptic.Children.Add(_ed3Haptic);

            _ed4Haptic = new HapticEditorPanel("四指震动强度", _cfg.FourFingerHapticStrength);
            Host4Haptic.Children.Add(_ed4Haptic);

            // Dedicated background worker for visualizer haptics (Bluetooth takes ~70ms, never block UI thread!)
            var vizHapticThread = new System.Threading.Thread(() =>
            {
                foreach (var strength in _vizHapticQueue.GetConsumingEnumerable())
                    DriverControl.TestHaptic(strength);
            }) { IsBackground = true, Name = "VizHapticWorker" };
            vizHapticThread.Start();

            // Embedded Direct3D 11 GPU Visualizer (initialize BEFORE selecting first NavView tab!)
            _gpuSurface = new GpuTrackpadSurface(hWnd);
            _gpuSurface.Failed += err => DispatcherQueue.TryEnqueue(() => SetStatus(L10n.T("GPU 渲染器提示：", "GPU renderer notice: ") + err));
            _liveReader = new TrackpadLiveReader(hWnd);
            _liveReader.FrameReceived += frame =>
            {
                _latestFrame = frame;
                int th = (int)Math.Round(SlForceTh.Value);
                int relTh = (int)Math.Round(SlRelTh.Value);
                bool forceVis = TsVizForce.IsOn;
                _gpuSurface.SetFrame(frame, th, forceVis);

                // Original MagicTrackpadVisualizer force-click shockwave tick + progressive growing charge buzz!
                if (forceVis && TsVizHaptic.IsOn)
                {
                    double now = _vizClock.Elapsed.TotalSeconds;
                    bool engagedNew = false;
                    bool releasedWhileTouching = false;

                    // Check existing engaged fingers
                    var toRemove = new List<uint>();
                    foreach (var kv in _vizForceSince)
                    {
                        bool touching = false, holding = false;
                        foreach (var f in frame.Fingers)
                        {
                            if (!f.Active || f.Id != kv.Key) continue;
                            touching = true;
                            holding = f.Pressure > relTh;
                            break;
                        }
                        if (!holding)
                        {
                            toRemove.Add(kv.Key);
                            if (touching) releasedWhileTouching = true;
                        }
                    }
                    foreach (var id in toRemove) _vizForceSince.Remove(id);

                    // Check newly engaged fingers
                    foreach (var f in frame.Fingers)
                    {
                        if (!f.Active || _vizForceSince.ContainsKey(f.Id)) continue;
                        if (f.Pressure >= th)
                        {
                            _vizForceSince[f.Id] = now;
                            engagedNew = true;
                        }
                    }

                    if (engagedNew)
                    {
                        _vizHapticQueue.TryAdd(0x08081E); // Firm shockwave tick
                        _nextBuzzSec = now + 0.25;
                    }
                    else if (releasedWhileTouching)
                    {
                        _vizHapticQueue.TryAdd(0x040415); // Light release tick
                    }
                    else if (_vizForceSince.Count > 0 && now >= _nextBuzzSec)
                    {
                        double maxHeld = 0;
                        foreach (var start in _vizForceSince.Values)
                            maxHeld = Math.Max(maxHeld, now - start);
                        if (maxHeld < 6.0)
                        {
                            double charge = Math.Min(maxHeld / 2.5, 1.0);
                            double lvl = Math.Pow(charge, 1.3);
                            uint mainB = (uint)Math.Round(0x0C + (0x1E - 0x0C) * lvl);
                            uint restB = (uint)Math.Round(2 + 6 * lvl);
                            _vizHapticQueue.TryAdd((restB << 16) | (restB << 8) | mainB);
                            _nextBuzzSec = now + 0.22 - 0.13 * charge;
                        }
                    }
                }
                else
                {
                    _vizForceSince.Clear();
                }
            };
            _vizTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) }; // 30fps text telemetry
            _vizTimer.Tick += (s, e) => RenderLiveTelemetry();

            SyncDriverControlsFromModel();
            SyncDaemonControlsFromModel();
            TsStartup.IsOn = IsStartupEnabled();
            _initializing = false;
            NavView.SelectedItem = NavView.MenuItems[0];
            UpdateSliderLabels();
            ApplyLanguage();

            RefreshStatus();
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _timer.Tick += (s, e) => RefreshStatus();
            _timer.Start();

            Closed += (s, e) =>
            {
                _vizTimer.Stop();
                _timer.Stop();
                _vizHapticQueue.CompleteAdding();
                _liveReader.Dispose();
                _gpuSurface.Dispose();
            };
        }

        private static string ResolveWorkDir()
        {
            string dir = AppContext.BaseDirectory;
            if (File.Exists(Path.Combine(dir, "TrackpadForcePeek.exe")) || File.Exists(Path.Combine(dir, "config.json")))
                return dir;
            if (Directory.Exists(@"c:\1\TrackpadForcePeek"))
                return @"c:\1\TrackpadForcePeek";
            return dir;
        }

        private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (_initializing || PageDriver == null || PageForce == null || PageGesture == null || PageLive == null || PageService == null) return;
            if (args.SelectedItemContainer?.Tag is not string tag) return;
            PageDriver.Visibility = tag == "driver" ? Visibility.Visible : Visibility.Collapsed;
            PageForce.Visibility = tag == "force" ? Visibility.Visible : Visibility.Collapsed;
            PageGesture.Visibility = tag == "gesture" ? Visibility.Visible : Visibility.Collapsed;
            PageLive.Visibility = tag == "live" ? Visibility.Visible : Visibility.Collapsed;
            PageService.Visibility = tag == "service" ? Visibility.Visible : Visibility.Collapsed;

            _isLiveTabActive = tag == "live";
            if (_gpuSurface != null && _liveReader != null && _vizTimer != null)
            {
                _liveReader.SetActive(_isLiveTabActive);
                _gpuSurface.SetVisible(_isLiveTabActive);
                if (_isLiveTabActive)
                {
                    UpdateGpuHostBounds();
                    _vizTimer.Start();
                }
                else
                {
                    _vizTimer.Stop();
                }
            }
        }

        private void GpuHostBorder_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateGpuHostBounds();
        private void GpuHostBorder_LayoutUpdated(object? sender, object e) { if (_isLiveTabActive) UpdateGpuHostBounds(); }
        private void MainScroll_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs e) { if (_isLiveTabActive) UpdateGpuHostBounds(); }

        private void UpdateGpuHostBounds()
        {
            if (!_isLiveTabActive || _gpuSurface == null || GpuHostBorder == null || GpuHostBorder.XamlRoot == null) return;
            try
            {
                double scale = GpuHostBorder.XamlRoot.RasterizationScale;
                var pt = GpuHostBorder.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, 0));
                int x = (int)Math.Round(pt.X * scale) + 1;
                int y = (int)Math.Round(pt.Y * scale) + 1;
                int w = (int)Math.Round(GpuHostBorder.ActualWidth * scale) - 2;
                int h = (int)Math.Round(GpuHostBorder.ActualHeight * scale) - 2;
                if (w > 10 && h > 10) _gpuSurface.SetBounds(x, y, w, h);
            }
            catch { }
        }

        private void CmbVizMode_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_initializing || _gpuSurface == null) return;
            _gpuSurface.Mode = CmbVizMode.SelectedIndex switch
            {
                1 => GpuViewMode.Contours,
                2 => GpuViewMode.Glow,
                _ => GpuViewMode.Grid
            };
        }

        private void RenderLiveTelemetry()
        {
            var f = _latestFrame;
            int th = (int)Math.Round(SlForceTh.Value);
            TxtLiveSummary.Text = L10n.T(
                $"按键={(f.ButtonDown ? "按下" : "抬起")} · 触点={f.TouchCount} · 总压力={f.SensorForce}",
                $"Button={(f.ButtonDown ? "Down" : "Up")} · Contacts={f.TouchCount} · Force={f.SensorForce}");
            PbLiveForce.Maximum = Math.Max(260, th + 100);
            PbLiveForce.Value = Math.Min(PbLiveForce.Maximum, f.SensorForce);
            TxtLiveForce.Text = L10n.T($"{f.SensorForce} / 阈值 {th}", $"{f.SensorForce} / Th {th}");

            if (f.TouchCount == 0)
            {
                TxtLiveFingers.Text = L10n.T(
                    "未检测到手指（将手指放在妙控板上，轻触 / 单击 / 用力重按可实时查看 3D 凹陷与重按冲击波）",
                    "No fingers detected (touch, click, or Force Click on your Magic Trackpad to view live 3D deformation and shockwaves)");
                return;
            }

            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < f.Fingers.Length; i++)
            {
                var c = f.Fingers[i];
                if (!c.Active) continue;
                string state = c.Pressure >= th
                    ? L10n.T("★ 重按蓄力!", "★ FORCE CLICK!")
                    : (f.ButtonDown ? L10n.T("物理单击", "Click") : L10n.T("轻触", "Touch"));
                sb.AppendLine(L10n.T(
                    $"手指 #{c.Id,-2} | 压力: {c.Pressure,3}/253 | 面积: {c.Width,3}×{c.Height,-3} | 坐标: ({c.X,4}, {c.Y,4}) | {state}",
                    $"Finger #{c.Id,-2} | Force: {c.Pressure,3}/253 | Area: {c.Width,3}×{c.Height,-3} | Pos: ({c.X,4}, {c.Y,4}) | {state}"));
            }
            TxtLiveFingers.Text = sb.ToString().TrimEnd();
        }

        private void SliderLabel_Changed(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_initializing) return;
            UpdateSliderLabels();
        }

        private const double HidUnitsPerMm = 7612.0 / 160.0;
        private static string FmtMm(double raw) => $"{raw / HidUnitsPerMm:0.1} mm ({(int)Math.Round(raw)})";
        private static string FmtPct(double raw, double maxRaw) => $"{(int)Math.Round(raw * 100.0 / maxRaw)}% ({(int)Math.Round(raw)})";

        private void UpdateSliderLabels()
        {
            if (LblStopPressure == null || LblPinchStep == null) return;
            LblStopPressure.Text = FmtPct(SlStopPressure.Value, 255.0);
            LblStopSize.Text = FmtPct(SlStopSize.Value, 255.0);
            LblForceTh.Text = FmtPct(SlForceTh.Value, 253.0);
            LblRelTh.Text = FmtPct(SlRelTh.Value, 253.0);
            LblHoldMs.Text = ((int)Math.Round(SlHoldMs.Value)) + " ms";
            LblMaxMove.Text = FmtMm(SlMaxMove.Value);
            LblCopyDelay.Text = ((int)Math.Round(SlCopyDelay.Value)) + " ms";
            LblTfTh.Text = FmtPct(SlTfTh.Value, 450.0);
            Lbl4fTh.Text = FmtPct(Sl4fTh.Value, 450.0);
            Lbl3Step.Text = FmtMm(Sl3Step.Value);
            Lbl3Rep.Text = FmtMm(Sl3Rep.Value);
            Lbl3Cd.Text = ((int)Math.Round(Sl3Cd.Value)) + " ms";
            Lbl4Step.Text = FmtMm(Sl4Step.Value);
            Lbl4Rep.Text = FmtMm(Sl4Rep.Value);
            Lbl4Cd.Text = ((int)Math.Round(Sl4Cd.Value)) + " ms";
            LblPinchStep.Text = FmtMm(SlPinchStep.Value);
        }

        private void StopToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_initializing || SlStopPressure == null || SlStopSize == null) return;
            SlStopPressure.IsEnabled = ChkStopPressure.IsChecked == true;
            SlStopSize.IsEnabled = ChkStopSize.IsChecked == true;
        }

        // Driver Presets
        private void PresetLight_Click(object s, RoutedEventArgs e) { _edDrvClick.Value = 0x040415; _edDrvRelease.Value = 0x010112; }
        private void PresetMed_Click(object s, RoutedEventArgs e) { _edDrvClick.Value = 0x060617; _edDrvRelease.Value = 0x020215; }
        private void PresetFirm_Click(object s, RoutedEventArgs e) { _edDrvClick.Value = 0x08081E; _edDrvRelease.Value = 0x020218; }
        private void PresetSwitch_Click(object s, RoutedEventArgs e) { _edDrvClick.Value = 0x10102D; _edDrvRelease.Value = 0x08081E; }
        private void PresetSilent_Click(object s, RoutedEventArgs e) { _edDrvClick.Value = 0x02020C; _edDrvRelease.Value = 0x010108; }

        private void BtnApplyDriver_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _drvUndoStack.Push(_drv.Clone());
                _drv.FeedbackClick = (int)_edDrvClick.Value;
                _drv.FeedbackRelease = (int)_edDrvRelease.Value;
                _drv.AllowNonAdminAccess = TsAllowNonAdmin.IsOn ? 1 : 0;
                _drv.PalmRejection = TsPalmRejection.IsOn ? 1 : 0;
                _drv.IgnoreNearFingers = TsIgnoreNear.IsOn ? 1 : 0;
                _drv.IgnoreButtonFinger = TsIgnoreBtnFinger.IsOn ? 1 : 0;
                _drv.ButtonDisabled = TsBtnDisabled.IsOn ? 1 : 0;
                _drv.InvertMovement = TsInvert.IsOn ? 1 : 0;
                _drv.StopPressure = ChkStopPressure.IsChecked == true ? (int)Math.Round(SlStopPressure.Value) : -1;
                _drv.StopSize = ChkStopSize.IsChecked == true ? (int)Math.Round(SlStopSize.Value) : -1;

                DriverRegistry.Save(_drv);
                DriverControl.ReloadDrivers(out string detail);
                UpdateUndoButtons();
                SetStatus(L10n.T("驱动设置已应用：", "Driver settings applied: ") + detail);
            }
            catch (Exception ex)
            {
                if (_drvUndoStack.Count > 0) _drvUndoStack.Pop();
                UpdateUndoButtons();
                SetStatus(L10n.T("驱动写入失败：", "Failed to save driver settings: ") + ex.Message);
            }
        }

        private bool HasUnsavedDriverChanges()
        {
            int curSp = ChkStopPressure.IsChecked == true ? (int)Math.Round(SlStopPressure.Value) : -1;
            int curSs = ChkStopSize.IsChecked == true ? (int)Math.Round(SlStopSize.Value) : -1;
            return (int)_edDrvClick.Value != _drv.FeedbackClick
                || (int)_edDrvRelease.Value != _drv.FeedbackRelease
                || (TsAllowNonAdmin.IsOn ? 1 : 0) != _drv.AllowNonAdminAccess
                || (TsPalmRejection.IsOn ? 1 : 0) != _drv.PalmRejection
                || (TsIgnoreNear.IsOn ? 1 : 0) != _drv.IgnoreNearFingers
                || (TsIgnoreBtnFinger.IsOn ? 1 : 0) != _drv.IgnoreButtonFinger
                || (TsBtnDisabled.IsOn ? 1 : 0) != _drv.ButtonDisabled
                || (TsInvert.IsOn ? 1 : 0) != _drv.InvertMovement
                || curSp != _drv.StopPressure
                || curSs != _drv.StopSize;
        }

        private void BtnUndoDriver_Click(object sender, RoutedEventArgs e)
        {
            if (HasUnsavedDriverChanges())
            {
                SyncDriverControlsFromModel();
                SetStatus(L10n.T("已撤销驱动页未保存的调整，恢复到当前生效设置", "Reverted unsaved driver changes"));
                return;
            }
            if (_drvUndoStack.Count == 0)
            {
                SetStatus(L10n.T("驱动页当前没有未保存的修改", "No unsaved driver changes"));
                return;
            }
            try
            {
                _drv = _drvUndoStack.Pop();
                SyncDriverControlsFromModel();
                DriverRegistry.Save(_drv);
                DriverControl.ReloadDrivers(out string detail);
                UpdateUndoButtons();
                SetStatus(L10n.T("已回退到上一次应用的驱动设置：", "Rolled back to previous driver settings: ") + detail);
            }
            catch (Exception ex)
            {
                SetStatus(L10n.T("撤销驱动失败：", "Undo failed: ") + ex.Message);
            }
        }

        private void BtnSaveConfig_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _cfgUndoStack.Push(_cfg.Clone());
                _cfg.ForceThreshold = (int)Math.Round(SlForceTh.Value);
                _cfg.ReleaseThreshold = (int)Math.Round(SlRelTh.Value);
                _cfg.HoldMs = (int)Math.Round(SlHoldMs.Value);
                _cfg.MaxMove = (int)Math.Round(SlMaxMove.Value);
                _cfg.HapticEnabled = TsHapticEnabled.IsOn;
                _cfg.HapticStrength = _edForceHaptic.Value;

                _cfg.SyncWithPeek = TsSyncPeek.IsOn;
                _cfg.ExitWhenPeekCloses = TsExitWithPeek.IsOn;
                _cfg.FileManagerProcesses = TxtFileManagers.Text;

                _cfg.BrowserForceClickEnabled = TsBrowserEn.IsOn;
                _cfg.BrowserForceAction = CmbBrowserAction.SelectedIndex == 1 ? "MiddleClick" : "CtrlClick";
                _cfg.BrowserProcesses = TxtBrowsers.Text;

                _cfg.ForceCopyPasteEnabled = TsCopyPasteEn.IsOn;
                _cfg.CopyCheckDelayMs = (int)Math.Round(SlCopyDelay.Value);
                _cfg.ThreeFingerForcePasteEnabled = TsTfPasteEn.IsOn;
                _cfg.ThreeFingerForceThreshold = (int)Math.Round(SlTfTh.Value);
                _cfg.FourFingerForceClipboardEnabled = Ts4fClipEn.IsOn;
                _cfg.FourFingerForceThreshold = (int)Math.Round(Sl4fTh.Value);

                _cfg.MultiFingerSwipeHaptic = TsMfSwipe.IsOn;
                _cfg.MultiFingerTapHaptic = TsMfTap.IsOn;
                _cfg.ThreeFingerSwipeStep = (int)Math.Round(Sl3Step.Value);
                _cfg.ThreeFingerRepeatStep = (int)Math.Round(Sl3Rep.Value);
                _cfg.ThreeFingerSwipeCooldownMs = (int)Math.Round(Sl3Cd.Value);
                _cfg.ThreeFingerHapticStrength = _ed3Haptic.Value;

                _cfg.FourFingerSwipeStep = (int)Math.Round(Sl4Step.Value);
                _cfg.FourFingerRepeatStep = (int)Math.Round(Sl4Rep.Value);
                _cfg.FourFingerSwipeCooldownMs = (int)Math.Round(Sl4Cd.Value);
                _cfg.FourFingerHapticStrength = _ed4Haptic.Value;

                _cfg.PinchZoomHaptic = TsPinch.IsOn;
                _cfg.PinchStep = (int)Math.Round(SlPinchStep.Value);

                _cfg.Save(_cfgPath);
                UpdateUndoButtons();
                SetStatus(L10n.T("扩展设置已保存到 config.json（后台 2 秒内自动热重载生效）", "Settings saved to config.json (daemon hot-reloads within 2s)"));
            }
            catch (Exception ex)
            {
                if (_cfgUndoStack.Count > 0) _cfgUndoStack.Pop();
                UpdateUndoButtons();
                SetStatus(L10n.T("保存 config.json 失败：", "Failed to save config.json: ") + ex.Message);
            }
        }

        private bool HasUnsavedConfigChanges()
        {
            string curAction = CmbBrowserAction.SelectedIndex == 1 ? "MiddleClick" : "CtrlClick";
            return (int)Math.Round(SlForceTh.Value) != _cfg.ForceThreshold
                || (int)Math.Round(SlRelTh.Value) != _cfg.ReleaseThreshold
                || (int)Math.Round(SlHoldMs.Value) != _cfg.HoldMs
                || (int)Math.Round(SlMaxMove.Value) != _cfg.MaxMove
                || TsHapticEnabled.IsOn != _cfg.HapticEnabled
                || _edForceHaptic.Value != _cfg.HapticStrength
                || TsSyncPeek.IsOn != _cfg.SyncWithPeek
                || TsExitWithPeek.IsOn != _cfg.ExitWhenPeekCloses
                || TxtFileManagers.Text != _cfg.FileManagerProcesses
                || TsBrowserEn.IsOn != _cfg.BrowserForceClickEnabled
                || !string.Equals(curAction, _cfg.BrowserForceAction, StringComparison.OrdinalIgnoreCase)
                || TxtBrowsers.Text != _cfg.BrowserProcesses
                || TsCopyPasteEn.IsOn != _cfg.ForceCopyPasteEnabled
                || (int)Math.Round(SlCopyDelay.Value) != _cfg.CopyCheckDelayMs
                || TsTfPasteEn.IsOn != _cfg.ThreeFingerForcePasteEnabled
                || (int)Math.Round(SlTfTh.Value) != _cfg.ThreeFingerForceThreshold
                || Ts4fClipEn.IsOn != _cfg.FourFingerForceClipboardEnabled
                || (int)Math.Round(Sl4fTh.Value) != _cfg.FourFingerForceThreshold
                || TsMfSwipe.IsOn != _cfg.MultiFingerSwipeHaptic
                || TsMfTap.IsOn != _cfg.MultiFingerTapHaptic
                || (int)Math.Round(Sl3Step.Value) != _cfg.ThreeFingerSwipeStep
                || (int)Math.Round(Sl3Rep.Value) != _cfg.ThreeFingerRepeatStep
                || (int)Math.Round(Sl3Cd.Value) != _cfg.ThreeFingerSwipeCooldownMs
                || _ed3Haptic.Value != _cfg.ThreeFingerHapticStrength
                || (int)Math.Round(Sl4Step.Value) != _cfg.FourFingerSwipeStep
                || (int)Math.Round(Sl4Rep.Value) != _cfg.FourFingerRepeatStep
                || (int)Math.Round(Sl4Cd.Value) != _cfg.FourFingerSwipeCooldownMs
                || _ed4Haptic.Value != _cfg.FourFingerHapticStrength
                || TsPinch.IsOn != _cfg.PinchZoomHaptic
                || (int)Math.Round(SlPinchStep.Value) != _cfg.PinchStep;
        }

        private void BtnUndoConfig_Click(object sender, RoutedEventArgs e)
        {
            if (HasUnsavedConfigChanges())
            {
                SyncDaemonControlsFromModel();
                SetStatus(L10n.T("已撤销未保存的调整，恢复到当前 config.json 设置", "Reverted unsaved changes to current config.json"));
                return;
            }
            if (_cfgUndoStack.Count == 0)
            {
                SetStatus(L10n.T("当前没有未保存的修改", "No unsaved changes"));
                return;
            }
            try
            {
                _cfg = _cfgUndoStack.Pop();
                SyncDaemonControlsFromModel();
                _cfg.Save(_cfgPath);
                UpdateUndoButtons();
                SetStatus(L10n.T("已回退到上一次保存的扩展设置（后台 2 秒内自动恢复）", "Rolled back to previous saved settings (hot-reloads within 2s)"));
            }
            catch (Exception ex)
            {
                SetStatus(L10n.T("撤销失败：", "Undo failed: ") + ex.Message);
            }
        }

        private void SyncDriverControlsFromModel()
        {
            _edDrvClick.Value = (uint)_drv.FeedbackClick;
            _edDrvRelease.Value = (uint)_drv.FeedbackRelease;
            TsAllowNonAdmin.IsOn = _drv.AllowNonAdminAccess != 0;
            TsPalmRejection.IsOn = _drv.PalmRejection != 0;
            TsIgnoreNear.IsOn = _drv.IgnoreNearFingers != 0;
            TsIgnoreBtnFinger.IsOn = _drv.IgnoreButtonFinger != 0;
            TsBtnDisabled.IsOn = _drv.ButtonDisabled != 0;
            TsInvert.IsOn = _drv.InvertMovement != 0;
            ChkStopPressure.IsChecked = _drv.StopPressure >= 0;
            SlStopPressure.Value = _drv.StopPressure >= 0 ? _drv.StopPressure : 100;
            SlStopPressure.IsEnabled = _drv.StopPressure >= 0;
            ChkStopSize.IsChecked = _drv.StopSize >= 0;
            SlStopSize.Value = _drv.StopSize >= 0 ? _drv.StopSize : 100;
            SlStopSize.IsEnabled = _drv.StopSize >= 0;
            UpdateSliderLabels();
        }

        private void SyncDaemonControlsFromModel()
        {
            SlForceTh.Value = _cfg.ForceThreshold;
            SlRelTh.Value = _cfg.ReleaseThreshold;
            SlHoldMs.Value = _cfg.HoldMs;
            SlMaxMove.Value = _cfg.MaxMove;
            TsHapticEnabled.IsOn = _cfg.HapticEnabled;
            _edForceHaptic.Value = _cfg.HapticStrength;

            TsSyncPeek.IsOn = _cfg.SyncWithPeek;
            TsExitWithPeek.IsOn = _cfg.ExitWhenPeekCloses;
            TxtFileManagers.Text = _cfg.FileManagerProcesses;

            TsBrowserEn.IsOn = _cfg.BrowserForceClickEnabled;
            CmbBrowserAction.SelectedIndex = string.Equals(_cfg.BrowserForceAction, "MiddleClick", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            TxtBrowsers.Text = _cfg.BrowserProcesses;

            TsCopyPasteEn.IsOn = _cfg.ForceCopyPasteEnabled;
            SlCopyDelay.Value = _cfg.CopyCheckDelayMs;
            TsTfPasteEn.IsOn = _cfg.ThreeFingerForcePasteEnabled;
            SlTfTh.Value = _cfg.ThreeFingerForceThreshold;
            Ts4fClipEn.IsOn = _cfg.FourFingerForceClipboardEnabled;
            Sl4fTh.Value = _cfg.FourFingerForceThreshold;

            TsMfSwipe.IsOn = _cfg.MultiFingerSwipeHaptic;
            TsMfTap.IsOn = _cfg.MultiFingerTapHaptic;
            Sl3Step.Value = _cfg.ThreeFingerSwipeStep;
            Sl3Rep.Value = _cfg.ThreeFingerRepeatStep;
            Sl3Cd.Value = _cfg.ThreeFingerSwipeCooldownMs;
            _ed3Haptic.Value = _cfg.ThreeFingerHapticStrength;

            Sl4Step.Value = _cfg.FourFingerSwipeStep;
            Sl4Rep.Value = _cfg.FourFingerRepeatStep;
            Sl4Cd.Value = _cfg.FourFingerSwipeCooldownMs;
            _ed4Haptic.Value = _cfg.FourFingerHapticStrength;

            TsPinch.IsOn = _cfg.PinchZoomHaptic;
            SlPinchStep.Value = _cfg.PinchStep;
            UpdateSliderLabels();
        }

        private void BtnLang_Click(object sender, RoutedEventArgs e)
        {
            L10n.IsChinese = !L10n.IsChinese;
            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            Title = L10n.T("Magic Trackpad 统一设置中心", "Magic Trackpad Settings Center");
            L10n.Apply(Content);
            BtnLang.Content = L10n.IsChinese ? "EN" : "中文";
            UpdateUndoButtons();
            RefreshStatus();
            RenderLiveTelemetry();
            SetStatus(L10n.T("就绪（保存扩展设置后后台 2 秒内热重载生效）", "Ready (saved settings hot-reload in the background within 2s)"));
        }

        private void UpdateUndoButtons()
        {
            BtnUndoDriver.IsEnabled = true;
            BtnUndoDriver.Content = _drvUndoStack.Count > 0
                ? L10n.T($"撤销修改 ({_drvUndoStack.Count})", $"Undo ({_drvUndoStack.Count})")
                : L10n.T("撤销未保存修改", "Undo Unsaved Changes");
            BtnUndoConfig.IsEnabled = true;
            BtnUndoConfig.Content = _cfgUndoStack.Count > 0
                ? L10n.T($"撤销修改 ({_cfgUndoStack.Count})", $"Undo ({_cfgUndoStack.Count})")
                : L10n.T("撤销未保存修改", "Undo Unsaved Changes");
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e) => RefreshStatus();

        private void RefreshStatus()
        {
            var (ok, text, pct) = DriverControl.ReadBatteryStatus();
            TxtBattery.Text = text;
            if (ok && pct >= 0)
            {
                PbBattery.Visibility = Visibility.Visible;
                PbBattery.Value = Math.Clamp(pct, 0, 100);
            }
            else
            {
                PbBattery.Visibility = Visibility.Collapsed;
            }

            var procs = Process.GetProcessesByName("TrackpadForcePeek");
            TxtServiceStatus.Text = procs.Length > 0
                ? L10n.T($"当前状态：运行中（PID = {procs[0].Id}）", $"Status: Running (PID = {procs[0].Id})")
                : L10n.T("当前状态：未运行", "Status: Stopped");
        }

        private void BtnStartDaemon_Click(object s, RoutedEventArgs e) { StartDaemon(); RefreshStatus(); }
        private void BtnStopDaemon_Click(object s, RoutedEventArgs e) { StopDaemon(); RefreshStatus(); }
        private void BtnRestartDaemon_Click(object s, RoutedEventArgs e) { StopDaemon(); StartDaemon(); RefreshStatus(); }

        private void StartDaemon()
        {
            if (File.Exists(_daemonExe) && Process.GetProcessesByName("TrackpadForcePeek").Length == 0)
                Process.Start(new ProcessStartInfo(_daemonExe) { UseShellExecute = true });
        }

        private void StopDaemon()
        {
            foreach (var p in Process.GetProcessesByName("TrackpadForcePeek"))
            {
                try { p.Kill(); p.WaitForExit(1000); } catch { }
            }
        }

        private void TsStartup_Toggled(object sender, RoutedEventArgs e)
        {
            if (_initializing) return;
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (k == null) return;
                if (TsStartup.IsOn) k.SetValue("TrackpadForcePeek", $"\"{_daemonExe}\"");
                else k.DeleteValue("TrackpadForcePeek", false);
                SetStatus(TsStartup.IsOn
                    ? L10n.T("已开启开机无感自启", "Auto-start at logon enabled")
                    : L10n.T("已关闭开机自启", "Auto-start at logon disabled"));
            }
            catch (Exception ex) { SetStatus(L10n.T("修改自启失败：", "Failed to update auto-start: ") + ex.Message); }
        }

        private bool IsStartupEnabled()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                return k?.GetValue("TrackpadForcePeek") != null;
            }
            catch { return false; }
        }

        private void BtnCalibrate_Click(object s, RoutedEventArgs e)
        {
            if (File.Exists(_daemonExe)) Process.Start(new ProcessStartInfo(_daemonExe, "--calibrate") { UseShellExecute = true });
        }

        private void BtnSwipeDebug_Click(object s, RoutedEventArgs e)
        {
            if (File.Exists(_daemonExe)) Process.Start(new ProcessStartInfo(_daemonExe, "--swipe-debug") { UseShellExecute = true });
        }

        private void BtnOpenFolder_Click(object s, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo("explorer.exe", _workDir) { UseShellExecute = true });
        }

        private void SetStatus(string msg) => TxtStatus.Text = $"{DateTime.Now:HH:mm:ss} · {msg}";
    }
}
