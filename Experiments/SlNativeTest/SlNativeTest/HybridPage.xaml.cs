using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Phone.Controls;

namespace SlNativeTest
{
    // Hybrid test: native DrawingSurface content provider + managed SharpDX 2.6.3 drawing + native Direct2D texture.
    public partial class HybridPage : PhoneApplicationPage
    {
        private ProbeHybrid.HybridHost _host;
        private HybridRenderer _renderer;
        private DispatcherTimer _timer;
        private string _lastStatus;

        public HybridPage()
        {
            InitializeComponent();
        }

        private void Surface_Loaded(object sender, RoutedEventArgs e)
        {
            if (_host != null)
            {
                return;
            }

            try
            {
                _renderer = new HybridRenderer();
                _host = new ProbeHybrid.HybridHost();

                var scale = Application.Current.Host.Content.ScaleFactor / 100.0;
                _host.RenderWidth = (int)Math.Floor(Surface.ActualWidth * scale + 0.5);
                _host.RenderHeight = (int)Math.Floor(Surface.ActualHeight * scale + 0.5);
                _host.Callback = new ProbeHybrid.FrameCallback(_renderer.OnFrame);
                Surface.SetContentProvider(_host.CreateContentProvider());

                _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                _timer.Tick += (s, a) => ShowStatus();
                _timer.Start();
                ShowStatus();
            }
            catch (Exception ex)
            {
                StatusText.Text = "Setup failed: " + ex.GetType().Name + ": " + ex.Message;
                Debug.WriteLine("[Hybrid] setup failed: " + ex);
            }
        }

        private void ShowStatus()
        {
            var status = _renderer.Status + "\n" + _host.Diagnostics();
            if (status != _lastStatus)
            {
                _lastStatus = status;
                StatusText.Text = status;
                Debug.WriteLine("[Hybrid] " + status.Replace("\n", " | "));
            }
        }
    }
}
