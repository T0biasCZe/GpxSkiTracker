using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GpxSkiTracker.Controls
{
    /// <summary>The places of the bottom navigation bar.</summary>
    public enum NavItem
    {
        Home,
        Diary,
        Resorts,
        Settings
    }

    /// <summary>
    /// Own bottom bar with the four top-level places (home, diary, resorts, settings); the selected one is drawn in the accent colour.
    /// The page decides what a click does.
    /// </summary>
    public partial class BottomNavBar : UserControl
    {
        public static readonly DependencyProperty SelectedProperty = DependencyProperty.Register(
            "Selected", typeof(NavItem), typeof(BottomNavBar), new PropertyMetadata(NavItem.Home, (d, e) => ((BottomNavBar)d).Paint()));

        public BottomNavBar()
        {
            InitializeComponent();
            Loaded += (s, e) => Paint();
        }

        /// <summary>Raised when the user taps an item (also the selected one).</summary>
        public event EventHandler<NavItemEventArgs> ItemClicked;

        public NavItem Selected
        {
            get { return (NavItem)GetValue(SelectedProperty); }
            set { SetValue(SelectedProperty, value); }
        }

        private void Home_Click(object sender, RoutedEventArgs e) { Raise(NavItem.Home); }
        private void Diary_Click(object sender, RoutedEventArgs e) { Raise(NavItem.Diary); }
        private void Resorts_Click(object sender, RoutedEventArgs e) { Raise(NavItem.Resorts); }
        private void Settings_Click(object sender, RoutedEventArgs e) { Raise(NavItem.Settings); }

        private void Raise(NavItem item)
        {
            var handler = ItemClicked;
            if (handler != null) handler(this, new NavItemEventArgs(item));
        }

        private void Paint()
        {
            var accent = (Brush)Application.Current.Resources["PhoneAccentBrush"];
            var normal = (Brush)Application.Current.Resources["GstSubtleBrush"];
            Color(HomeIcon, HomeText, Selected == NavItem.Home, accent, normal);
            Color(DiaryIcon, DiaryText, Selected == NavItem.Diary, accent, normal);
            Color(ResortsIcon, ResortsText, Selected == NavItem.Resorts, accent, normal);
            Color(SettingsIcon, SettingsText, Selected == NavItem.Settings, accent, normal);
        }

        private static void Color(Path icon, TextBlock text, bool selected, Brush accent, Brush normal)
        {
            icon.Stroke = selected ? accent : normal;
            text.Foreground = selected ? accent : normal;
        }
    }

    public sealed class NavItemEventArgs : EventArgs
    {
        public NavItemEventArgs(NavItem item) { Item = item; }
        public NavItem Item { get; private set; }
    }
}
