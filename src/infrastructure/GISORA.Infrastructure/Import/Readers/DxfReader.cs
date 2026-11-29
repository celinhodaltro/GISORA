using System.Globalization;

using GISORA.Application.Geospatial;
using GISORA.Domain.Geospatial;

namespace GISORA.Infrastructure.Import.Readers;

internal static class DxfReader
{
    private sealed record Pair(int Code, string Value);

    private sealed record Entity(string Type, List<Pair> Values)
    {
        public string? Layer => Values.FirstOrDefault(pair => pair.Code == 8)?.Value;

        public int Flags => int.TryParse(Values.FirstOrDefault(pair => pair.Code == 70)?.Value, out var value) ? value : 0;
    }

    public static GeoDataReadResult Read(string text, SpatialReference source)
    {
        var pairs = ReadPairs(text);
        var features = new List<GeoJsonFeature>();
        var warnings = new List<string>();
        var unsupported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var index = 0;

        while (index < pairs.Count)
        {
            if (pairs[index].Code != 0)
            {
                index++;
                continue;
            }

            var entity = ReadEntity(pairs, ref index);

            switch (entity.Type.ToUpperInvariant())
            {
                case "LWPOLYLINE":
                    AddPolyline(features, entity, ReadLwPolylineVertices(entity, source), source, warnings);
                    break;

                case "POLYLINE":
                    var vertices = ReadOldPolylineVertices(pairs, ref index, source, warnings);
                    AddPolyline(features, entity, vertices, source, warnings);
                    break;

                case "LINE":
                    AddLine(features, entity, source, warnings);
                    break;

                case "POINT":
                    AddPoint(features, entity, source, warnings);
                    break;

                case "CIRCLE":
                    AddCircle(features, entity, source, warnings);
                    break;

                default:
                    if (string.IsNullOrWhiteSpace(entity.Type) is false && entity.Type != "SECTION" && entity.Type != "ENDSEC" && entity.Type != "EOF")
                    {
                        unsupported.Add(entity.Type);
                    }
                    break;
            }
        }

        if (unsupported.Count > 0)
        {
            warnings.Add($"Entidades DXF nao suportadas: {string.Join(", ", unsupported.OrderBy(value => value))}.");
        }

        return new GeoDataReadResult(features, warnings);
    }

    private static void AddPolyline(
        List<GeoJsonFeature> features,
        Entity entity,
        List<Coordinate> coordinates,
        SpatialReference source,
        List<string> warnings)
    {
        if (coordinates.Count < 2)
        {
            warnings.Add($"Polilinha da camada {entity.Layer ?? "sem camada"} ignorada por ter menos de dois vertices.");
            return;
        }

        var closed = (entity.Flags & 1) != 0;

        if (closed && coordinates.Count >= 3)
        {
            if (coordinates[0].X != coordinates[^1].X || coordinates[0].Y != coordinates[^1].Y)
            {
                coordinates.Add(coordinates[0]);
            }

            features.Add(Feature(entity, new Polygon([new CoordinateSequence(coordinates)])));
            return;
        }

        features.Add(Feature(entity, new LineString(new CoordinateSequence(coordinates))));
    }

    private static void AddLine(List<GeoJsonFeature> features, Entity entity, SpatialReference source, List<string> warnings)
    {
        var start = ReadPoint(entity, 10, 20, source);
        var end = ReadPoint(entity, 11, 21, source);

        if (start is null || end is null)
        {
            warnings.Add("Linha DXF ignorada por coordenadas invalidas.");
            return;
        }

        features.Add(Feature(entity, new LineString(new CoordinateSequence([start, end]))));
    }

    private static void AddPoint(List<GeoJsonFeature> features, Entity entity, SpatialReference source, List<string> warnings)
    {
        var point = ReadPoint(entity, 10, 20, source);

        if (point is null)
        {
            warnings.Add("Ponto DXF ignorado por coordenadas invalidas.");
            return;
        }

        features.Add(Feature(entity, new GISORA.Domain.Geospatial.Point(point)));
    }

