using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GpxSkiTracker.Controls
{
    /// <summary>
    /// A button that must be held (about one second) before it fires. Releasing earlier raises HoldCancelled.
    /// Used for Finish: hold first, then a popover asks once more.
    /// </summary>
    public partial class HoldToConfirmButton : UserControl
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
            "Text", typeof(string), typeof(HoldToConfirmButton), new PropertyMetadata("", (d, e) => ((HoldToConfirmButton)d).TextBlock.Text = (string)e.NewValue));

        public static readonly DependencyProperty FillBrushProperty = DependencyProperty.Register(
            "FillBrush", typeof(Brush), typeof(HoldToConfirmButton), new PropertyMetadata(null, (d, e) =>
            {
                var b = (HoldToConfirmButton)d;
                if (e.NewValue != null) b.Fill.Fill = (Brush)e.NewValue;
            }));

        public static readonly DependencyProperty RestBrushProperty = DependencyProperty.Register(
            "RestBrush", typeof(Brush), typeof(HoldToConfirmButton), new PropertyMetadata(null, (d, e) =>
            {
                var b = (HoldToConfirmButton)d;
                if (e.NewValue != null) b.Root.Background = (Brush)e.NewValue;
            }));

        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        private DateTime _start;
        private bool _holding;

        public HoldToConfirmButton()
        {
            InitializeComponent();
            HoldMilliseconds = 2000;
            _timer.Tick += Timer_Tick;
        }

        public string Text { get { return (string)GetValue(TextProperty); } set { SetValue(TextProperty, value); } }

        /// <summary>Colour of the fill that grows while holding (default: accent).</summary>
        public Brush FillBrush { get { return (Brush)GetValue(FillBrushProperty); } set { SetValue(FillBrushProperty, value); } }

        /// <summary>Colour of the button at rest (default: dark grey).</summary>
        public Brush RestBrush { get { return (Brush)GetValue(RestBrushProperty); } set { SetValue(RestBrushProperty, value); } }

        /// <summary>How long the finger has to stay down.</summary>
        public int HoldMilliseconds { get; set; }

        /// <summary>The hold lasted long enough.</summary>
        public event EventHandler HoldCompleted;

        /// <summary>The finger was lifted too early (a plain tap).</summary>
        public event EventHandler HoldCancelled;

        private void Root_Down(object sender, MouseButtonEventArgs e)
        {
            if (!IsEnabled) return;
            _holding = true;
            _start = DateTime.UtcNow;
            Root.CaptureMouse();
            _timer.Start();
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            var progress = (DateTime.UtcNow - _start).TotalMilliseconds / Math.Max(1, HoldMilliseconds);
            FillScale.ScaleX = Math.Min(1, progress);
            if (progress >= 1 && _holding)
            {
                End();
                var handler = HoldCompleted;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private void Root_Up(object sender, MouseButtonEventArgs e)
        {
            if (!_holding) return;
            End();
            var handler = HoldCancelled;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void Root_Lost(object sender, MouseEventArgs e)
        {
            if (_holding) End();
        }

        private void End()
        {
            _holding = false;
            _timer.Stop();
            FillScale.ScaleX = 0;
            Root.ReleaseMouseCapture();
        }
    }
}
