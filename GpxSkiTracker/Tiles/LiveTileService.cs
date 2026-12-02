using System;
using System.Diagnostics;
using System.Globalization;
using System.IO.IsolatedStorage;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Phone.Shell;

namespace GpxSkiTracker.Tiles
{
    /// <summary>
    /// Puts the tile on the Start screen (docs\ui\LIVE-TILE-PLAN.md): the front is drawn here (accent colour, big numbers, the Mii), the rest
    /// (title, badge, back side) is system text. UI thread only. An unchanged tile is not rewritten, a changed one at most once a minute
    /// unless the state changes (pause, mode, signal).
    /// </summary>
    public static class LiveTileService
    {
        private const int Size = 336;
        private const double BottomReserve = 58;     // the system draws the title there
        private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(30);
        private static readonly CultureInfo Cs = new CultureInfo("cs-CZ");

        private static string _lastKey;
        private static string _lastStructure;
        private static DateTime _lastUtc = DateTime.MinValue;
        private static bool _idleDone;
        private static BitmapImage _skiMii;
        private static BitmapImage _hikeMii;

        /// <summary>Shows the model on the tile. <paramref name="force"/> skips the one-minute limit (leaving the app, state changes).</summary>
        public static void Show(TileModel model, bool force)
        {
            try
            {
                if (model.State == TileState.Idle)
                {
                    ShowIdle();
                    return;
                }

                var now = DateTime.UtcNow;
                if (!force)
                {
                    if (model.Key == _lastKey) return;
                    if (model.StructureKey == _lastStructure && (now - _lastUtc) < MinInterval) return;
                }

                var tile = ShellTile.ActiveTiles.FirstOrDefault();
                if (tile == null) return;

                Uri image = null;
                try
                {
                    var bitmap = Render(model);
                    var path = Save(bitmap);
                    image = new Uri("isostore:/" + path, UriKind.Absolute);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("LiveTileService: drawing the front failed, system text only: " + ex.Message);
                }

                var data = new FlipTileData
                {
                    Title = model.Title,
                    Count = model.Count,
                    BackTitle = model.BackTitle,
                    BackContent = model.BackContent
                };
                if (image != null) data.BackgroundImage = image;
                try
                {
                    // the lock screen shows the text of the wide side first (then the medium one); one short line
                    data.WideBackContent = model.LockText;
                    tile.Update(data);
                }
                catch (Exception)
                {
                    data.WideBackContent = null;   // a tile without a wide size may refuse it
                    tile.Update(data);
                }

                _lastKey = model.Key;
                _lastStructure = model.StructureKey;
                _lastUtc = now;
                _idleDone = false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("LiveTileService.Show: " + ex.Message);
            }
        }

