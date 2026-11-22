using System.Xml.Serialization;

namespace GpxSkiTracker.Analysis.ResortMetadata.Models
{
    public class ResortCatalogItem
    {
        [XmlAttribute("id")]
        public string Id { get; set; }

        [XmlAttribute("name")]
        public string Name { get; set; }

        [XmlAttribute("file")]
        public string FileName { get; set; }
    }
}
