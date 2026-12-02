using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GpxSkiTracker.Controls
{
    /// <summary>
    /// A choice from a few short named options side by side, the chosen one in the accent colour (radio pattern, like <see cref="ModeSwitch"/>).
    /// Options are given as one string separated by "|", for example Options="50 Hz|25 Hz".
    /// </summary>
    public sealed class SegmentedChoice : UserControl
    {
        private readonly Grid _grid = new Grid();
        private readonly List<Button> _buttons = new List<Button>();
        private int _selected = -1;

        public SegmentedChoice()
        {
            Content = _grid;
        }

        /// <summary>Raised when the user picks another option (not when SelectedIndex is set from code).</summary>
        public event EventHandler SelectionChanged;

        public string Options
        {
            get { return string.Join("|", _buttons.Select(b => (string)b.Content).ToArray()); }
            set { Build((value ?? string.Empty).Split('|')); }
        }

        public int SelectedIndex
        {
            get { return _selected; }
            set { _selected = value; Paint(); }
        }

        /// <summary>Dims and disables one option (for instance an output rate the chosen input rate cannot give).</summary>
        public void SetOptionEnabled(int index, bool enabled)
        {
            if (index >= 0 && index < _buttons.Count) _buttons[index].IsEnabled = enabled;
        }

        private void Build(string[] options)
        {
            var res = Application.Current.Resources;
            _grid.Children.Clear();
            _grid.ColumnDefinitions.Clear();
            _buttons.Clear();
            for (var i = 0; i < options.Length; i++)
            {
                if (i > 0) _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var button = new Button
                {
                    Content = options[i],
                    Style = (Style)res["GstButton"],
                    MinHeight = 56, Height = 56, FontSize = 17,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(4, 0, 4, 0)
                };
                var index = i;
                button.Click += (s, e) =>
                {
                    if (_selected == index) return;
                    _selected = index;
                    Paint();
                    var handler = SelectionChanged;
                    if (handler != null) handler(this, EventArgs.Empty);
                };
                Grid.SetColumn(button, i * 2);
                _grid.Children.Add(button);
                _buttons.Add(button);
            }
            Paint();
        }

        private void Paint()
        {
            var res = Application.Current.Resources;
            for (var i = 0; i < _buttons.Count; i++)
            {
                _buttons[i].Background = (Brush)res[i == _selected ? "PhoneAccentBrush" : "GstButtonBrush"];
            }
        }
    }
}