    private static void AddCircle(List<GeoJsonFeature> features, Entity entity, SpatialReference source, List<string> warnings)
    {
        var center = ReadPoint(entity, 10, 20, source);
        var radius = ReadDouble(entity, 40);

        if (center is null || radius is null or <= 0)
        {
            warnings.Add("Circulo DXF ignorado por coordenadas ou raio invalidos.");
            return;
        }

        var points = new List<Coordinate>(33);
        for (var step = 0; step <= 32; step++)
        {
            var angle = Math.PI * 2 * step / 32;
            points.Add(new Coordinate(
                center.X + (radius.Value * Math.Cos(angle)),
                center.Y + (radius.Value * Math.Sin(angle)),
                source));
        }

        features.Add(Feature(entity, new Polygon([new CoordinateSequence(points)])));
    }

    private static GeoJsonFeature Feature(Entity entity, Geometry geometry)
    {
        var properties = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["entidade"] = entity.Type,
            ["camada"] = entity.Layer,
        };

        return new GeoJsonFeature(Guid.NewGuid().ToString(), geometry, properties);
    }

    private static List<Coordinate> ReadLwPolylineVertices(Entity entity, SpatialReference source)
    {
        var coordinates = new List<Coordinate>();
        double? x = null;

        foreach (var pair in entity.Values)
        {
            if (pair.Code == 10 && TryDouble(pair.Value, out var parsedX))
            {
                x = parsedX;
            }
            else if (pair.Code == 20 && x is not null && TryDouble(pair.Value, out var y))
            {
                coordinates.Add(new Coordinate(x.Value, y, source));
                x = null;
            }
        }

        return coordinates;
    }

    private static List<Coordinate> ReadOldPolylineVertices(List<Pair> pairs, ref int index, SpatialReference source, List<string> warnings)
    {
        var coordinates = new List<Coordinate>();

        while (index < pairs.Count && pairs[index].Code == 0)
        {
            var type = pairs[index].Value.ToUpperInvariant();

            if (type is not ("VERTEX" or "SEQEND"))
            {
                break;
            }

            var vertex = ReadEntity(pairs, ref index);

            if (type == "SEQEND")
            {
                break;
            }

            var point = ReadPoint(vertex, 10, 20, source);
            if (point is not null)
            {
                coordinates.Add(point);
            }
        }

        if (coordinates.Count == 0)
        {
            warnings.Add("POLYLINE DXF ignorada por nao conter vertices validos.");
        }

        return coordinates;
    }

    private static Entity ReadEntity(List<Pair> pairs, ref int index)
    {
        var type = pairs[index].Value;
        var values = new List<Pair>();
        index++;

        while (index < pairs.Count && pairs[index].Code != 0)
        {
            values.Add(pairs[index]);
            index++;
        }

        return new Entity(type, values);
    }

    private static List<Pair> ReadPairs(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var pairs = new List<Pair>(lines.Length / 2);

        for (var index = 0; index + 1 < lines.Length; index += 2)
        {
            var codeText = lines[index].Trim();
            if (int.TryParse(codeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var code))
            {
                pairs.Add(new Pair(code, lines[index + 1].Trim()));
            }
        }

        return pairs;
    }

    private static Coordinate? ReadPoint(Entity entity, int xCode, int yCode, SpatialReference source)
    {
        var x = ReadDouble(entity, xCode);
        var y = ReadDouble(entity, yCode);

        return x is null || y is null ? null : new Coordinate(x.Value, y.Value, source);
    }

    private static double? ReadDouble(Entity entity, int code)
    {
        var value = entity.Values.FirstOrDefault(pair => pair.Code == code)?.Value;

        return value is not null && TryDouble(value, out var parsed) ? parsed : null;
    }

    private static bool TryDouble(string value, out double result)
        => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
}