using System.Text.Json.Nodes;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using TitanMDM.Application.Assistant;
using TitanMDM.Application.Security;
using TitanMDM.Infrastructure.Assistant;

namespace TitanMDM.UnitTests.Assistant;

/// <summary>
/// Titan por módulo (sabe dónde está y qué puede hacer ahí) y
/// acciones que solo se ejecutan con la confirmación del usuario.
/// </summary>
public sealed class AssistantModulesAndActionsTests
{
    private const string CommandPermission = "devices.commands.edit";

    private static AssistantPrincipal Principal(params string[] permissions) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Operador",
            "operador@example.com",
            true,
            new[] { "Operator" },
            permissions);

    private static AssistantToolContext Context(
        AssistantPrincipal principal,
        string? module,
        string? workspace = null) =>
        new(
            principal,
            new AuthorizationScopeSnapshot(true, Array.Empty<Guid>()),
            Array.Empty<Guid>(),
            module,
            Workspace: workspace);

    private static StubTool ReadTool(string name, string title, params string[] modules) =>
        new(new AssistantToolDescriptor(
            name,
            title,
            $"desc {name}",
            AssistantToolKind.Read,
            Array.Empty<string>(),
            modules.Length == 0 ? null : modules));

    private static (AssistantOrchestrator Orchestrator, RecordingAuditWriter Audit) Create(
        IAssistantProvider? provider,
        IEnumerable<IAssistantTool> tools,
        IAssistantPendingActionStore? pending = null)
    {
        var options = new AssistantOptions();
        var audit = new RecordingAuditWriter();

        return (
            new AssistantOrchestrator(
                new AssistantToolRegistry(tools),
                new InMemoryAssistantSessionStore(
                    Options.Create(options),
                    NullLogger<InMemoryAssistantSessionStore>.Instance),
                new StubProviderRegistry(provider),
                new CountingQuota(),
                audit,
                Options.Create(options),
                NullLogger<AssistantOrchestrator>.Instance,
                pending ?? new InMemoryAssistantPendingActionStore()),
            audit);
    }

    // ---------------------------------------------------------------
    // Catálogo de módulos
    // ---------------------------------------------------------------

    [Theory]
    [InlineData("inventory", "inventory")]
    [InlineData("HELPDESK", "helpdesk")]
    [InlineData("fleet-map", "fleet-map")]
    [InlineData("no-existe", "general")]
    [InlineData(null, "general")]
    [InlineData("<script>", "general")]
    public void Catalog_NormalizaModulos(string? input, string expected)
    {
        Assert.Equal(expected, AssistantModuleCatalog.Normalize(input));
    }

    [Fact]
    public void Catalog_PonchesQuedaExcluido()
    {
        Assert.True(AssistantModuleCatalog.IsExcluded("ponches"));
        Assert.True(AssistantModuleCatalog.IsExcluded("unknown", "ponches"));
        Assert.False(AssistantModuleCatalog.IsExcluded("inventory", "inventory"));

        var info = AssistantModuleCatalog.Describe("dashboard", "ponches");
        Assert.Equal("ponches", info.Key);
        Assert.False(info.Available);
    }

    [Fact]
    public void Catalog_TodosLosModulosTienenTituloYProposito()
    {
        foreach (var key in AssistantModuleCatalog.Keys)
        {
            var info = AssistantModuleCatalog.Describe(key);
            Assert.False(string.IsNullOrWhiteSpace(info.Title), key);
            Assert.False(string.IsNullOrWhiteSpace(info.Purpose), key);
        }
    }

    [Theory]
    [InlineData("dashboard", "windows", null, "Windows › Dashboard")]
    [InlineData("dashboard", "android", null, "Android › Dashboard")]
    [InlineData("dashboard", null, null, "Dashboard")]
    [InlineData("reports", "windows", null, "Windows › Reportes")]
    [InlineData("devices", "android", null, "Android › Dispositivos")]
    [InlineData("users", "administration", null, "Configuraciones › Usuarios")]
    [InlineData("helpdesk", "helpdesk", null, "Mesa de ayuda")]
    [InlineData("home", null, "/", "Inicio")]
    [InlineData("inventory", "inventory", "/inventory", "Inventario")]
    [InlineData("inventory", "inventory", "/inventory/assets", "Inventario › Activos tecnológicos")]
    [InlineData("inventory", "inventory", "/inventory/deliveries", "Inventario › Entregas")]
    [InlineData("inventory", "inventory", "/inventory/no-existe", "Inventario")]
    public void Catalog_NombraModuloYPantalla(
        string module,
        string? workspace,
        string? route,
        string expected)
    {
        Assert.Equal(expected, AssistantModuleCatalog.Describe(module, workspace, route).Title);
    }

    [Fact]
    public void Catalog_InventarioEsActivosFijosNoDispositivosMdm()
    {
        var inventory = AssistantModuleCatalog.Describe("inventory", "inventory");

        Assert.Equal("inventory", inventory.Key);
        Assert.Contains("activos fijos", inventory.Purpose);
        Assert.Contains("CK65", inventory.Purpose);
        Assert.Equal("Inventario", inventory.WorkspaceTitle);
    }

    [Fact]
    public void Catalog_EspacioDesconocido_SeTrataComoInicio()
    {
        var info = AssistantModuleCatalog.Describe("dashboard", "global");

        Assert.Null(info.Workspace);
        Assert.Equal("Inicio", info.WorkspaceTitle);
        Assert.Equal("Dashboard", info.Title);
    }

    [Fact]
    public async Task Prompt_NombraModuloYPantalla()
    {
        var provider = new ScriptedProvider("{\"toolCalls\":[],\"answer\":\"ok\"}");
        var (orchestrator, _) = Create(provider, Array.Empty<IAssistantTool>());
        var principal = Principal();

        await orchestrator.ExecuteTurnAsync(
            principal,
            Context(principal, "dashboard", "windows") with { Route = "/dashboard" },
            new AssistantTurnRequest(null, "Hola", "dashboard"));

        var prompt = provider.Requests[0].SystemPrompt;

        Assert.Contains("Módulo actual: Windows › Dashboard (dashboard)", prompt);
        Assert.Contains("(módulo Windows)", prompt);
        Assert.Contains("Inicio, Windows, Android, Mesa de ayuda, Inventario", prompt);
    }

    [Fact]
    public void Descriptor_AppliesTo_RespetaModulos()
    {
        var general = new AssistantToolDescriptor("a", "A", "d", AssistantToolKind.Read, Array.Empty<string>());
        var helpdesk = new AssistantToolDescriptor("b", "B", "d", AssistantToolKind.Read, Array.Empty<string>(), new[] { "helpdesk" });

        Assert.True(general.AppliesTo("inventory"));
        Assert.True(helpdesk.AppliesTo("HELPDESK"));
        Assert.False(helpdesk.AppliesTo("inventory"));
        Assert.False(helpdesk.AppliesTo(null));
    }

    // ---------------------------------------------------------------
    // Prompt según el módulo
    // ---------------------------------------------------------------

    [Fact]
    public async Task Prompt_EnInventario_NoOfreceMesaDeAyudaComoDelModulo()
    {
        var provider = new ScriptedProvider("{\"toolCalls\":[],\"answer\":\"ok\"}");
        var (orchestrator, _) = Create(
            provider,
            new IAssistantTool[]
            {
                ReadTool("helpdesk.overview", "Resumen de mesa de ayuda", "helpdesk"),
                ReadTool("devices.list", "Listar dispositivos", "devices"),
            });

        var principal = Principal();

        await orchestrator.ExecuteTurnAsync(
            principal,
            Context(principal, "inventory", "inventory"),
            new AssistantTurnRequest(null, "¿Qué puedes hacer aquí?", "inventory"));

        var prompt = provider.Requests[0].SystemPrompt;

        Assert.Contains("Módulo actual: Inventario (inventory)", prompt);
        Assert.Contains("MÓDULO ACTUAL: Inventario.", prompt);
        Assert.Contains("no asumas otro", prompt);
        Assert.DoesNotContain("CONSULTAS DE ESTE MÓDULO", prompt);

        var others = prompt.IndexOf("OTRAS CONSULTAS AUTORIZADAS", StringComparison.Ordinal);
        Assert.True(others > 0);
        Assert.True(prompt.IndexOf("- helpdesk.overview:", StringComparison.Ordinal) > others);
    }

    [Fact]
    public async Task Prompt_EnMesaDeAyuda_ListaSusConsultasPrimero()
    {
        var provider = new ScriptedProvider("{\"toolCalls\":[],\"answer\":\"ok\"}");
        var (orchestrator, _) = Create(
            provider,
            new IAssistantTool[]
            {
                ReadTool("helpdesk.overview", "Resumen de mesa de ayuda", "helpdesk"),
                ReadTool("devices.list", "Listar dispositivos", "devices"),
            });

        var principal = Principal();

        await orchestrator.ExecuteTurnAsync(
            principal,
            Context(principal, "helpdesk", "helpdesk"),
            new AssistantTurnRequest(null, "Hola", "helpdesk"));

        var prompt = provider.Requests[0].SystemPrompt;
        var module = prompt.IndexOf("CONSULTAS DE ESTE MÓDULO", StringComparison.Ordinal);
        var others = prompt.IndexOf("OTRAS CONSULTAS AUTORIZADAS", StringComparison.Ordinal);

        Assert.Contains("Módulo actual: Mesa de ayuda (helpdesk)", prompt);
        Assert.True(module > 0 && others > module);
        Assert.InRange(prompt.IndexOf("- helpdesk.overview:", StringComparison.Ordinal), module, others);
        Assert.True(prompt.IndexOf("- devices.list:", StringComparison.Ordinal) > others);
    }

    [Fact]
    public async Task Turno_EnPonches_NoLlamaAlModeloYDerivaAFiorella()
    {
        var provider = new ScriptedProvider("{\"toolCalls\":[],\"answer\":\"no debería\"}");
        var (orchestrator, audit) = Create(provider, Array.Empty<IAssistantTool>());
        var principal = Principal();

        var response = await orchestrator.ExecuteTurnAsync(
            principal,
            Context(principal, "ponches", "ponches"),
            new AssistantTurnRequest(null, "¿Quién ponchó hoy?", "ponches"));

        Assert.Equal(0, provider.Calls);
        Assert.Contains("Fiorella", response.Answer);
        Assert.Contains(audit.Entries, entry => entry.Result == "excluded_module");
    }

    [Fact]
    public async Task Capacidades_IncluyenModuloYLoQueElRolNoPuedeUsar()
    {
        var allowed = ReadTool("devices.list", "Listar dispositivos", "devices");
        var denied = new StubTool(new AssistantToolDescriptor(
            "devices.send_command",
            "Enviar comando",
            "d",
            AssistantToolKind.Action,
            new[] { CommandPermission },
            new[] { "devices" }));

        var (orchestrator, _) = Create(
            new ScriptedProvider(),
            new IAssistantTool[] { allowed, new StubActionTool(denied.Descriptor) });

        var caps = await orchestrator.GetCapabilitiesAsync(Principal(), "fleet-map", "android");

        Assert.Equal("fleet-map", caps.Module!.Key);
        Assert.Equal("Android › Mapa de flota", caps.Module.Title);
        Assert.Equal("Android", caps.Module.WorkspaceTitle);
        Assert.True(caps.Module.Available);
        Assert.NotEmpty(caps.Module.Suggestions);
        Assert.Contains(caps.Tools, tool => tool.Name == "devices.list");
        Assert.Contains(caps.UnauthorizedTools!, tool => tool.Name == "devices.send_command");
    }

    // ---------------------------------------------------------------
    // Acciones con confirmación
    // ---------------------------------------------------------------

    private static StubActionTool CommandAction() =>
        new(new AssistantToolDescriptor(
            "devices.send_command",
            "Enviar comando seguro",
            "d",
            AssistantToolKind.Action,
            new[] { CommandPermission },
            new[] { "devices" }));

    [Fact]
    public async Task Registro_AccionNuncaSeEjecutaPorLaViaDelModelo()
    {
        var action = CommandAction();
        var registry = new AssistantToolRegistry(new IAssistantTool[] { action });
        var principal = Principal(CommandPermission);

        var result = await registry.ExecuteAsync(
            "devices.send_command",
            Context(principal, "devices"),
            new JsonObject { ["device"] = "CK65-01", ["command"] = "PING" });

        Assert.False(result.Success);
        Assert.Equal("confirmation_required", result.ErrorCode);
        Assert.Equal(0, action.ExecuteCount);
        Assert.True(registry.IsAction("devices.send_command"));
        Assert.Contains(registry.Describe(principal), tool => tool.Name == "devices.send_command");
    }

    [Fact]
    public async Task Registro_AccionSinPermiso_NoSePrepara()
    {
        var action = CommandAction();
        var registry = new AssistantToolRegistry(new IAssistantTool[] { action });

        var preview = await registry.PrepareActionAsync(
            "devices.send_command",
            Context(Principal(), "devices"),
            new JsonObject());

        Assert.False(preview.Success);
        Assert.Equal("forbidden", preview.ErrorCode);
        Assert.Equal(0, action.PrepareCount);
    }

    [Fact]
    public void Registro_AccionQueNoImplementaConfirmacion_NoSeRegistra()
    {
        var plain = new StubTool(new AssistantToolDescriptor(
            "devices.lock",
            "Bloquear",
            "d",
            AssistantToolKind.Action,
            Array.Empty<string>()));

        var registry = new AssistantToolRegistry(new IAssistantTool[] { plain });

        Assert.Empty(registry.Describe(Principal()));
        Assert.False(registry.IsAction("devices.lock"));
    }

    [Fact]
    public async Task Turno_ConAccion_QuedaPendienteYNoSeEjecuta()
    {
        var action = CommandAction();
        var provider = new ScriptedProvider(
            "{\"toolCalls\":[{\"tool\":\"devices.send_command\",\"arguments\":{\"device\":\"CK65-01\",\"command\":\"PING\"}}],\"answer\":\"Ya lo envié\"}");

        var (orchestrator, audit) = Create(provider, new IAssistantTool[] { action });
        var principal = Principal(CommandPermission);

        var response = await orchestrator.ExecuteTurnAsync(
            principal,
            Context(principal, "devices"),
            new AssistantTurnRequest(null, "Haz ping a la CK65-01", "devices"));

        Assert.NotNull(response.PendingAction);
        Assert.Equal("devices.send_command", response.PendingAction!.Tool);
        Assert.Contains("Confirmar", response.Answer);
        Assert.DoesNotContain("Ya lo envié", response.Answer);
        Assert.Equal(0, action.ExecuteCount);
        Assert.Equal(1, provider.Calls);
        Assert.Contains(audit.Entries, entry => entry.Action == "assistant.action.proposed" && entry.Result == "pending_confirmation");
    }

    [Fact]
    public async Task Confirmar_EjecutaUnaSolaVez()
    {
        var action = CommandAction();
        var provider = new ScriptedProvider(
            "{\"toolCalls\":[{\"tool\":\"devices.send_command\",\"arguments\":{\"device\":\"CK65-01\",\"command\":\"PING\"}}],\"answer\":\"\"}");

        var (orchestrator, audit) = Create(provider, new IAssistantTool[] { action });
        var principal = Principal(CommandPermission);
        var context = Context(principal, "devices");

        var turn = await orchestrator.ExecuteTurnAsync(
            principal,
            context,
            new AssistantTurnRequest(null, "Haz ping", "devices"));

        var first = await orchestrator.ResolveActionAsync(principal, context, turn.PendingAction!.Id, confirm: true);
        var second = await orchestrator.ResolveActionAsync(principal, context, turn.PendingAction.Id, confirm: true);

        Assert.True(first.Success);
        Assert.Equal("Action", first.Invocation!.Kind);
        Assert.False(second.Success);
        Assert.Equal("action_not_found", second.ErrorCode);
        Assert.Equal(1, action.ExecuteCount);
        Assert.Equal("CK65-01", action.ExecutedArguments!["device"]!.GetValue<string>());
        Assert.Contains(audit.Entries, entry => entry.Action == "assistant.action" && entry.Result == "success");
    }

    [Fact]
    public async Task Cancelar_NoEjecuta()
    {
        var action = CommandAction();
        var provider = new ScriptedProvider(
            "{\"toolCalls\":[{\"tool\":\"devices.send_command\",\"arguments\":{\"device\":\"CK65-01\",\"command\":\"PING\"}}],\"answer\":\"\"}");

        var (orchestrator, audit) = Create(provider, new IAssistantTool[] { action });
        var principal = Principal(CommandPermission);
        var context = Context(principal, "devices");

        var turn = await orchestrator.ExecuteTurnAsync(
            principal,
            context,
            new AssistantTurnRequest(null, "Haz ping", "devices"));

        var outcome = await orchestrator.ResolveActionAsync(principal, context, turn.PendingAction!.Id, confirm: false);

        Assert.True(outcome.Success);
        Assert.Equal("cancelled", outcome.ErrorCode);
        Assert.Equal(0, action.ExecuteCount);
        Assert.Contains(audit.Entries, entry => entry.Action == "assistant.action" && entry.Result == "cancelled");
    }

    [Fact]
    public async Task Confirmar_OtroUsuario_NoPuedeUsarLaAccion()
    {
        var action = CommandAction();
        var provider = new ScriptedProvider(
            "{\"toolCalls\":[{\"tool\":\"devices.send_command\",\"arguments\":{\"device\":\"CK65-01\",\"command\":\"PING\"}}],\"answer\":\"\"}");

        var (orchestrator, _) = Create(provider, new IAssistantTool[] { action });
        var owner = Principal(CommandPermission);

        var turn = await orchestrator.ExecuteTurnAsync(
            owner,
            Context(owner, "devices"),
            new AssistantTurnRequest(null, "Haz ping", "devices"));

        var intruder = owner with { UserId = Guid.NewGuid() };
        var outcome = await orchestrator.ResolveActionAsync(intruder, Context(intruder, "devices"), turn.PendingAction!.Id, confirm: true);

        Assert.False(outcome.Success);
        Assert.Equal("action_not_found", outcome.ErrorCode);
        Assert.Equal(0, action.ExecuteCount);
    }

    [Fact]
    public async Task Confirmar_SiPerdioElPermiso_NoEjecuta()
    {
        var action = CommandAction();
        var provider = new ScriptedProvider(
            "{\"toolCalls\":[{\"tool\":\"devices.send_command\",\"arguments\":{\"device\":\"CK65-01\",\"command\":\"PING\"}}],\"answer\":\"\"}");

        var (orchestrator, _) = Create(provider, new IAssistantTool[] { action });
        var principal = Principal(CommandPermission);

        var turn = await orchestrator.ExecuteTurnAsync(
            principal,
            Context(principal, "devices"),
            new AssistantTurnRequest(null, "Haz ping", "devices"));

        var demoted = principal with { Permissions = Array.Empty<string>() };
        var outcome = await orchestrator.ResolveActionAsync(demoted, Context(demoted, "devices"), turn.PendingAction!.Id, confirm: true);

        Assert.False(outcome.Success);
        Assert.Equal("forbidden", outcome.ErrorCode);
        Assert.Equal(0, action.ExecuteCount);
    }

    [Fact]
    public async Task Turno_AccionInvalida_SeInformaAlModeloYNoQuedaPendiente()
    {
        var action = CommandAction();
        action.PrepareResult = AssistantActionPreview.Fail("invalid_argument", "No encontré ese equipo.");

        var provider = new ScriptedProvider(
            "{\"toolCalls\":[{\"tool\":\"devices.send_command\",\"arguments\":{\"device\":\"X\",\"command\":\"PING\"}}],\"answer\":\"\"}",
            "{\"toolCalls\":[],\"answer\":\"No encontré ese equipo.\"}");

        var (orchestrator, _) = Create(provider, new IAssistantTool[] { action });
        var principal = Principal(CommandPermission);

        var response = await orchestrator.ExecuteTurnAsync(
            principal,
            Context(principal, "devices"),
            new AssistantTurnRequest(null, "Haz ping a X", "devices"));

        Assert.Null(response.PendingAction);
        Assert.Equal(2, provider.Calls);
        Assert.Contains("TOOL_ERROR devices.send_command", provider.Requests[1].Messages.Last().Content);
        Assert.Equal(0, action.ExecuteCount);
    }

    // ---------------------------------------------------------------
    // Almacén de acciones pendientes
    // ---------------------------------------------------------------

    [Fact]
    public void Pendientes_VencenALosCincoMinutos()
    {
        var clock = new SteppingTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
        var store = new InMemoryAssistantPendingActionStore(clock);
        var org = Guid.NewGuid();
        var user = Guid.NewGuid();

        var action = store.Add(org, user, Guid.NewGuid(), "t", "T", "s", "{}");
        clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        Assert.Null(store.Take(org, user, action.Id));
    }

    [Fact]
    public void Pendientes_LimitePorUsuario()
    {
        var store = new InMemoryAssistantPendingActionStore();
        var org = Guid.NewGuid();
        var user = Guid.NewGuid();

        var ids = Enumerable.Range(0, 8)
            .Select(_ => store.Add(org, user, Guid.NewGuid(), "t", "T", "s", "{}").Id)
            .ToList();

        var alive = ids.Count(id => store.Take(org, user, id) is not null);
        Assert.Equal(5, alive);
    }
}

internal sealed class StubActionTool : IAssistantActionTool
{
    public StubActionTool(AssistantToolDescriptor descriptor)
    {
        Descriptor = descriptor;
    }

    public AssistantToolDescriptor Descriptor { get; }

    public AssistantActionPreview? PrepareResult { get; set; }

    public int PrepareCount { get; private set; }

    public int ExecuteCount { get; private set; }

    public JsonObject? ExecutedArguments { get; private set; }

    public Task<AssistantActionPreview> PrepareAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        PrepareCount++;

        return Task.FromResult(
            PrepareResult ??
            AssistantActionPreview.Ready(
                $"enviar {arguments["command"]} a {arguments["device"]}",
                arguments.ToJsonString()));
    }

    public Task<AssistantToolResult> ExecuteAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        ExecuteCount++;
        ExecutedArguments = arguments;
        return Task.FromResult(AssistantToolResult.Ok("Comando enviado."));
    }
}

internal sealed class SteppingTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    public SteppingTimeProvider(DateTimeOffset start)
    {
        _now = start;
    }

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now = _now.Add(by);
}
