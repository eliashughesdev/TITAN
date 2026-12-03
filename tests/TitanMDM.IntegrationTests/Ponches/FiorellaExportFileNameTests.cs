using TitanMDM.Api.Controllers;

namespace TitanMDM.IntegrationTests.Ponches;

/// <summary>
/// Solo se reenvían al servicio de Ponches nombres de archivo que genera
/// el exportador de Fiorella; nunca rutas ni otros tipos de archivo.
/// </summary>
public sealed class FiorellaExportFileNameTests
{
    [Theory]
    [InlineData("ponches_todos_20261203_101500.xlsx")]
    [InlineData("ponches_1234_2026-12-01_2026-12-03_20261203_101500.xlsx")]
    public void AceptaNombresDelExportador(string name)
    {
        Assert.True(PonchesController.IsFiorellaExportName(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../secreto.xlsx")]
    [InlineData(@"..\secreto.xlsx")]
    [InlineData("a/b.xlsx")]
    [InlineData("reporte.exe")]
    [InlineData("reporte.xlsx.exe")]
    [InlineData("reporte.xlsx\n")]
    [InlineData("rep orte.xlsx")]
    public void RechazaRutasYOtrosArchivos(string? name)
    {
        Assert.False(PonchesController.IsFiorellaExportName(name));
    }

    [Fact]
    public void RechazaNombresDemasiadoLargos()
    {
        Assert.False(PonchesController.IsFiorellaExportName(new string('a', 200) + ".xlsx"));
    }
}
