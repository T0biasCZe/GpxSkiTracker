using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MapyCzWpClientRT.Terrain3D;
using MapyCzWpSilverlight;
using Windows.Web.Http;

namespace GpxSkiTracker.Slopes
{
    /// <summary>
    /// Friends from <see cref="SlopesBeacon"/> as markers on a map: a round avatar (or initials) with a coloured ring and the name under it.
    /// Ring: green = recording, grey = paused or ended; the whole marker is faded when the position is older than 10 minutes.
    /// The sprites are drawn with WriteableBitmap.Render on the UI thread and handed to the map's overlay model on its render thread.
    /// Tapping a marker gives <see cref="MarkerSet"/> as the pick source and the friend's index as PoiId (see <see cref="FriendAt"/>).
    /// </summary>
    public sealed class FriendsLayer
    {
        public const string MarkerSet = "friends";
        private const double SizeDip = 44;           // avatar circle
        private const double WidthDip = 96;          // room for the name

        private static readonly Dictionary<string, BitmapImage> _avatars = new Dictionary<string, BitmapImage>();
        private static readonly HashSet<string> _loading = new HashSet<string>();

        private readonly MapyMapControl _map;
        private readonly Dictionary<string, string> _spriteKeys = new Dictionary<string, string>();
        private List<FriendLocation> _shown = new List<FriendLocation>();

        public FriendsLayer(MapyMapControl map)
        {
            _map = map;
        }

        /// <summary>The friend behind a tapped marker (PoiId of the pick), or null.</summary>
        public FriendLocation FriendAt(long index)
        {
            return index >= 0 && index < _shown.Count ? _shown[(int)index] : null;
        }

        public void Clear()
        {
            _shown = new List<FriendLocation>();
            _map.PostToRenderThread(() => _map.Overlays.RemoveMarkers(MarkerSet));
        }

        /// <summary>Redraws the markers from the beacon's current list (UI thread).</summary>
        public void Update()
        {
            var now = DateTime.UtcNow;
            var friends = SlopesBeacon.Friends;
            var scale = 1.0;
            try { scale = Application.Current.Host.Content.ScaleFactor / 100.0; } catch { }

            var textures = new List<OverlayTexture>();
            var markers = new List<MapMarker>();
            for (var i = 0; i < friends.Count; i++)
            {
                var f = friends[i];
                BitmapImage avatar = null;
                if (!string.IsNullOrEmpty(f.AvatarUrl))
                {
                    if (!_avatars.TryGetValue(f.AvatarUrl, out avatar)) { avatar = null; LoadAvatar(f.AvatarUrl); }
                }

                var stale = f.IsStale(now);
                var key = f.Label + "|" + f.State + "|" + stale + "|" + (avatar != null);
                var textureId = "friend:" + f.Id;
                string oldKey;
                if (!_spriteKeys.TryGetValue(f.Id, out oldKey) || oldKey != key)
                {
                    var texture = Render(f, avatar, stale, scale);
                    if (texture == null) continue;
                    texture.Id = textureId;
                    textures.Add(texture);
                    _spriteKeys[f.Id] = key;
                }

                markers.Add(new MapMarker
                {
                    Texture = textureId,
                    Lat = f.Latitude,
                    Lon = f.Longitude,
                    LiftMeters = 2f,
                    Tappable = true,
                    Id = i,
                    Title = f.Label
                });
            }

            _shown = friends is List<FriendLocation> ? (List<FriendLocation>)friends : new List<FriendLocation>(friends);
            _map.PostToRenderThread(() =>
            {
                foreach (var t in textures) _map.Overlays.DefineTexture(t);
                _map.Overlays.SetMarkers(MarkerSet, markers);
            });
        }

        // ---- sprite ----

