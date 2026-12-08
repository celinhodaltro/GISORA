using System.IO.Compression;
using System.Text;

using GISORA.Application.Geospatial;
using GISORA.Domain.Geospatial;
using GISORA.Infrastructure.Geospatial;
using GISORA.Infrastructure.Import;
using GISORA.Infrastructure.Import.Readers;

namespace GISORA.UnitTests.Geospatial;

public sealed class GeoDataImportReaderTests
{
    private const string Kml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <kml xmlns="http://www.opengis.net/kml/2.2">
          <Document>
            <Placemark id="ponto-1">
              <name>Ponto do voo</name>
              <Point><coordinates>-35.25,-7.95,120</coordinates></Point>
            </Placemark>
            <Placemark id="area-1">
              <name>Area do drone</name>
              <Polygon>
                <outerBoundaryIs>
                  <LinearRing>
                    <coordinates>
                      -35.30,-8.00 -35.20,-8.00 -35.20,-7.90 -35.30,-7.90 -35.30,-8.00
                    </coordinates>
                  </LinearRing>
                </outerBoundaryIs>
              </Polygon>
              <ExtendedData>
                <Data name="voo"><value>VOO-001</value></Data>
              </ExtendedData>
            </Placemark>
          </Document>
        </kml>
        """;

    [Fact]
    public void KmlReadsPointsPolygonsAndProperties()
    {
        var result = KmlReader.Read(Encoding.UTF8.GetBytes(Kml), "voo.kml");

        Assert.Equal(2, result.Features.Count);
        Assert.IsType<Point>(result.Features[0].Geometry);
        Assert.Equal("Ponto do voo", result.Features[0].Properties["nome"]);

        var polygon = Assert.IsType<Polygon>(result.Features[1].Geometry);
        Assert.Equal(5, polygon.ExteriorRing.Count);
        Assert.Equal("VOO-001", result.Features[1].Properties["voo"]);
    }

    [Fact]
    public void KmlReadsDroneGxTrack()
    {
        const string track = """
            <kml xmlns="http://www.opengis.net/kml/2.2" xmlns:gx="http://www.google.com/kml/ext/2.2">
              <Document>
                <Placemark>
                  <name>Rota do voo</name>
                  <gx:Track>
                    <gx:coord>-35.25 -7.95 120</gx:coord>
                    <gx:coord>-35.26 -7.96 125</gx:coord>
                    <gx:coord>-35.27 -7.97 130</gx:coord>
                  </gx:Track>
                </Placemark>
              </Document>
            </kml>
            """;

        var result = KmlReader.Read(Encoding.UTF8.GetBytes(track), "rota.kml");

        var line = Assert.IsType<LineString>(Assert.Single(result.Features).Geometry);
        Assert.Equal(3, line.Sequence.Count);
    }

    [Fact]
    public void KmlReadsKmzArchive()
    {
        var content = CreateKmz(Kml);

        var result = KmlReader.Read(content, "voo.kmz");

        Assert.Equal(2, result.Features.Count);
    }

    [Fact]
    public void DxfReadsClosedPolylineAndLine()
    {
        var source = SpatialReference.FromEpsg(31985);
        var result = DxfReader.Read(Dxf, source);

        Assert.Equal(2, result.Features.Count);

        var polygon = Assert.IsType<Polygon>(result.Features[0].Geometry);
        Assert.Equal(source, polygon.SpatialReference);
        Assert.Equal(5, polygon.ExteriorRing.Count);
        Assert.Equal("LOTE", result.Features[0].Properties["camada"]);

        var line = Assert.IsType<LineString>(result.Features[1].Geometry);
        Assert.Equal(2, line.Sequence.Count);
    }

    [Fact]
    public void CsvReadsLatitudeAndLongitudeColumns()
    {
        const string csv = """
            latitude;longitude;altitude;nome
            -7.95;-35.25;120;Ponto A
            -7.96;-35.26;125;Ponto B
            """;

        var result = CsvReader.Read(csv, SpatialReference.Wgs84);

        Assert.Equal(2, result.Features.Count);

        var point = Assert.IsType<Point>(result.Features[0].Geometry);
        Assert.Equal(-35.25, point.Coordinate.X, 6);
        Assert.Equal(-7.95, point.Coordinate.Y, 6);
        Assert.Equal("Ponto A", result.Features[0].Properties["nome"]);
    }

    [Fact]
    public void CsvAcceptsDecimalCommaAndSemicolonSeparator()
    {
        const string csv = """
            latitude;longitude;nome
            -7,95;-35,25;Ponto A
            """;

        var result = CsvReader.Read(csv, SpatialReference.Wgs84);

        var point = Assert.IsType<Point>(Assert.Single(result.Features).Geometry);
        Assert.Equal(-35.25, point.Coordinate.X, 6);
        Assert.Equal(-7.95, point.Coordinate.Y, 6);
    }

    [Fact]
    public async Task ImportServiceSerializesKmlWithoutTransform()
    {
        var service = new GeoDataImportService(
            new GeoJsonSerializer(),
            new FailingTransformer());

        var result = await service.ImportAsync(new GeoDataImportRequest(
            "voo.kml",
            Encoding.UTF8.GetBytes(Kml),
            "EPSG:4326",
            "Voo"));

        Assert.True(result.IsSuccess);
        Assert.Equal("KML", result.Value.Format);
        Assert.Equal(2, result.Value.FeatureCount);
        Assert.Contains("\"FeatureCollection\"", result.Value.GeoJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportServiceReadsGeoJsonLinesAndNormalizesLegacyCrs()
    {
        var service = new GeoDataImportService(new GeoJsonSerializer(), new IdentityTransformer());
        var lines = string.Join(
            '\n',
            """{"type":"Feature","properties":{"nome":"A"},"geometry":{"type":"Point","coordinates":[-38.5,-12.9]}}""",
            """{"type":"Feature","properties":{"nome":"B"},"geometry":{"type":"Point","coordinates":[-38.6,-12.8]}}""");

        var linesResult = await service.ImportAsync(new GeoDataImportRequest(
            "art.geojsonl",
            Encoding.UTF8.GetBytes(lines),
            string.Empty,
            "Artes"));

        Assert.True(linesResult.IsSuccess);
        Assert.Equal("GeoJSON Lines", linesResult.Value.Format);
        Assert.Equal(2, linesResult.Value.FeatureCount);

        const string projected = """
            {
              "type": "FeatureCollection",
              "crs": { "type": "name", "properties": { "name": "urn:ogc:def:crs:EPSG::31984" } },
              "features": [
                { "type": "Feature", "properties": {}, "geometry": { "type": "Point", "coordinates": [545231.8, 8592202.1] } }
              ]
            }
            """;

        var projectedResult = await service.ImportAsync(new GeoDataImportRequest(
            "artSalvador.geojson",
            Encoding.UTF8.GetBytes(projected),
            string.Empty,
            "Artes"));

        Assert.True(projectedResult.IsSuccess);
        Assert.Equal("EPSG:31984", projectedResult.Value.SourceCrs);
    }

    private static byte[] CreateKmz(string kml)
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("doc.kml");
            using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
            writer.Write(kml);
        }

        return stream.ToArray();
    }

    private sealed class FailingTransformer : ICoordinateTransformer
    {
        public Task<Geometry> TransformAsync(
            Geometry geometry,
            SpatialReference target,
            CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("KML nao deve exigir transformacao.");
    }

    private sealed class IdentityTransformer : ICoordinateTransformer
    {
        public Task<Geometry> TransformAsync(
            Geometry geometry,
            SpatialReference target,
            CancellationToken cancellationToken = default)
            => Task.FromResult(geometry);
    }

    private const string Dxf = """
        0
        SECTION
        2
        ENTITIES
        0
        LWPOLYLINE
        8
        LOTE
        90
        4
        70
        1
        10
        500000.0
        20
        8000000.0
        10
        500010.0
        20
        8000000.0
        10
        500010.0
        20
        8000010.0
        10
        500000.0
        20
        8000010.0
        0
        LINE
        8
        EIXO
        10
        500000.0
        20
        8000000.0
        11
        500010.0
        21
        8000010.0
        0
        ENDSEC
        0
        EOF
        """;
}