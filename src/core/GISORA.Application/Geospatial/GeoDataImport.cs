using GISORA.Application.Common;

namespace GISORA.Application.Geospatial;

public sealed record ReferenceLayer(
    Guid Id,
    string Name,
    string Format,
    string SourceCrs,
    string GeoJson,
    int FeatureCount,
    string Color,
    bool Visible,
    DateTimeOffset ImportedAt);

public sealed record GeoDataImportRequest(
    string FileName,
    byte[] Content,
    string SourceCrs,
    string LayerName);

public sealed record GeoDataImportResult(
    string LayerName,
    string Format,
    string SourceCrs,
    string GeoJson,
    int FeatureCount,
    IReadOnlyList<string> Warnings);

public interface IGeoDataImportService
{
    Task<Result<GeoDataImportResult>> ImportAsync(
        GeoDataImportRequest request,
        CancellationToken cancellationToken = default);
}

public interface IReferenceLayerStore
{
    Task<IReadOnlyList<ReferenceLayer>> ListAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(ReferenceLayer layer, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}