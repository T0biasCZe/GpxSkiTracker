using System.Collections.Generic;
using System.Xml.Serialization;

namespace GpxSkiTracker.Analysis.ResortMetadata.Models
{
    [XmlRoot("resort")]
    public class ResortDefinition
    {
        public ResortDefinition()
        {
            Lifts = new List<LiftDefinition>();
            Slopes = new List<SlopeDefinition>();
        }

        [XmlAttribute("id")]
        public string Id { get; set; }

        [XmlAttribute("name")]
        public string Name { get; set; }

        [XmlAttribute("country")]
        public string Country { get; set; }

        [XmlAttribute("image")]
        public string Image { get; set; }

        [XmlElement("bounds")]
        public ResortBounds Bounds { get; set; }

        [XmlElement("center")]
        public GeoPoint Center { get; set; }

        [XmlArray("lifts")]
        [XmlArrayItem("lift")]
        public List<LiftDefinition> Lifts { get; set; }

        [XmlArray("slopes")]
        [XmlArrayItem("slope")]
        public List<SlopeDefinition> Slopes { get; set; }
    }
}