        private static OverlayTexture Render(FriendLocation f, BitmapImage avatar, bool stale, double scale)
        {
            try
            {
                var active = f.State == "recording" && !stale;
                var ring = active ? Color.FromArgb(255, 0x3C, 0xC8, 0x5A) : Color.FromArgb(255, 0x9A, 0x9A, 0x9A);

                var root = new Grid { Width = WidthDip, Height = SizeDip + 26 };
                var circle = new Ellipse
                {
                    Width = SizeDip, Height = SizeDip,
                    Stroke = new SolidColorBrush(ring), StrokeThickness = 3,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top
                };
                if (avatar != null)
                {
                    circle.Fill = new ImageBrush { ImageSource = avatar, Stretch = Stretch.UniformToFill };
                }
                else
                {
                    circle.Fill = new SolidColorBrush(Color.FromArgb(255, 0x2A, 0x6F, 0xD6));
                    root.Children.Add(circle);
                    circle = null;
                    root.Children.Add(new TextBlock
                    {
                        Text = Initials(f.Label),
                        FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Colors.White),
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, 10, 0, 0)
                    });
                }
                if (circle != null) root.Children.Add(circle);

                var label = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(220, 0x16, 0x1A, 0x20)),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 0, 5, 1),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                    Child = new TextBlock
                    {
                        Text = f.Label,
                        FontSize = 15, Foreground = new SolidColorBrush(Colors.White),
                        MaxWidth = WidthDip - 10, TextTrimming = TextTrimming.WordEllipsis
                    }
                };
                root.Children.Add(label);
                if (stale) root.Opacity = 0.55;

                var w = (int)Math.Ceiling(WidthDip * scale);
                var h = (int)Math.Ceiling((SizeDip + 26) * scale);
                root.Measure(new Size(WidthDip, SizeDip + 26));
                root.Arrange(new Rect(0, 0, WidthDip, SizeDip + 26));
                var bitmap = new WriteableBitmap(w, h);
                bitmap.Render(root, new ScaleTransform { ScaleX = scale, ScaleY = scale });
                bitmap.Invalidate();

                // WriteableBitmap is premultiplied ARGB; the overlay wants straight alpha
                var pixels = bitmap.Pixels;
                var argb = new int[pixels.Length];
                for (var i = 0; i < pixels.Length; i++)
                {
                    var p = pixels[i];
                    var a = (p >> 24) & 0xFF;
                    if (a == 0 || a == 255) { argb[i] = p; continue; }
                    var r = Math.Min(255, ((p >> 16) & 0xFF) * 255 / a);
                    var g = Math.Min(255, ((p >> 8) & 0xFF) * 255 / a);
                    var b = Math.Min(255, (p & 0xFF) * 255 / a);
                    argb[i] = (a << 24) | (r << 16) | (g << 8) | b;
                }

                return new OverlayTexture
                {
                    Width = w,
                    Height = h,
                    Argb = argb,
                    AnchorX = (float)(w / 2.0),
                    AnchorY = (float)(SizeDip / 2.0 * scale)      // the middle of the avatar sits on the position
                };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("FriendsLayer.Render: " + ex.Message);
                return null;
            }
        }

        private static string Initials(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            var parts = name.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var s = parts[0].Substring(0, 1);
            if (parts.Length > 1) s += parts[parts.Length - 1].Substring(0, 1);
            return s.ToUpperInvariant();
        }

        // ---- avatars ----

        /// <summary>Downloads an avatar once per run; <see cref="AvatarLoaded"/> tells the page to call <see cref="Update"/> again.</summary>
        private static async void LoadAvatar(string url)
        {
            if (_loading.Contains(url)) return;
            _loading.Add(url);
            try
            {
                Uri uri;
                if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return;
                using (var client = new HttpClient())
                {
                    var buffer = await client.GetBufferAsync(uri).AsTask(new System.Threading.CancellationTokenSource(20000).Token);
                    var bytes = new byte[buffer.Length];
                    using (var reader = Windows.Storage.Streams.DataReader.FromBuffer(buffer)) reader.ReadBytes(bytes);
                    var image = new BitmapImage { CreateOptions = BitmapCreateOptions.None };
                    image.SetSource(new MemoryStream(bytes));
                    _avatars[url] = image;
                }
                var handler = AvatarLoaded;
                if (handler != null) handler(null, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("FriendsLayer.LoadAvatar: " + ex.Message);
            }
        }

        /// <summary>An avatar finished downloading: call <see cref="Update"/> again.</summary>
        public static event EventHandler AvatarLoaded;
    }
}
