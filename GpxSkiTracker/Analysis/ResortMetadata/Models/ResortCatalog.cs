using System.Collections.Generic;
using System.Xml.Serialization;

namespace GpxSkiTracker.Analysis.ResortMetadata.Models
{
    [XmlRoot("resorts")]
    public class ResortCatalog
    {
        public ResortCatalog()
        {
            Items = new List<ResortCatalogItem>();
        }

        [XmlElement("resort")]
        public List<ResortCatalogItem> Items { get; set; }
    }
}
