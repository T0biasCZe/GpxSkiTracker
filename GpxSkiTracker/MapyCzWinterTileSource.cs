using System;
using Microsoft.Phone.Maps.Controls;

namespace GpxSkiTracker
{
    public class MapyCzWinterTileSource : TileSource
    {
        private const string MapyApiKey = "N8x01sa6mhLBPpvTxi8BSbfHAuzdNq9LJWKIH8hKkow";

        public override Uri GetUri(int x, int y, int zoomLevel)
        {
            if (x < 0 || y < 0 || zoomLevel < 0)
            {
                return null;
            }

            var max = 1 << zoomLevel;
            if (x >= max || y >= max)
            {
                return null;
            }

            var url = string.Format(
                "http://api.mapy.com/v1/maptiles/winter/256/{0}/{1}/{2}?apikey={3}",
                zoomLevel,
                x,
                y,
                MapyApiKey);

            return new Uri(url, UriKind.Absolute);
        }
    }
}
