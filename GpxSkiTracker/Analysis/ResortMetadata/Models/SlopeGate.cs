using System.Xml.Serialization;

namespace GpxSkiTracker.Analysis.ResortMetadata.Models
{
    public class SlopeGate
    {
        [XmlAttribute("name")]
        public string Name { get; set; }

        [XmlAttribute("direction")]
        public string Direction { get; set; }

        [XmlElement("a")]
        public GeoPoint PointA { get; set; }

        [XmlElement("b")]
        public GeoPoint PointB { get; set; }
    }
}
