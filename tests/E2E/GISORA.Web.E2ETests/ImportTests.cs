using System.Text;

using Microsoft.Playwright;

using static Microsoft.Playwright.Assertions;

namespace GISORA.Web.E2ETests;

[Collection(WebAppGroup.Name)]
public class ImportTests(WebAppFixture fixture)
{
    [Fact]
    public async Task ImportsKmlAsReferenceLayerAndShowsItOnMap()
    {
        var page = await fixture.NewPageAsync();
        await page.GotoAsync($"{fixture.BaseUrl}/import");

        await page.GetByLabel("Arquivo para importar").SetInputFilesAsync(new FilePayload
        {
            Name = "voo.kml",
            MimeType = "application/vnd.google-earth.kml+xml",
            Buffer = Encoding.UTF8.GetBytes(Kml),
        });

        await Expect(page.GetByText("Arquivo: voo.kml")).ToBeVisibleAsync();
        await page.GetByPlaceholder("Ex.: Voo do drone").FillAsync("Voo do drone");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Analisar arquivo" }).ClickAsync();

        await Expect(page.GetByText("2 feicao(oes) encontrada(s)")).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Salvar camada" }).ClickAsync();
        await Expect(page.GetByText("Camada salva. Ela ja aparece no mapa.")).ToBeVisibleAsync();

        await page.GotoAsync($"{fixture.BaseUrl}/map");

        await Expect(page.GetByRole(AriaRole.Group, new PageGetByRoleOptions { Name = "Camadas do mapa" })
            .GetByText("Voo do drone")).ToBeVisibleAsync();
        await Expect(page.Locator("path.leaflet-interactive")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task ImportsGeoJsonLines()
    {
        var page = await fixture.NewPageAsync();
        await page.GotoAsync($"{fixture.BaseUrl}/import");

        var lines = string.Join(
            '\n',
            """{"type":"Feature","properties":{"nome":"A"},"geometry":{"type":"Point","coordinates":[-38.5,-12.9]}}""",
            """{"type":"Feature","properties":{"nome":"B"},"geometry":{"type":"Point","coordinates":[-38.6,-12.8]}}""");

        await page.GetByLabel("Arquivo para importar").SetInputFilesAsync(new FilePayload
        {
            Name = "artes.geojsonl",
            MimeType = "application/geo+json",
            Buffer = Encoding.UTF8.GetBytes(lines),
        });

        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Analisar arquivo" }).ClickAsync();
        await Expect(page.GetByText("2 feicao(oes) encontrada(s)")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task ImportsCsvAndRejectsUnsupportedFile()
    {
        var page = await fixture.NewPageAsync();
        await page.GotoAsync($"{fixture.BaseUrl}/import");

        await page.GetByLabel("Arquivo para importar").SetInputFilesAsync(new FilePayload
        {
            Name = "pontos.csv",
            MimeType = "text/csv",
            Buffer = Encoding.UTF8.GetBytes("latitude;longitude;nome\n-7.95;-35.25;Ponto A\n"),
        });

        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Analisar arquivo" }).ClickAsync();
        await Expect(page.GetByText("1 feicao(oes) encontrada(s)")).ToBeVisibleAsync();

        await page.GetByLabel("Arquivo para importar").SetInputFilesAsync(new FilePayload
        {
            Name = "arquivo.txt",
            MimeType = "text/plain",
            Buffer = "nao suportado"u8.ToArray(),
        });

        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Analisar arquivo" }).ClickAsync();
        await Expect(page.GetByText("Formato nao suportado")).ToBeVisibleAsync();
    }

    private const string Kml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <kml xmlns="http://www.opengis.net/kml/2.2">
          <Document>
            <Placemark>
              <name>Ponto do voo</name>
              <Point><coordinates>-35.25,-7.95,120</coordinates></Point>
            </Placemark>
            <Placemark>
              <name>Area do voo</name>
              <Polygon>
                <outerBoundaryIs>
                  <LinearRing>
                    <coordinates>
                      -35.30,-8.00 -35.20,-8.00 -35.20,-7.90 -35.30,-7.90 -35.30,-8.00
                    </coordinates>
                  </LinearRing>
                </outerBoundaryIs>
              </Polygon>
            </Placemark>
          </Document>
        </kml>
        """;
}