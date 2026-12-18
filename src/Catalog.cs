using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;

namespace CodServerFilter
{
    public sealed class MapRegion
    {
        public string Name { get; set; }
        public float[][][] Land { get; set; }
        public float[][][] Borders { get; set; }
    }

    public sealed class AddressCatalog
    {
        public string[] Base { get; set; }
        public ServerLocation[] Locations { get; set; }
    }

    public sealed class ServerLocation
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Country { get; set; }
        public string Region { get; set; }
        public float[] Point { get; set; }
        public string[] Networks { get; set; }
        public string[] Exclude { get; set; }
        public string[] Add { get; set; }
        internal string[] Blocked;

        public override string ToString()
        {
            return Name;
        }
    }

    internal static class Catalog
    {
        internal static ServerLocation[] ReadLocations()
        {
            var data = Read<AddressCatalog>("Catalog.json.gz");
            if (data == null || data.Locations == null || data.Locations.Length == 0 ||
                data.Locations.Select(s => s.Id).Distinct().Count() != data.Locations.Length)
                throw new InvalidDataException("Invalid server catalog.");
            foreach (var location in data.Locations)
            {
                location.Blocked = data.Base.Except(location.Exclude).Concat(location.Add).ToArray();
                if (location.Point.Length != 2 || location.Networks.Length == 0 || location.Blocked.Length == 0)
                    throw new InvalidDataException("Incomplete server catalog.");
            }
            return data.Locations;
        }

        internal static MapRegion[] ReadMaps()
        {
            return Read<MapRegion[]>("Regions.json.gz");
        }

        private static T Read<T>(string name)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = 12 * 1024 * 1024 };
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null)
                    throw new InvalidDataException("Missing embedded data.");
                using (var gzip = new GZipStream(stream, CompressionMode.Decompress))
                using (var reader = new StreamReader(gzip))
                    return serializer.Deserialize<T>(reader.ReadToEnd());
            }
        }
    }
}
