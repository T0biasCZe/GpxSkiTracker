using System;
using System.Windows;
using System.Xml.Serialization;
using GpxSkiTracker.Analysis.ResortMetadata.Models;

namespace GpxSkiTracker.Analysis.Services
{
    public static class ResortMetadataLoader
    {
        public static ResortDefinition LoadResort(string fileName)
        {
            var uri = new Uri(fileName, UriKind.Relative);
            var streamInfo = Application.GetResourceStream(uri);
            if (streamInfo == null)
            {
                return null;
            }

            using (var stream = streamInfo.Stream)
            {
                var serializer = new XmlSerializer(typeof(ResortDefinition));
                return serializer.Deserialize(stream) as ResortDefinition;
            }
        }

        public static ResortCatalog LoadCatalog(string fileName)
        {
            var uri = new Uri(fileName, UriKind.Relative);
            var streamInfo = Application.GetResourceStream(uri);
            if (streamInfo == null)
            {
                return null;
            }

            using (var stream = streamInfo.Stream)
            {
                var serializer = new XmlSerializer(typeof(ResortCatalog));
                return serializer.Deserialize(stream) as ResortCatalog;
            }
        }
    }
}
