using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using Microsoft.Phone.Controls;
using Microsoft.Phone.Shell;
using PhoneApp2.Resources;

using System.Xml.Linq; // Potřeba pro XDocument
using System.Windows.Resources;
using TobikSoft.WPControls; // Nahraď skutečným jmenným prostorem tvého projektu
using System.Diagnostics;

namespace PhoneApp2
{
    public partial class MainPage : PhoneApplicationPage
    {
        // Constructor
        public MainPage()
        {
            InitializeComponent();
            this.Loaded += (s, e) =>
            {
                Debug.WriteLine("THIS LOADED (OMG GEJMRE)");
                // 1. Nastavíme mapu na startovní pozici (Krupová)
                // Použijeme tvou převodní funkci, kterou jsme přidali dříve
                MyMapControl.CenterOnGps(48.9437506, 19.5902175, 13.0);

                // 2. Načteme body (které už mapu nepřecentrují)
                LoadTrackFromResources();
            };

            // Sample code to localize the ApplicationBar
            //BuildLocalizedApplicationBar();
        }

        // ... uvnitř třídy MainPage ...

        private void LoadTrackFromResources()
        {
            try
            {
                Uri assetUri = new Uri("Assets/track_2026-04-12_07_01_17.xml", UriKind.Relative);
                StreamResourceInfo resourceInfo = Application.GetResourceStream(assetUri);

                if (resourceInfo != null)
                {
                    XDocument doc = XDocument.Load(resourceInfo.Stream);

                    // 1. Definice barev (ARGB)
                    int redColor = unchecked((int)0xFFFF0000);    // Stoupání (Červená)
                    int blueColor = unchecked((int)0xFF0000FF);   // Klesání (Modrá)
                    int purpleColor = unchecked((int)0xFFA020F0); // Rovina (Fialová)

                    // Pomocná třída pro načtení syrových dat z XML
                    var rawSamples = doc.Descendants("GpsSample").Take(2000).Select(s => new
                    {
                        Lat = double.Parse(s.Element("Latitude").Value, System.Globalization.CultureInfo.InvariantCulture),
                        Lon = double.Parse(s.Element("Longitude").Value, System.Globalization.CultureInfo.InvariantCulture),
                        Alt = double.Parse(s.Element("Altitude").Value, System.Globalization.CultureInfo.InvariantCulture)
                    }).ToList();

                    List<GpsNode> points = new List<GpsNode>();
                    double lastAvgAltitude = double.NaN;

                    // 2. Groupování po 30 bodech
                    for (int i = 0; i < rawSamples.Count; i += 15)
                    {
                        // Vezmeme skupinu maximálně 30 bodů
                        var group = rawSamples.Skip(i).Take(15).ToList();
                        if (group.Count == 0) break;

                        // Spočítáme průměrnou výšku této skupiny
                        double currentAvgAltitude = group.Average(g => g.Alt);

                        // Určíme barvu porovnáním s předchozí skupinou
                        int groupColor;
                        if (double.IsNaN(lastAvgAltitude))
                        {
                            groupColor = purpleColor; // První skupina nemá s čím srovnávat
                        }
                        else
                        {
                            double diff = currentAvgAltitude - lastAvgAltitude;

                            if (Math.Abs(diff) <= 10.0)
                                groupColor = purpleColor; // Rozdíl do 5m včetně
                            else if (diff > 10.0)
                                groupColor = redColor;    // Stoupání
                            else
                                groupColor = blueColor;   // Klesání
                        }

                        // Přidáme všechny body z této skupiny do finálního seznamu s vypočítanou barvou
                        foreach (var sample in group)
                        {
                            points.Add(new GpsNode
                            {
                                Lat = sample.Lat,
                                Lon = sample.Lon,
                                ColorArgb = groupColor,
                                Importance = 1.0
                            });
                        }

                        // Uložíme si průměr pro další skupinu
                        lastAvgAltitude = currentAvgAltitude;
                    }

                    // 3. Odeslání do mapy
                    MyMapControl.SetTrackData(points);
                    Debug.WriteLine("Načteno a zpracováno " + points.Count + " bodů.");
                }
                else
                {
                    Debug.WriteLine("XML IS NULL ERROR");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Chyba při zpracování: " + ex.Message);
            }
        }

        // Sample code for building a localized ApplicationBar
        //private void BuildLocalizedApplicationBar()
        //{
        //    // Set the page's ApplicationBar to a new instance of ApplicationBar.
        //    ApplicationBar = new ApplicationBar();

        //    // Create a new button and set the text value to the localized string from AppResources.
        //    ApplicationBarIconButton appBarButton = new ApplicationBarIconButton(new Uri("/Assets/AppBar/appbar.add.rest.png", UriKind.Relative));
        //    appBarButton.Text = AppResources.AppBarButtonText;
        //    ApplicationBar.Buttons.Add(appBarButton);

        //    // Create a new menu item with the localized string from AppResources.
        //    ApplicationBarMenuItem appBarMenuItem = new ApplicationBarMenuItem(AppResources.AppBarMenuItemText);
        //    ApplicationBar.MenuItems.Add(appBarMenuItem);
        //}
    }
}