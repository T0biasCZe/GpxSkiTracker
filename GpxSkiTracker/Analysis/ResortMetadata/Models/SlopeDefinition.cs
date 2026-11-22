using System.Collections.Generic;
using System.Xml.Serialization;

namespace GpxSkiTracker.Analysis.ResortMetadata.Models
{
    public class SlopeDefinition
    {
        public SlopeDefinition()
        {
            Polygon = new List<GeoPoint>();
            Gates = new List<SlopeGate>();
        }

        [XmlAttribute("id")]
        public string Id { get; set; }

        [XmlAttribute("name")]
        public string Name { get; set; }

        [XmlAttribute("difficulty")]
        public string Difficulty { get; set; }

        [XmlAttribute("detection")]
        public SlopeDetectionMode DetectionMode { get; set; }

        [XmlAttribute("minPointsInside")]
        public int MinPointsInsidePolygon { get; set; }

        [XmlAttribute("minDistanceInside")]
        public double MinDistanceInside { get; set; }

        [XmlArray("polygon")]
        [XmlArrayItem("point")]
        public List<GeoPoint> Polygon { get; set; }

        [XmlArray("gates")]
        [XmlArrayItem("gate")]
        public List<SlopeGate> Gates { get; set; }
    }
}
