using System.Windows;
using System.Windows.Controls;

namespace GpxSkiTracker.Controls
{
    /// <summary>A small statistic: label above, big value with a small unit next to it. IsHero uses the large size.</summary>
    public partial class StatTile : UserControl
    {
        public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
            "Label", typeof(string), typeof(StatTile), new PropertyMetadata("", (d, e) => ((StatTile)d).LabelBlock.Text = (string)e.NewValue));

        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            "Value", typeof(string), typeof(StatTile), new PropertyMetadata("", (d, e) => ((StatTile)d).ValueBlock.Text = (string)e.NewValue));

        public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
            "Unit", typeof(string), typeof(StatTile), new PropertyMetadata("", (d, e) => ((StatTile)d).ApplyUnit((string)e.NewValue)));

        public static readonly DependencyProperty IsHeroProperty = DependencyProperty.Register(
            "IsHero", typeof(bool), typeof(StatTile), new PropertyMetadata(false, (d, e) => ((StatTile)d).ApplyHero((bool)e.NewValue)));

        public StatTile()
        {
            InitializeComponent();
            ApplyUnit("");
        }

        public string Label { get { return (string)GetValue(LabelProperty); } set { SetValue(LabelProperty, value); } }
        public string Value { get { return (string)GetValue(ValueProperty); } set { SetValue(ValueProperty, value); } }
        public string Unit { get { return (string)GetValue(UnitProperty); } set { SetValue(UnitProperty, value); } }
        public bool IsHero { get { return (bool)GetValue(IsHeroProperty); } set { SetValue(IsHeroProperty, value); } }

        private void ApplyUnit(string unit)
        {
            UnitBlock.Text = unit ?? "";
            UnitBlock.Visibility = string.IsNullOrEmpty(unit) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ApplyHero(bool hero)
        {
            ValueBlock.Style = (Style)Application.Current.Resources[hero ? "GstHeroText" : "GstValueText"];
        }
    }
}
