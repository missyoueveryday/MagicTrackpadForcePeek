using System;
using System.IO;
using Microsoft.UI.Xaml;

namespace TrackpadSettingsWinUI
{
    public partial class App : Application
    {
        private Window? _window;

        public App()
        {
            InitializeComponent();
            UnhandledException += (s, e) =>
            {
                try { File.WriteAllText(@"c:\1\TrackpadForcePeek\winui_crash.log", e.Message + "\r\n" + e.Exception); } catch { }
            };
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            try
            {
                _window = new MainWindow();
                _window.Activate();
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(@"c:\1\TrackpadForcePeek\winui_crash.log", ex.ToString()); } catch { }
                throw;
            }
        }
    }
}
