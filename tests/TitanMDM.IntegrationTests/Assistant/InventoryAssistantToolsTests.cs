using System.Globalization;
using System.Text.Json.Nodes;

using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;

using TitanMDM.Application.Assistant;
using TitanMDM.Application.Security;
using TitanMDM.Domain.Entities.Inventory;
using TitanMDM.Infrastructure.Assistant;
using TitanMDM.Infrastructure.Assistant.Tools;
using TitanMDM.Infrastructure.Persistence;
using TitanMDM.Infrastructure.Reports;

namespace TitanMDM.IntegrationTests.Assistant;

/// <summary>
/// Titan en Inventario: cuántas entregas hay, cuántas devoluciones
/// pendientes y exportación a Excel con botón de descarga.
/// </summary>
public sealed class InventoryAssistantToolsTests
{
    private static readonly string Now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    private static readonly string Old = DateTime.UtcNow.AddDays(-30).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    private static readonly string PastDue = DateTime.UtcNow.AddDays(-5).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static readonly string Future = DateTime.UtcNow.AddDays(10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<InventoryService> SeedAsync()
    {
        var db = new ItamDbContext(new DbContextOptionsBuilder<ItamDbContext>()
            .UseInMemoryDatabase($"titan-inventory-{Guid.NewGuid()}")
            .Options);

        db.Deliveries.AddRange(
            new Delivery { Id = "hoy-abierta", DeliveryDate = Now, ExpectedReturn = Future, Returned = false, AssetTag = "CK65-001", AssignedToName = "Ana", EmployeeCode = "100" },
            new Delivery { Id = "vencida", DeliveryDate = Old, ExpectedReturn = PastDue, Returned = false, AssetTag = "CK65-002", AssignedToName = "Luis" },
            new Delivery { Id = "cerrada", DeliveryDate = Now, ExpectedReturn = PastDue, Returned = true, ReturnedHandheld = true, AssetTag = "CK65-003" },
            new Delivery { Id = "borrada", DeliveryDate = Now, Returned = false, Deleted = true });

        db.Returns.AddRange(
            new Return { Id = "r1", ReturnDate = Now, AssetTag = "CK65-003", ReturnedBy = "=HYPERLINK(\"x\")" },
            new Return { Id = "r2", ReturnDate = Old, AssetTag = "CK65-009" });

        await db.SaveChangesAsync();

        return new InventoryService(db);
    }

    private static AssistantToolContext Context(params string[] permissions) =>
        new(
            new AssistantPrincipal(Guid.NewGuid(), Guid.NewGuid(), "Op", "op@example.com", true, new[] { "Operator" }, permissions),
            new AuthorizationScopeSnapshot(true, Array.Empty<Guid>()),
            Array.Empty<Guid>(),
            "inventory",
            Workspace: "inventory");

    private static JsonObject Data(AssistantToolResult result)
    {
        var json = result.DataJson!;
        var start = json.IndexOf('{');
        var end = json.LastIndexOf('}');
        return JsonNode.Parse(json[start..(end + 1)])!.AsObject();
    }

    [Fact]
    public async Task Entregas_DeHoy()
    {
        var tool = new InventoryDeliveriesTool(await SeedAsync());

        var result = await tool.ExecuteAsync(Context(), new JsonObject { ["period"] = "hoy" });

        Assert.True(result.Success);
        Assert.Equal(2, Data(result)["total"]!.GetValue<int>());
    }

    [Fact]
    public async Task DevolucionesPendientes_SonEntregasSinDevolver()
    {
        var tool = new InventoryDeliveriesTool(await SeedAsync());

        var result = await tool.ExecuteAsync(Context(), new JsonObject { ["period"] = "pending" });
        var data = Data(result);

        Assert.Equal(2, data["total"]!.GetValue<int>());
        Assert.Equal(2, data["pendientesDeDevolucion"]!.GetValue<int>());
    }

    [Fact]
    public async Task Vencidas()
    {
        var tool = new InventoryDeliveriesTool(await SeedAsync());

        var result = await tool.ExecuteAsync(Context(), new JsonObject { ["period"] = "overdue" });

        Assert.Equal(1, Data(result)["total"]!.GetValue<int>());
    }

    [Fact]
    public async Task Devoluciones_Registradas()
    {
        var tool = new InventoryReturnsTool(await SeedAsync());

        var result = await tool.ExecuteAsync(Context(), new JsonObject());

        Assert.Equal(2, Data(result)["total"]!.GetValue<int>());
    }

    [Fact]
    public async Task Exportar_DevuelveBotonDeDescarga()
    {
        var tool = new InventoryExportTool(await SeedAsync());

        var result = await tool.ExecuteAsync(Context(), new JsonObject { ["kind"] = "deliveries", ["period"] = "pending" });

        Assert.True(result.Success);
        Assert.NotNull(result.Download);
        Assert.Equal("/itam/exports/deliveries?period=pending", result.Download!.Url);
        Assert.Contains("2 registros", result.Download.Title);
    }

    [Fact]
    public async Task Exportar_SinRegistros_NoOfreceArchivo()
    {
        var tool = new InventoryExportTool(await SeedAsync());

        var result = await tool.ExecuteAsync(Context(), new JsonObject { ["kind"] = "deliveries", ["search"] = "no-existe" });

        Assert.False(result.Success);
        Assert.Null(result.Download);
    }

    [Fact]
    public async Task Excel_DeEntregas_TieneLasFilasFiltradas()
    {
        var export = new InventoryRecordsExport(await SeedAsync());

        var file = await export.BuildAsync("deliveries", "pending", null, DateTime.UtcNow);

        Assert.Equal(2, file.Count);
        Assert.EndsWith(".xlsx", file.FileName);

        using var stream = new MemoryStream(file.Content);
        using var document = SpreadsheetDocument.Open(stream, false);
        var sheet = document.WorkbookPart!.WorksheetParts.First().Worksheet;
        var rows = sheet.Descendants<Row>().ToList();
        Assert.Equal(3, rows.Count);
        Assert.Contains("CK65-001", sheet.InnerText);
        Assert.Contains("Pendiente", sheet.InnerText);
    }

    [Fact]
    public async Task Excel_NeutralizaFormulas()
    {
        var export = new InventoryRecordsExport(await SeedAsync());

        var file = await export.BuildAsync("returns", "all", null, DateTime.UtcNow);

        using var stream = new MemoryStream(file.Content);
        using var document = SpreadsheetDocument.Open(stream, false);
        var text = document.WorkbookPart!.WorksheetParts.First().Worksheet.InnerText;
        Assert.Contains("'=HYPERLINK", text);
    }

    [Fact]
    public void Permisos_CualquieraDeLosDeLaPantalla()
    {
        var registry = new AssistantToolRegistry(new IAssistantTool[] { new InventoryExportTool(null!) });
        var onlyExport = Context(PermissionCodes.Inventory.ReportsExport).Principal;
        var nothing = Context().Principal;

        Assert.Contains(registry.Describe(onlyExport), tool => tool.Name == "inventory.export");
        Assert.DoesNotContain(registry.Describe(nothing), tool => tool.Name == "inventory.export");
    }

    [Fact]
    public async Task Turno_IncluyeLaDescargaEnLaRespuesta()
    {
        var provider = new ScriptedProvider(
            "{\"toolCalls\":[{\"tool\":\"inventory.export\",\"arguments\":{\"kind\":\"deliveries\",\"period\":\"pending\"}}],\"answer\":\"\"}",
            "{\"toolCalls\":[],\"answer\":\"Listo, usa el botón Descargar.\"}");

        var options = new AssistantOptions();
        var orchestrator = new AssistantOrchestrator(
            new AssistantToolRegistry(new IAssistantTool[] { new InventoryExportTool(await SeedAsync()) }),
            new InMemoryAssistantSessionStore(Options.Create(options), NullLogger<InMemoryAssistantSessionStore>.Instance),
            new SingleProviderRegistry(provider),
            new UnlimitedQuota(),
            new NullAuditWriter(),
            Options.Create(options),
            NullLogger<AssistantOrchestrator>.Instance);

        var context = Context(PermissionCodes.Inventory.Manage);
        var response = await orchestrator.ExecuteTurnAsync(
            context.Principal,
            context,
            new AssistantTurnRequest(null, "Exporta las entregas pendientes", "inventory"));

        var download = Assert.Single(response.Downloads!);
        Assert.Equal("/itam/exports/deliveries?period=pending", download.Url);
    }

    private sealed class ScriptedProvider : IAssistantProvider
    {
        private readonly Queue<string> _responses;
        public ScriptedProvider(params string[] responses) => _responses = new Queue<string>(responses);
        public string Name => "Test";
        public Task<AssistantProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AssistantProviderStatus(Name, true, true, "m"));
        public Task<AssistantProviderResponse> CompleteAsync(AssistantProviderRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new AssistantProviderResponse(_responses.Count > 0 ? _responses.Dequeue() : "{\"toolCalls\":[],\"answer\":\"ok\"}", "m", Name));
    }

    private sealed class SingleProviderRegistry : IAssistantProviderRegistry
    {
        private readonly IAssistantProvider _provider;
        public SingleProviderRegistry(IAssistantProvider provider) => _provider = provider;
        public Task<IAssistantProvider?> GetActiveAsync(CancellationToken cancellationToken = default) => Task.FromResult<IAssistantProvider?>(_provider);
        public Task<IReadOnlyList<AssistantProviderStatus>> GetStatusesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AssistantProviderStatus>>(Array.Empty<AssistantProviderStatus>());
    }

    private sealed class UnlimitedQuota : IAssistantQuota
    {
        public bool TryConsume(Guid organizationId, Guid userId) => true;
    }

    private sealed class NullAuditWriter : TitanMDM.Application.Audit.IAdministrativeAuditWriter
    {
        public Task WriteAsync(TitanMDM.Application.Audit.AdministrativeAuditEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
