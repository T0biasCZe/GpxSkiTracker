using System;
using System.Linq;
using System.Windows.Navigation;

namespace GpxSkiTracker.Controls
{
    /// <summary>
    /// Switching between the pages of the bottom bar (domů, deník, střediska, nastavení). They are top-level places, so the back stack
    /// does not grow with every tap: it stays [Záznam] or [Záznam, the page]. <see cref="Go"/> navigates, <see cref="Tidy"/> is called by
    /// the opened top-level page and removes the page it came from.
    /// </summary>
    public static class TopLevelNavigation
    {
        private const string Home = "/RecordPage.xaml";

        public static void Go(NavigationService nav, NavItem target)
        {
            switch (target)
            {
                case NavItem.Home:
                    if (nav.BackStack.Any(e => IsHome(e.Source)))
                    {
                        Tidy(nav);
                        nav.GoBack();
                    }
                    else
                    {
                        nav.Navigate(new Uri(Home, UriKind.Relative));
                    }
                    break;
                case NavItem.Diary:
                    nav.Navigate(new Uri("/DiaryPage.xaml", UriKind.Relative));
                    break;
                case NavItem.Resorts:
                    nav.Navigate(new Uri("/ResortsPage.xaml", UriKind.Relative));
                    break;
                case NavItem.Settings:
                    nav.Navigate(new Uri("/SettingsPage.xaml", UriKind.Relative));
                    break;
            }
        }

        /// <summary>Removes the entries above the home page from the back stack (call from OnNavigatedTo of a top-level page).</summary>
        public static void Tidy(NavigationService nav)
        {
            if (!nav.BackStack.Any(e => IsHome(e.Source))) return;
            while (true)
            {
                var top = nav.BackStack.FirstOrDefault();
                if (top == null || IsHome(top.Source)) break;
                nav.RemoveBackEntry();
            }
        }

        private static bool IsHome(Uri source)
        {
            return source != null && source.OriginalString.StartsWith(Home, StringComparison.OrdinalIgnoreCase);
        }
    }
}