        /// <summary>Back to the default tile (nothing recorded). Done once per state, not on every call.</summary>
        public static void ShowIdle()
        {
            try
            {
                if (_idleDone) return;
                _idleDone = true;
                _lastKey = null;
                _lastStructure = null;
                _lastUtc = DateTime.MinValue;
                DeleteOldFiles(null);

                var tile = ShellTile.ActiveTiles.FirstOrDefault();
                if (tile == null) return;
                tile.Update(new FlipTileData
                {
                    Title = "GpxSkiTracker",
                    Count = 0,
                    BackgroundImage = new Uri("/Assets/Tiles/FlipCycleTileMedium.png", UriKind.Relative),
                    BackTitle = "",
                    BackContent = ""
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine("LiveTileService.ShowIdle: " + ex.Message);
            }
        }

        // ---- files ----

        private static string Save(WriteableBitmap bitmap)
        {
            using (var iso = IsolatedStorageFile.GetUserStoreForApplication())
            {
                if (!iso.DirectoryExists("Shared")) iso.CreateDirectory("Shared");
                if (!iso.DirectoryExists("Shared/ShellContent")) iso.CreateDirectory("Shared/ShellContent");
                var name = "LiveTile_" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + ".jpg";
                DeleteOldFiles(iso);
                using (var stream = iso.CreateFile("Shared/ShellContent/" + name))
                {
                    bitmap.SaveJpeg(stream, Size, Size, 0, 95);
                }

                return "Shared/ShellContent/" + name;
            }
        }

        private static void DeleteOldFiles(IsolatedStorageFile open)
        {
            try
            {
                if (open != null) { Delete(open); return; }
                using (var iso = IsolatedStorageFile.GetUserStoreForApplication()) Delete(iso);
            }
            catch { }
        }

        private static void Delete(IsolatedStorageFile iso)
        {
            foreach (var old in iso.GetFileNames("Shared/ShellContent/LiveTile_*"))
            {
                try { iso.DeleteFile("Shared/ShellContent/" + old); } catch { }
            }
        }

        // ---- drawing of the front ----

        private static BitmapImage LoadResource(string suffix)
        {
            var assembly = typeof(LiveTileService).Assembly;
            var name = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
            if (name == null) return null;
            using (var stream = assembly.GetManifestResourceStream(name))
            {
                if (stream == null) return null;
                var image = new BitmapImage();
                image.SetSource(stream);
                return image;
            }
        }

        private static TextBlock Text(string text, double size, double maxWidth, double opacity, bool semiBold)
        {
            var tb = new TextBlock
            {
                Text = text, FontSize = size, Foreground = new SolidColorBrush(Colors.White), Opacity = opacity,
                FontFamily = (FontFamily)Application.Current.Resources[semiBold ? "PhoneFontFamilySemiBold" : "PhoneFontFamilyNormal"],
                TextWrapping = TextWrapping.NoWrap
            };
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            while (tb.DesiredSize.Width > maxWidth && tb.FontSize > 22)
            {
                tb.FontSize -= 2;
                tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            }

            return tb;
        }

        private static WriteableBitmap Render(TileModel m)
        {
            var accent = (Color)Application.Current.Resources["PhoneAccentColor"];
            var canvas = new Canvas { Width = Size, Height = Size, Background = new SolidColorBrush(accent) };

            // the badge of the system sits in the top right corner; a picture on the right narrows the text
            var mainWidth = m.Art == TileArt.HikeMii ? 176.0 : Size - 14.0 - 76.0;
            var subWidth = m.Art == TileArt.HikeMii ? 150.0 : m.Art == TileArt.SkiMii ? (m.Profile == null ? 210.0 : 200.0) : Size - 28.0;
            var y = 4.0;
            var main = Text(m.Main, 52, mainWidth, 1.0, true);
            Canvas.SetLeft(main, 14); Canvas.SetTop(main, y); canvas.Children.Add(main);
            y += 68;
            if (!string.IsNullOrEmpty(m.Sub1))
            {
                var t = Text(m.Sub1, 32, subWidth, 0.95, false);
                Canvas.SetLeft(t, 14); Canvas.SetTop(t, y); canvas.Children.Add(t);
                y += 46;
            }
            if (m.Progress >= 0)
            {
                // the ride on the lift: a bar under the name
                const double barWidth = 150;
                var track = new Rectangle { Width = barWidth, Height = 16, Fill = new SolidColorBrush(Colors.White), Opacity = 0.3 };
                Canvas.SetLeft(track, 14); Canvas.SetTop(track, y + 2); canvas.Children.Add(track);
                var fill = new Rectangle { Width = Math.Max(4, barWidth * Math.Min(1, m.Progress)), Height = 16, Fill = new SolidColorBrush(Colors.White) };
                Canvas.SetLeft(fill, 14); Canvas.SetTop(fill, y + 2); canvas.Children.Add(fill);
                y += 26;
            }
            if (!string.IsNullOrEmpty(m.Sub2))
            {
                var t = Text(m.Sub2, 28, subWidth, 0.8, false);
                Canvas.SetLeft(t, 14); Canvas.SetTop(t, y); canvas.Children.Add(t);
            }

            var bottom = Size - BottomReserve;
            switch (m.Art)
            {
                case TileArt.SkiMii:
                    if (m.Profile != null)
                    {
                        // skialps: the profile of the day along the bottom, the skier smaller above it
                        AddImage(canvas, _skiMii ?? (_skiMii = LoadResource("mii_ski_tile.png")), 235, 84, 87, 140);
                        AddProfile(canvas, m.Profile, 14, 232, Size - 28, bottom - 232);
                    }
                    else
                    {
                        // cropped to the figure (Resources\mii_ski_tile.png) and big: its left and upper left part is empty, the text lies over it
                        AddImage(canvas, _skiMii ?? (_skiMii = LoadResource("mii_ski_tile.png")), 169, 8, 167, 270);
                    }
                    break;
                case TileArt.HikeMii:
                    AddImage(canvas, _hikeMii ?? (_hikeMii = LoadResource("mii_hike_tile.png")), 192, 52, 138, 222);
                    break;
                case TileArt.Pin:
                case TileArt.PinGray:
                    AddPin(canvas, accent, m.Art == TileArt.PinGray ? 0.45 : 1.0);
                    break;
                case TileArt.Pause:
                    AddPause(canvas);
                    break;
            }

            canvas.Measure(new Size(Size, Size));
            canvas.Arrange(new Rect(0, 0, Size, Size));
            var bitmap = new WriteableBitmap(Size, Size);
            bitmap.Render(canvas, null);
            bitmap.Invalidate();
            return bitmap;
        }

        private static void AddImage(Canvas canvas, BitmapImage source, double x, double y, double width, double height)
        {
            if (source == null) return;
            var image = new Image { Source = source, Width = width, Height = height, Stretch = Stretch.Uniform };
            Canvas.SetLeft(image, x); Canvas.SetTop(image, y);
            canvas.Children.Insert(0, image);   // under the text
        }

        /// <summary>The altitude of the day as a line with a light area under it; the last value (now) gets a dot.</summary>
        private static void AddProfile(Canvas canvas, double[] profile, double x, double y, double width, double height)
        {
            var area = new PointCollection();
            var line = new PointCollection();
            var step = width / (profile.Length - 1);
            area.Add(new Point(x, y + height));
            for (var i = 0; i < profile.Length; i++)
            {
                var p = new Point(x + i * step, y + 6 + (1 - Math.Max(0, Math.Min(1, profile[i]))) * (height - 12));
                area.Add(p);
                line.Add(p);
            }
            area.Add(new Point(x + width, y + height));
            canvas.Children.Add(new Polygon { Points = area, Fill = new SolidColorBrush(Colors.White), Opacity = 0.25 });
            canvas.Children.Add(new Polyline { Points = line, Stroke = new SolidColorBrush(Colors.White), StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round });
            var now = line[line.Count - 1];
            var dot = new Ellipse { Width = 14, Height = 14, Fill = new SolidColorBrush(Colors.White) };
            Canvas.SetLeft(dot, now.X - 7); Canvas.SetTop(dot, now.Y - 7);
            canvas.Children.Add(dot);
        }

        private static void AddPin(Canvas canvas, Color accent, double opacity)
        {
            var white = new SolidColorBrush(Colors.White);
            var head = new Ellipse { Width = 92, Height = 92, Fill = white, Opacity = opacity };
            Canvas.SetLeft(head, 214); Canvas.SetTop(head, 130); canvas.Children.Add(head);
            var tail = new Polygon
            {
                Fill = white, Opacity = opacity,
                Points = new PointCollection { new Point(226, 195), new Point(294, 195), new Point(260, 262) }
            };
            canvas.Children.Add(tail);
            var dot = new Ellipse { Width = 34, Height = 34, Fill = new SolidColorBrush(accent) };
            Canvas.SetLeft(dot, 243); Canvas.SetTop(dot, 159); canvas.Children.Add(dot);
        }

        private static void AddPause(Canvas canvas)
        {
            var white = new SolidColorBrush(Colors.White);
            var left = new Rectangle { Width = 26, Height = 92, Fill = white };
            Canvas.SetLeft(left, 214); Canvas.SetTop(left, 150); canvas.Children.Add(left);
            var right = new Rectangle { Width = 26, Height = 92, Fill = white };
            Canvas.SetLeft(right, 262); Canvas.SetTop(right, 150); canvas.Children.Add(right);
        }
    }
}
