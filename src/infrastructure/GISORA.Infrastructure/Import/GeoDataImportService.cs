using System.Globalization;

using GISORA.Application.Common;
using GISORA.Application.Geospatial;
using GISORA.Domain.Geospatial;
using GISORA.Infrastructure.Import.Readers;

namespace GISORA.Infrastructure.Import;

internal sealed class GeoDataImportService(
    IGeoJsonSerializer serializer,
    ICoordinateTransformer transformer) : IGeoDataImportService
{
    public async Task<Result<GeoDataImportResult>> ImportAsync(
        GeoDataImportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Content.Length == 0)
        {
            return Result.Fail<GeoDataImportResult>(
                Error.Validation("O arquivo esta vazio.", "import.empty"));
        }

        if (request.Content.Length > GeoJsonLimits.MaxBytes)
        {
            return Result.Fail<GeoDataImportResult>(
                Error.Validation("O arquivo excede o limite de 10 MB.", "import.size"));
        }

        try
        {
            var extension = Path.GetExtension(request.FileName).ToLowerInvariant();
            var format = FormatOf(extension);

            if (format is null)
            {
                return Result.Fail<GeoDataImportResult>(
                    Error.Validation("Formato nao suportado. Use KML, KMZ, DXF, CSV, GeoJSON ou GeoJSON Lines.", "import.format"));
            }

            Result<SpatialReference> source = extension is ".kml" or ".kmz"
                ? Result.Ok(SpatialReference.Wgs84)
                : await ResolveSourceAsync(request, extension, cancellationToken);

            if (source.IsFailure)
            {
                return Result.Fail<GeoDataImportResult>(source.Error);
            }

            var read = extension switch
            {
                ".kml" or ".kmz" => KmlReader.Read(request.Content, request.FileName),
                ".dxf" => DxfReader.Read(System.Text.Encoding.UTF8.GetString(request.Content), source.Value),
                ".csv" => CsvReader.Read(System.Text.Encoding.UTF8.GetString(request.Content), source.Value),
                ".geojsonl" or ".ndgeojson" or ".jsonl" => ReadGeoJsonLines(request.Content, source.Value),
                _ => ReadGeoJson(request.Content, source.Value),
            };

            if (read.Features.Count == 0)
            {
                return Result.Fail<GeoDataImportResult>(
                    Error.Validation(
                        read.Warnings.Count == 0
                            ? "Nenhuma feicao foi encontrada no arquivo."
                            : string.Join(" ", read.Warnings),
                        "import.empty"));
            }

            if (read.Features.Count > GeoJsonLimits.MaxFeatures)
            {
                return Result.Fail<GeoDataImportResult>(
                    Error.Validation(
                        $"O arquivo excede o limite de {GeoJsonLimits.MaxFeatures} feicoes.",
                        "import.features"));
            }

            var features = new List<GeoJsonFeature>(read.Features.Count);

            foreach (var feature in read.Features)
            {
                var geometry = source.Value == SpatialReference.Wgs84
                    ? feature.Geometry
                    : await transformer.TransformAsync(feature.Geometry, SpatialReference.Wgs84, cancellationToken);

                features.Add(feature with { Geometry = geometry });
            }

            var geoJson = serializer.SerializeFeatures(new GeoJsonFeatureSet(features));

            return Result.Ok(new GeoDataImportResult(
                LayerName(request.LayerName, request.FileName),
                format,
                source.Value.ToString(),
                geoJson,
                features.Count,
                read.Warnings));
        }
        catch (Exception exception)
        {
            return Result.Fail<GeoDataImportResult>(
                Error.Validation($"Nao foi possivel ler o arquivo: {exception.Message}", "import.read"));
        }
    }

    private async Task<Result<SpatialReference>> ResolveSourceAsync(
        GeoDataImportRequest request,
        string extension,
        CancellationToken cancellationToken)
    {
        if (extension is ".geojson" or ".json" && string.IsNullOrWhiteSpace(request.SourceCrs))
        {
            var metadata = serializer.TryDeserializeFeatures(
                System.Text.Encoding.UTF8.GetString(request.Content),
                SpatialReference.Wgs84);

            if (metadata.Success
                && metadata.Collection?.Metadata is { } values
                && values.TryGetValue("sourceCrs", out var metadataCrs)
                && string.IsNullOrWhiteSpace(metadataCrs) is false)
            {
                return ResolveCrs(metadataCrs);
            }
        }

        return ResolveCrs(request.SourceCrs);
    }

    private static Result<SpatialReference> ResolveCrs(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Result.Ok(SpatialReference.Wgs84);
        }

        if (CrsCatalog.TryResolve(NormalizeCrs(value), out var reference, out var error) is false)
        {
            return Result.Fail<SpatialReference>(
                Error.Validation(error ?? "CRS de origem invalido.", "import.crs"));
        }

        return Result.Ok(reference);
    }

    private static string NormalizeCrs(string value)
    {
        var trimmed = value.Trim();

        if (trimmed.Contains("CRS84", StringComparison.OrdinalIgnoreCase))
        {
            return "EPSG:4326";
        }

        var tokens = trimmed.Split([':', '/', '#', ' '], StringSplitOptions.RemoveEmptyEntries);

        for (var index = tokens.Length - 1; index >= 0; index--)
        {
            if (int.TryParse(tokens[index], NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                return $"EPSG:{tokens[index]}";
            }
        }

        return trimmed;
    }

    private GeoDataReadResult ReadGeoJson(byte[] content, SpatialReference source)
    {
        var parsed = serializer.TryDeserializeFeatures(
            System.Text.Encoding.UTF8.GetString(content),
            source);

        return parsed.Success && parsed.Collection is { } collection
            ? new GeoDataReadResult(collection.Features, [])
            : new GeoDataReadResult([], [parsed.Error ?? "GeoJSON invalido."]);
    }

    private GeoDataReadResult ReadGeoJsonLines(byte[] content, SpatialReference source)
    {
        var features = new List<GeoJsonFeature>();
        var warnings = new List<string>();
        var lines = System.Text.Encoding.UTF8.GetString(content)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].Trim();

            if (line.Length == 0)
            {
                continue;
            }

            var parsed = serializer.TryDeserializeFeatures(line, source);

            if (parsed.Success is false || parsed.Collection is null)
            {
                warnings.Add($"Linha {index + 1} ignorada: {parsed.Error ?? "GeoJSON invalido."}");
                continue;
            }

            features.AddRange(parsed.Collection.Features);
        }

        return new GeoDataReadResult(features, warnings);
    }

    private static string? FormatOf(string extension) => extension switch
    {
        ".kml" => "KML",
        ".kmz" => "KMZ",
        ".dxf" => "DXF",
        ".csv" => "CSV",
        ".geojson" or ".json" => "GeoJSON",
        ".geojsonl" or ".ndgeojson" or ".jsonl" => "GeoJSON Lines",
        _ => null,
    };

    private static string LayerName(string? requested, string fileName)
        => string.IsNullOrWhiteSpace(requested)
            ? Path.GetFileNameWithoutExtension(fileName)
            : requested.Trim();
}