using System;
using System.Collections.Generic;
using System.IO.IsolatedStorage;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GpxSkiTracker.Controls {
    public class ImageComboBoxItem {
        public object Value { get; set; }
        public string Text { get; set; }
        public string ImageLocalPath { get; set; }
    }

    public partial class ImageComboBox : UserControl {
        private List<ImageComboBoxItem> _items = new List<ImageComboBoxItem>();

        public static readonly DependencyProperty PlaceholderTextProperty = DependencyProperty.Register(
            "PlaceholderText",
            typeof(string),
            typeof(ImageComboBox),
            new PropertyMetadata("Vyber", OnVisualPropertyChanged));

        public static readonly DependencyProperty ItemFontSizeProperty = DependencyProperty.Register(
            "ItemFontSize",
            typeof(double),
            typeof(ImageComboBox),
            new PropertyMetadata(24d, OnVisualPropertyChanged));

        public static readonly DependencyProperty DropDownHeightProperty = DependencyProperty.Register(
            "DropDownHeight",
            typeof(double),
            typeof(ImageComboBox),
            new PropertyMetadata(170d, OnDropDownHeightChanged));

        public event EventHandler SelectionChanged;

        public string PlaceholderText {
            get { return (string)GetValue(PlaceholderTextProperty); }
            set { SetValue(PlaceholderTextProperty, value); }
        }

        public double ItemFontSize {
            get { return (double)GetValue(ItemFontSizeProperty); }
            set { SetValue(ItemFontSizeProperty, value); }
        }

        public double DropDownHeight {
            get { return (double)GetValue(DropDownHeightProperty); }
            set { SetValue(DropDownHeightProperty, value); }
        }

        public ImageComboBoxItem SelectedItem { get; private set; }
        public object SelectedValue {
            get { return SelectedItem != null ? SelectedItem.Value : null; }
        }

        // ---- additions for the Záznam page (the rest of this file is the control as it is in LocalSend) ----

        private System.Windows.Controls.Primitives.Popup _popup;
        private Grid _overlay;
        private Border _card;

        /// <summary>Opens the list in a popup above the control instead of inside it (the control sits at the bottom of the screen).</summary>
        public bool UsePopup { get; set; }

        public bool IsOpen {
            get { return OptionsScrollViewer.Visibility == Visibility.Visible; }
        }

        /// <summary>Selects the item with this value without raising SelectionChanged.</summary>
        public void Select(object value) {
            var found = _items.FirstOrDefault(i => Equals(i.Value, value));
            if (found == null)
                return;
            SelectedItem = found;
            UpdateSelectedRow();
        }

        public void Close() {
            CloseOptions();
        }

        private void ToggleOptions() {
            if (IsOpen) {
                CloseOptions();
                return;
            }

            if (!UsePopup) {
                OptionsScrollViewer.Visibility = Visibility.Visible;
                return;
            }

            FrameworkElement page = null;
            DependencyObject node = this;
            while (node != null) {
                node = VisualTreeHelper.GetParent(node);
                if (node is Microsoft.Phone.Controls.PhoneApplicationPage) {
                    page = (FrameworkElement)node;
                    break;
                }
            }
            if (page == null)
                page = Application.Current.RootVisual as FrameworkElement;
            var host = Content as Panel;
            if (page == null || host == null)
                return;

            if (_popup == null) {
                _overlay = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x01, 0, 0, 0)) };
                _card = new Border {
                    BorderBrush = (Brush)Application.Current.Resources["PhoneAccentBrush"],
                    BorderThickness = new Thickness(1),
                    Background = (Brush)Application.Current.Resources["GstSurfaceBrush"],
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top
                };
                _overlay.Children.Add(_card);
                _popup = new System.Windows.Controls.Primitives.Popup { Child = _overlay };
                _overlay.MouseLeftButtonUp += (s, e) => {
                    if (ReferenceEquals(e.OriginalSource, _overlay))
                        CloseOptions();
                };
            }

            var origin = TransformToVisual(page).Transform(new Point(0, 0));
            var wanted = _items.Count * 78 + 12;
            var height = Math.Min(wanted, Math.Max(160, origin.Y - 32));
            host.Children.Remove(OptionsScrollViewer);
            OptionsScrollViewer.Height = height;
            OptionsScrollViewer.Visibility = Visibility.Visible;
            _card.Child = OptionsScrollViewer;
            _card.Width = Math.Max(ActualWidth, 300);
            _overlay.Width = page.ActualWidth;
            _overlay.Height = page.ActualHeight;
            _card.Margin = new Thickness(origin.X, origin.Y - height - 10, 0, 0);
            _popup.IsOpen = true;
        }

        private void CloseOptions() {
            if (_popup != null && _popup.IsOpen) {
                _popup.IsOpen = false;
                _card.Child = null;
                var host = Content as Panel;
                if (host != null && !host.Children.Contains(OptionsScrollViewer))
                    host.Children.Add(OptionsScrollViewer);
                OptionsScrollViewer.Height = DropDownHeight;
            }
            OptionsScrollViewer.Visibility = Visibility.Collapsed;
        }

        public ImageComboBox() {
            InitializeComponent();
            SelectedText.Foreground = (Brush)Application.Current.Resources["GstTextBrush"];
            SelectedRowPanel.MouseLeftButtonUp += SelectedRowPanel_MouseLeftButtonUp;
            OptionsScrollViewer.Height = DropDownHeight;
            UpdateSelectedRow();
        }

        private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
            var control = d as ImageComboBox;
            if (control == null)
                return;

            control.BuildOptions();
            control.UpdateSelectedRow();
        }

        private static void OnDropDownHeightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
            var control = d as ImageComboBox;
            if (control == null)
                return;

            var newHeight = e.NewValue is double ? (double)e.NewValue : 170d;
            control.OptionsScrollViewer.Height = newHeight;
        }

        public void SetItems(IEnumerable<ImageComboBoxItem> items, int selectedIndex) {
            _items = items != null ? items.ToList() : new List<ImageComboBoxItem>();
            BuildOptions();

            if (_items.Count == 0) {
                SelectedItem = null;
            } else {
                if (selectedIndex < 0 || selectedIndex >= _items.Count)
                    selectedIndex = 0;
                SelectedItem = _items[selectedIndex];
            }

            UpdateSelectedRow();
            CloseOptions();
        }

        private void SelectedRowPanel_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
            ToggleOptions();
            e.Handled = true;
        }

        private void OptionRow_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
            var row = sender as StackPanel;
            var item = row != null ? row.Tag as ImageComboBoxItem : null;
            if (item == null)
                return;

            SelectedItem = item;
            UpdateSelectedRow();
            CloseOptions();

            var handler = SelectionChanged;
            if (handler != null)
                handler(this, EventArgs.Empty);

            e.Handled = true;
        }

        private void BuildOptions() {
            OptionsPanel.Children.Clear();
            foreach (var item in _items) {
                var row = CreateRow(item, ItemFontSize);
                row.Tag = item;
                row.MouseLeftButtonUp += OptionRow_MouseLeftButtonUp;
                OptionsPanel.Children.Add(row);
            }
        }

        private StackPanel CreateRow(ImageComboBoxItem item, double fontSize) {
            var panel = new StackPanel { Margin = new Thickness(8, 6, 8, 6) };
            panel.Orientation = System.Windows.Controls.Orientation.Horizontal;
            panel.Background = new SolidColorBrush(Colors.Transparent);

            if (!string.IsNullOrWhiteSpace(item.ImageLocalPath)) {
                var image = new Image { Width = 64, Height = 64, Margin = new Thickness(0, 0, 2, 0) };
                SetImageSource(image, item.ImageLocalPath, 64);
                panel.Children.Add(image);
            }

            panel.Children.Add(new TextBlock {
                Text = item.Text,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)Application.Current.Resources["GstTextBrush"],
                FontSize = fontSize
            });

            return panel;
        }

        private void UpdateSelectedRow() {
            if (SelectedItem == null) {
                SelectedText.Text = PlaceholderText;
                SelectedImage.Source = null;
                return;
            }

            SelectedText.Text = SelectedItem.Text;
            SetImageSource(SelectedImage, SelectedItem.ImageLocalPath, 64);
        }

        private static void SetImageSource(Image image, string localPath, int decodePixelWidth) {
            var bitmap = LoadBitmapFromIsolatedStorage(localPath, decodePixelWidth);
            if (bitmap != null) {
                image.Source = bitmap;
                return;
            }

            var resourceBitmap = LoadBitmapFromResource(localPath, decodePixelWidth);
            if (resourceBitmap != null) {
                image.Source = resourceBitmap;
                return;
            }

            image.Source = null;
        }

        private static BitmapImage LoadBitmapFromResource(string localPathInput, int decodePixelWidth) {
            if (string.IsNullOrWhiteSpace(localPathInput))
                return null;

            var normalizedPath = localPathInput.Trim().Replace('\\', '/');
            if (normalizedPath.StartsWith("isostore:/", StringComparison.OrdinalIgnoreCase))
                return null;

            try {
                // Try direct relative resource first (e.g. "Assets/..")
                var resource = Application.GetResourceStream(new Uri(normalizedPath, UriKind.Relative));
                if (resource != null) {
                    using (var stream = resource.Stream) {
                        var bitmap = new BitmapImage();
                        bitmap.DecodePixelWidth = decodePixelWidth;
                        bitmap.SetSource(stream);
                        return bitmap;
                    }
                }

                // Try assembly-prefixed resource (pack URI used in XAML)
                string assemblyPrefixed = normalizedPath;
                if (!assemblyPrefixed.StartsWith("/", StringComparison.Ordinal))
                    assemblyPrefixed = "/GpxSkiTracker;component/" + normalizedPath;
                else if (!assemblyPrefixed.StartsWith("/GpxSkiTracker;component/", StringComparison.OrdinalIgnoreCase))
                    assemblyPrefixed = "/GpxSkiTracker;component" + (assemblyPrefixed.StartsWith("/") ? "" : "/") + normalizedPath;

                try {
                    var res2 = Application.GetResourceStream(new Uri(assemblyPrefixed, UriKind.Relative));
                    if (res2 != null) {
                        using (var stream = res2.Stream) {
                            var bitmap = new BitmapImage();
                            bitmap.DecodePixelWidth = decodePixelWidth;
                            bitmap.SetSource(stream);
                            return bitmap;
                        }
                    }
                }
                catch { }

                // Last resort: create BitmapImage from pack URI
                try {
                    var bitmap = new BitmapImage(new Uri(assemblyPrefixed, UriKind.Relative));
                    bitmap.DecodePixelWidth = decodePixelWidth;
                    return bitmap;
                }
                catch { }
            } catch {
                return null;
            }
            return null;
        }

        private static BitmapImage LoadBitmapFromIsolatedStorage(string localPathInput, int decodePixelWidth) {
            if (string.IsNullOrWhiteSpace(localPathInput))
                return null;

            var localPath = NormalizeIsolatedStoragePath(localPathInput);
            if (string.IsNullOrWhiteSpace(localPath))
                return null;

            try {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication()) {
                    if (!store.FileExists(localPath))
                        return null;

                    using (var stream = new IsolatedStorageFileStream(localPath, System.IO.FileMode.Open, System.IO.FileAccess.Read, store)) {
                        var bitmap = new BitmapImage();
                        bitmap.DecodePixelWidth = decodePixelWidth;
                        bitmap.SetSource(stream);
                        return bitmap;
                    }
                }
            } catch {
                return null;
            }
        }

        private static string NormalizeIsolatedStoragePath(string localPath) {
            var normalized = localPath.Trim();
            if (normalized.StartsWith("isostore:/", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring("isostore:/".Length);
            if (normalized.StartsWith("/", StringComparison.Ordinal))
                normalized = normalized.Substring(1);
            return normalized.Replace('\\', '/');
        }
    }
}
