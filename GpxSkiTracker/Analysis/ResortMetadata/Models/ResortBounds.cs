using System.Xml.Serialization;

namespace GpxSkiTracker.Analysis.ResortMetadata.Models
{
    public class ResortBounds
    {
        [XmlElement("topLeft")]
        public GeoPoint TopLeft { get; set; }

        [XmlElement("bottomRight")]
        public GeoPoint BottomRight { get; set; }
    }
}
