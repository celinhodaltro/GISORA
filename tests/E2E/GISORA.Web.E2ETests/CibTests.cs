using Microsoft.Playwright;

using static Microsoft.Playwright.Assertions;

namespace GISORA.Web.E2ETests;

[Collection(WebAppGroup.Name)]
public class CibTests(WebAppFixture fixture)
{
    [Fact]
    public async Task QueriesDemoCibAndRendersPanel()
    {
        var page = await fixture.NewPageAsync();
        await page.GotoAsync($"{fixture.BaseUrl}/cib");

        await Expect(page.Locator(".cib-mode__badge")).ToContainTextAsync("Modo demonstracao");

        await page.GetByPlaceholder("Codigo CIB").FillAsync("DEMO1A2B");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Consultar CIB" }).ClickAsync();

        await Expect(page.Locator(".cib-panel__cib")).ToHaveTextAsync("DEMO1A2B");
        await Expect(page.Locator(".cib-panel__notice")).ToContainTextAsync("Dados simulados");
        await Expect(page.Locator(".cib-panel")).ToContainTextAsync("Passira");
        await Expect(page.Locator(".cib-panel")).ToContainTextAsync("PE");
        await Expect(page.Locator(".cib-panel")).ToContainTextAsync("Caracteristicas territoriais");
        await Expect(page.Locator(".cib-panel")).ToContainTextAsync("Caracteristicas construtivas");
        await Expect(page.Locator(".cib-panel")).ToContainTextAsync("Informacoes cadastrais");
        await Expect(page.Locator(".cib-panel")).ToContainTextAsync("Titularidade");
    }

    [Fact]
    public async Task ReportsUnknownCib()
    {
        var page = await fixture.NewPageAsync();
        await page.GotoAsync($"{fixture.BaseUrl}/cib");

        await page.GetByPlaceholder("Codigo CIB").FillAsync("NAOEXIST");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Consultar CIB" }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Alert)).ToContainTextAsync("Nenhuma unidade imobiliaria encontrada");
    }

    [Fact]
    public async Task SelectingPropertyOnMapOpensItsPanel()
    {
        var page = await fixture.NewPageAsync();
        await page.GotoAsync(fixture.BaseUrl);
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Carregar dados de demonstracao" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Status)).ToContainTextAsync("Dados demonstrativos carregados");

        await page.GotoAsync($"{fixture.BaseUrl}/cib");
        await page.WaitForTimeoutAsync(500);

        var property = page.Locator(".gisora-map path.leaflet-interactive").First;
        await Expect(property).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 30_000 });

        var box = await property.BoundingBoxAsync();
        ArgumentNullException.ThrowIfNull(box);

        await page.Mouse.ClickAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));

        await Expect(page.Locator(".cib-section--selected")).ToContainTextAsync("Inscricao municipal");
    }
}