using GISORA.Application.Geospatial;
using GISORA.Infrastructure.Persistence;

namespace GISORA.Infrastructure.Import;

internal sealed class LocalStorageReferenceLayerStore(ILocalStore store) : IReferenceLayerStore
{
    private const string LayersKey = "layers";

    public async Task<IReadOnlyList<ReferenceLayer>> ListAsync(CancellationToken cancellationToken = default)
        => await store.GetAsync<List<ReferenceLayer>>(
            StorageNamespaces.ReferenceLayers,
            LayersKey,
            cancellationToken) ?? [];

    public async Task SaveAsync(ReferenceLayer layer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layer);

        var layers = (await ListAsync(cancellationToken))
            .Where(candidate => candidate.Id != layer.Id)
            .Append(layer)
            .OrderBy(candidate => candidate.ImportedAt)
            .ToList();

        await store.SetAsync(StorageNamespaces.ReferenceLayers, LayersKey, layers, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var layers = (await ListAsync(cancellationToken))
            .Where(candidate => candidate.Id != id)
            .ToList();

        await store.SetAsync(StorageNamespaces.ReferenceLayers, LayersKey, layers, cancellationToken);
    }
}