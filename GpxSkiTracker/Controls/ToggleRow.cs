using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GpxSkiTracker.Controls
{
    /// <summary>
    /// A whole row you tap to switch a setting on or off: title and hint on the left, the state written out on the right
    /// ("zapnuto" / "vypnuto", accent colour when on). Replaces the Toolkit ToggleSwitch; the row is at least 74 DIP high.
    /// </summary>
    public sealed class ToggleRow : UserControl
    {
        private readonly Border _root = new Border();
        private readonly TextBlock _title = new TextBlock();
        private readonly TextBlock _hint = new TextBlock();
        private readonly TextBlock _state = new TextBlock();
        private bool _isOn;

        public ToggleRow()
        {
            var res = Application.Current.Resources;
            _root.Background = (Brush)res["GstSurfaceBrush"];
            _root.MinHeight = (double)res["GstTouchMin"];
            _root.Padding = new Thickness(16, 8, 16, 8);

            _title.FontSize = 19;
            _title.Foreground = (Brush)res["GstTextBrush"];
            _title.TextWrapping = TextWrapping.Wrap;
            _hint.FontSize = 14;
            _hint.Foreground = (Brush)res["GstSubtleBrush"];
            _hint.TextWrapping = TextWrapping.Wrap;
            _hint.Visibility = Visibility.Collapsed;
            _state.FontFamily = (FontFamily)res["PhoneFontFamilySemiBold"];
            _state.FontSize = 16;
            _state.VerticalAlignment = VerticalAlignment.Center;
            _state.Margin = new Thickness(12, 0, 0, 0);

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(_title);
            texts.Children.Add(_hint);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_state, 1);
            grid.Children.Add(texts);
            grid.Children.Add(_state);
            _root.Child = grid;
            Content = _root;
            Paint();

            _root.MouseLeftButtonUp += (s, e) =>
            {
                if (!IsEnabled) return;
                IsOn = !IsOn;
                var handler = Toggled;
                if (handler != null) handler(this, EventArgs.Empty);
            };
            IsEnabledChanged += (s, e) => Opacity = IsEnabled ? 1 : 0.4;
        }

        /// <summary>Raised when the user switches the row (not when IsOn is set from code).</summary>
        public event EventHandler Toggled;

        public string Title { get { return _title.Text; } set { _title.Text = value; } }

        public string Hint
        {
            get { return _hint.Text; }
            set { _hint.Text = value; _hint.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible; }
        }

        public bool IsOn
        {
            get { return _isOn; }
            set { _isOn = value; Paint(); }
        }

        private void Paint()
        {
            var res = Application.Current.Resources;
            _state.Text = _isOn ? "zapnuto" : "vypnuto";
            _state.Foreground = _isOn ? (Brush)res["PhoneAccentBrush"] : (Brush)res["GstSubtleBrush"];
        }
    }
}
