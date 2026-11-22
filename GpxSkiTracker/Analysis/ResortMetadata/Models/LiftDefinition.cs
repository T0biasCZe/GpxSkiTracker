using System.Collections.Generic;
using System.Xml.Serialization;

namespace GpxSkiTracker.Analysis.ResortMetadata.Models
{
    public class LiftDefinition
    {
        public LiftDefinition()
        {
            Polyline = new List<GeoPoint>();
        }

        [XmlAttribute("id")]
        public string Id { get; set; }

        [XmlAttribute("name")]
        public string Name { get; set; }

        [XmlAttribute("type")]
        public string LiftType { get; set; }

        [XmlAttribute("color")]
        public string Color { get; set; }

        [XmlElement("start")]
        public StationDefinition StartStation { get; set; }

        [XmlElement("end")]
        public StationDefinition EndStation { get; set; }

        [XmlArray("polyline")]
        [XmlArrayItem("point")]
        public List<GeoPoint> Polyline { get; set; }
    }
}
