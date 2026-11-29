using System.Globalization;
using System.Text;

using GISORA.Application.Geospatial;
using GISORA.Domain.Geospatial;

namespace GISORA.Infrastructure.Import.Readers;

internal static class CsvReader
{
    private static readonly string[] LatitudeNames = ["lat", "latitude", "y", "northing"];
    private static readonly string[] LongitudeNames = ["lon", "lng", "long", "longitude", "x", "easting"];

    public static GeoDataReadResult Read(string text, SpatialReference source)
    {
        var warnings = new List<string>();
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(line => string.IsNullOrWhiteSpace(line) is false)
            .ToArray();

        if (lines.Length < 2)
        {
            warnings.Add("A planilha precisa ter cabecalho e ao menos uma linha de dados.");
            return new GeoDataReadResult([], warnings);
        }

        var delimiter = DetectDelimiter(lines[0]);
        var header = Split(lines[0], delimiter)
            .Select(value => value.Trim().TrimStart('\uFEFF'))
            .ToArray();
        var latitudeIndex = FindColumn(header, LatitudeNames);
        var longitudeIndex = FindColumn(header, LongitudeNames);

        if (latitudeIndex < 0 || longitudeIndex < 0)
        {
            warnings.Add("Nao encontrei colunas de latitude e longitude. Use nomes como lat/lon, latitude/longitude, y/x ou northing/easting.");
            return new GeoDataReadResult([], warnings);
        }

        var features = new List<GeoJsonFeature>();

        for (var lineIndex = 1; lineIndex < lines.Length; lineIndex++)
        {
            var values = Split(lines[lineIndex], delimiter);

            if (values.Count <= Math.Max(latitudeIndex, longitudeIndex)
                || TryDouble(values[latitudeIndex], out var latitude) is false
                || TryDouble(values[longitudeIndex], out var longitude) is false)
            {
                warnings.Add($"Linha {lineIndex + 1} ignorada por coordenadas invalidas.");
                continue;
            }

            var properties = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            for (var column = 0; column < header.Length; column++)
            {
                properties[header[column]] = column < values.Count ? values[column] : null;
            }

            var point = new GISORA.Domain.Geospatial.Point(new Coordinate(longitude, latitude, source));
            features.Add(new GeoJsonFeature(Guid.NewGuid().ToString(), point, properties));
        }

        return new GeoDataReadResult(features, warnings);
    }

    private static char DetectDelimiter(string header)
    {
        var candidates = new[] { ',', ';', '\t' };
        return candidates.OrderByDescending(candidate => header.Count(character => character == candidate)).First();
    }

    private static int FindColumn(string[] header, IReadOnlyList<string> names)
    {
        for (var index = 0; index < header.Length; index++)
        {
            var normalized = Normalize(header[index]);

            if (names.Contains(normalized, StringComparer.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    private static List<string> Split(string line, char delimiter)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        var quoted = false;

        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];

            if (character == '"')
            {
                if (quoted && index + 1 < line.Length && line[index + 1] == '"')
                {
                    current.Append('"');
                    index++;
                }
                else
                {
                    quoted = !quoted;
                }

                continue;
            }

            if (character == delimiter && quoted is false)
            {
                values.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }

            current.Append(character);
        }

        values.Add(current.ToString().Trim());

        return values;
    }

    private static string Normalize(string value)
        => value.Trim()
            .TrimStart('\uFEFF')
            .ToLowerInvariant()
            .Replace(" ", string.Empty);

    private static bool TryDouble(string value, out double result)
    {
        var trimmed = value.Trim();

        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out result)
            || double.TryParse(trimmed.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out result);
    }
}