using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GpxSkiTracker.Controls
{
    /// <summary>
    /// GPS signal as four bars plus a text with the accuracy in metres. The shape and the text carry the information,
    /// the colour is only a hint (colour must not be the only carrier, W81 p. 391).
    /// </summary>
    public partial class GpsSignalBars : UserControl
    {
        private static readonly CultureInfo Cs = new CultureInfo("cs-CZ");
        private readonly GpsSignalLevelTracker _tracker = new GpsSignalLevelTracker(3);
        private readonly Rectangle[] _bars;

        public GpsSignalBars()
        {
            InitializeComponent();
            _bars = new[] { Bar1, Bar2, Bar3, Bar4 };
            ShowNoPosition();
        }

        /// <summary>Feeds one fix; the bars change only after a few consistent reports.</summary>
        public void Update(double accuracyMeters)
        {
            var level = _tracker.Update(accuracyMeters);
            Paint(level);
            LabelBlock.Text = level == 0
                ? "hledám GPS"
                : string.Format(Cs, "GPS ±{0:0} m", accuracyMeters);
        }

        /// <summary>No position (location off or not available yet).</summary>
        public void ShowNoPosition()
        {
            _tracker.Reset();
            Paint(0);
            LabelBlock.Text = "hledám GPS";
        }

        private void Paint(int level)
        {
            var on = new SolidColorBrush(Colors.White);
            var off = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
            for (var i = 0; i < _bars.Length; i++) _bars[i].Fill = i < level ? on : off;
        }
    }
}
