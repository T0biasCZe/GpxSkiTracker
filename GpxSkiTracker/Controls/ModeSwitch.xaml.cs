using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GpxSkiTracker.Controls
{
    /// <summary>Choice between the two recording modes. Locked (disabled) while a recording is running.</summary>
    public partial class ModeSwitch : UserControl
    {
        public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
            "Mode", typeof(RecordingMode), typeof(ModeSwitch), new PropertyMetadata(RecordingMode.Ski, (d, e) => ((ModeSwitch)d).Paint()));

        public ModeSwitch()
        {
            InitializeComponent();
            Paint();
        }

        /// <summary>Raised when the user picks another mode.</summary>
        public event EventHandler ModeChanged;

        public RecordingMode Mode
        {
            get { return (RecordingMode)GetValue(ModeProperty); }
            set { SetValue(ModeProperty, value); }
        }

        private void Ski_Click(object sender, RoutedEventArgs e) { Pick(RecordingMode.Ski); }
        private void Logger_Click(object sender, RoutedEventArgs e) { Pick(RecordingMode.Logger); }

        private void Pick(RecordingMode mode)
        {
            if (Mode == mode) return;
            Mode = mode;
            var handler = ModeChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void Paint()
        {
            var accent = (Brush)Application.Current.Resources["PhoneAccentBrush"];
            var normal = (Brush)Application.Current.Resources["GstButtonBrush"];
            SkiButton.Background = Mode == RecordingMode.Ski ? accent : normal;
            LoggerButton.Background = Mode == RecordingMode.Logger ? accent : normal;
        }
    }
}
