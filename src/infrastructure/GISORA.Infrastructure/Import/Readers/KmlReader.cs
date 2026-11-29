using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

using GISORA.Application.Geospatial;
using GISORA.Domain.Geospatial;

namespace GISORA.Infrastructure.Import.Readers;

internal sealed record GeoDataReadResult(
    IReadOnlyList<GeoJsonFeature> Features,
    IReadOnlyList<string> Warnings);

internal static class KmlReader
{
    private static readonly SpatialReference Wgs84 = SpatialReference.Wgs84;

    public static GeoDataReadResult Read(byte[] content, string fileName)
    {
        var warnings = new List<string>();
        var text = ReadKmlText(content, fileName, warnings);

        if (text is null)
        {
            return new GeoDataReadResult([], warnings);
        }

        var document = XDocument.Parse(text);
        var features = new List<GeoJsonFeature>();
        var placemarks = document.Descendants().Where(element => element.Name.LocalName == "Placemark");

        foreach (var placemark in placemarks)
        {
            var properties = ReadProperties(placemark);
            var geometries = ReadGeometries(placemark, warnings).ToArray();

            for (var index = 0; index < geometries.Length; index++)
            {
                var id = placemark.Attribute("id")?.Value;
                if (string.IsNullOrWhiteSpace(id))
                {
                    id = Guid.NewGuid().ToString();
                }
                else if (geometries.Length > 1)
                {
                    id = $"{id}-{index + 1}";
                }

                features.Add(new GeoJsonFeature(id, geometries[index], properties));
            }
        }

        return new GeoDataReadResult(features, warnings);
    }

    private static string? ReadKmlText(byte[] content, string fileName, List<string> warnings)
    {
        if (Path.GetExtension(fileName).Equals(".kmz", StringComparison.OrdinalIgnoreCase) is false)
        {
            return System.Text.Encoding.UTF8.GetString(content);
        }

        using var stream = new MemoryStream(content);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var entry = archive.Entries.FirstOrDefault(candidate =>
            candidate.FullName.EndsWith(".kml", StringComparison.OrdinalIgnoreCase));

        if (entry is null)
        {
            warnings.Add("O arquivo KMZ nao contem um documento KML.");
            return null;
        }

        using var entryStream = entry.Open();
        using var reader = new StreamReader(entryStream);
        return reader.ReadToEnd();
    }

    private static Dictionary<string, string?> ReadProperties(XElement placemark)
    {
        var properties = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var name = placemark.Elements().FirstOrDefault(element => element.Name.LocalName == "name")?.Value;
        var description = placemark.Elements().FirstOrDefault(element => element.Name.LocalName == "description")?.Value;

        if (string.IsNullOrWhiteSpace(name) is false)
        {
            properties["nome"] = name;
        }

        if (string.IsNullOrWhiteSpace(description) is false)
        {
            properties["descricao"] = description;
        }

        foreach (var data in placemark.Descendants().Where(element => element.Name.LocalName == "Data"))
        {
            var key = data.Attribute("name")?.Value;
            var value = data.Elements().FirstOrDefault(element => element.Name.LocalName == "value")?.Value;

            if (string.IsNullOrWhiteSpace(key) is false)
            {
                properties[key] = value;
            }
        }

        return properties;
    }

    private static IEnumerable<Geometry> ReadGeometries(XElement placemark, List<string> warnings)
    {
        foreach (var element in placemark.Descendants())
        {
            switch (element.Name.LocalName)
            {
                case "Point":
                    if (ReadPoint(element) is { } point)
                    {
                        yield return point;
                    }
                    break;

                case "LineString":
                    if (ReadLineString(element) is { } line)
                    {
                        yield return line;
                    }
                    break;

                case "Polygon":
                    if (ReadPolygon(element) is { } polygon)
                    {
                        yield return polygon;
                    }
                    break;

                case "Track":
                    if (ReadTrack(element) is { } track)
                    {
                        yield return track;
                    }
                    break;
            }
        }

        if (placemark.Descendants().Any(element => element.Name.LocalName == "GroundOverlay"))
        {
            warnings.Add("GroundOverlay do KML foi ignorado; apenas geometrias vetoriais sao importadas.");
        }
    }

    private static Point? ReadPoint(XElement point)
    {
        var coordinates = ReadCoordinates(point);

        return coordinates.Count == 0 ? null : new Point(coordinates[0]);
    }

    private static LineString? ReadLineString(XElement line)
    {
        var coordinates = ReadCoordinates(line);

        return coordinates.Count < 2 ? null : new LineString(new CoordinateSequence(coordinates));
    }

    private static Polygon? ReadPolygon(XElement polygon)
    {
        var rings = new List<CoordinateSequence>();
        var outer = polygon.Descendants().FirstOrDefault(element => element.Name.LocalName == "outerBoundaryIs");

        if (outer is not null && ReadRing(outer) is { } shell)
        {
            rings.Add(shell);
        }

        foreach (var inner in polygon.Descendants().Where(element => element.Name.LocalName == "innerBoundaryIs"))
        {
            if (ReadRing(inner) is { } hole)
            {
                rings.Add(hole);
            }
        }

        return rings.Count == 0 ? null : new Polygon(rings);
    }

    private static CoordinateSequence? ReadRing(XElement boundary)
    {
        var coordinates = ReadCoordinates(boundary);

        if (coordinates.Count < 3)
        {
            return null;
        }

        if (coordinates[0].X != coordinates[^1].X || coordinates[0].Y != coordinates[^1].Y)
        {
            coordinates.Add(coordinates[0]);
        }

        return new CoordinateSequence(coordinates);
    }

    private static LineString? ReadTrack(XElement track)
    {
        var coordinates = new List<Coordinate>();

        foreach (var coordinate in track.Descendants().Where(element => element.Name.LocalName == "coord"))
        {
            var parts = coordinate.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length >= 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude)
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude))
            {
                coordinates.Add(new Coordinate(longitude, latitude, Wgs84));
            }
        }

        return coordinates.Count < 2 ? null : new LineString(new CoordinateSequence(coordinates));
    }

    private static List<Coordinate> ReadCoordinates(XElement element)
    {
        var coordinates = new List<Coordinate>();
        var text = element.Descendants().FirstOrDefault(candidate => candidate.Name.LocalName == "coordinates")?.Value;

        if (string.IsNullOrWhiteSpace(text))
        {
            return coordinates;
        }

        foreach (var tuple in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = tuple.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length >= 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude)
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude))
            {
                coordinates.Add(new Coordinate(longitude, latitude, Wgs84));
            }
        }

        return coordinates;
    }
}