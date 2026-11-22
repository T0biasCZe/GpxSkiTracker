using System.Xml.Serialization;

namespace GpxSkiTracker.Analysis.ResortMetadata.Models
{
    public class StationDefinition
    {
        [XmlAttribute("name")]
        public string Name { get; set; }

        [XmlElement("point")]
        public GeoPoint Point { get; set; }
    }
}
