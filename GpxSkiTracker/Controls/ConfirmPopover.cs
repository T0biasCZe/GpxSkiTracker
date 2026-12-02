using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace GpxSkiTracker.Controls
{
    /// <summary>
    /// Confirmation of an action the user just started, shown right above the control that started it (Silverlight has no Flyout).
    /// It offers only the action itself (plus an optional second one); a tap outside or the Back key cancels
    /// (W81 guidelines p. 115, 117, 159). A real Popup, so it also appears over the 3D map surface.
    /// </summary>
    public sealed class ConfirmPopover
    {
        private readonly Popup _popup = new Popup();
        private readonly Grid _root = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x01, 0, 0, 0)) };
        private readonly Border _card = new Border();
        private readonly TextBlock _message = new TextBlock();
        private readonly Button _confirm = new Button();
        private readonly Button _second = new Button();
        private Action _onConfirm;
        private Action _onSecond;

        public ConfirmPopover()
        {
            var res = Application.Current.Resources;
            _card.Background = (Brush)res["GstSurfaceBrush"];
            _card.BorderBrush = (Brush)res["GstTextBrush"];
            _card.BorderThickness = new Thickness(1);
            _card.Padding = new Thickness(12);
            _card.Width = 400;
            _card.VerticalAlignment = VerticalAlignment.Top;
            _card.HorizontalAlignment = HorizontalAlignment.Center;

            _message.Style = (Style)res["GstBodyText"];
            _message.Margin = new Thickness(0, 0, 0, 10);

            _confirm.Style = (Style)res["GstButton"];
            _confirm.Background = (Brush)res["PhoneAccentBrush"];
            _confirm.Height = (double)res["GstActionHeight"];
            _confirm.Click += (s, e) => Finish(_onConfirm);

            _second.Style = (Style)res["GstButton"];
            _second.Height = (double)res["GstTouchMin"];
            _second.Margin = new Thickness(0, 12, 0, 0);
            _second.Click += (s, e) => Finish(_onSecond);

            var stack = new StackPanel();
            stack.Children.Add(_message);
            stack.Children.Add(_confirm);
            stack.Children.Add(_second);
            _card.Child = stack;
            _root.Children.Add(_card);
            _popup.Child = _root;

            _root.MouseLeftButtonUp += (s, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, _root)) Close();   // a tap outside the card cancels
            };
        }

        public bool IsOpen { get { return _popup.IsOpen; } }

        /// <summary>Shows the popover above <paramref name="anchor"/>. <paramref name="page"/> is the page root the popup is sized to.</summary>
        public void Show(FrameworkElement page, FrameworkElement anchor, string message, string confirmText, Action onConfirm,
            string secondText = null, Action onSecond = null)
        {
            _onConfirm = onConfirm;
            _onSecond = onSecond;
            _message.Text = message;
            _confirm.Content = confirmText;
            _second.Content = secondText;
            _second.Visibility = string.IsNullOrEmpty(secondText) ? Visibility.Collapsed : Visibility.Visible;

            _root.Width = page.ActualWidth;
            _root.Height = page.ActualHeight;
            _card.Measure(new Size(_card.Width, double.PositiveInfinity));
            var anchorTop = anchor.TransformToVisual(page).Transform(new Point(0, 0)).Y;
            var top = Math.Max(24, anchorTop - _card.DesiredSize.Height - 12);
            _card.Margin = new Thickness(0, top, 0, 0);
            _popup.IsOpen = true;
        }

        public void Close()
        {
            _popup.IsOpen = false;
        }

        private void Finish(Action action)
        {
            Close();
            if (action != null) action();
        }
    }
}
