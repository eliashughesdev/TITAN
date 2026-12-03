using System.Text.Json.Nodes;

using Microsoft.EntityFrameworkCore;

using TitanMDM.Application.Assistant;
using TitanMDM.Application.Commands;
using TitanMDM.Application.Location;
using TitanMDM.Application.Security;
using TitanMDM.Domain.Entities;
using TitanMDM.Domain.Enums;
using TitanMDM.Infrastructure.Assistant;
using TitanMDM.Infrastructure.Assistant.Tools;
using TitanMDM.Infrastructure.Commands;
using TitanMDM.Infrastructure.Persistence;

namespace TitanMDM.IntegrationTests.Assistant;

/// <summary>
/// Herramientas de equipos de Titan contra la base en memoria: el
/// equipo se resuelve dentro del alcance, solo se permiten comandos
/// no destructivos y el comando se crea con el servicio de la consola.
/// </summary>
public sealed class DeviceAssistantActionToolTests
{
    private static readonly Guid Org = Guid.NewGuid();
    private static readonly Guid User = Guid.NewGuid();

    private static TitanMdmDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<TitanMdmDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options);

    private static AssistantToolContext Context(
        bool organizationWide = true,
        params Guid[] sites) =>
        new(
            new AssistantPrincipal(
                Org,
                User,
                "Operador",
                "op@example.com",
                true,
                new[] { "Operator" },
                new[] { PermissionCodes.Devices.Commands, PermissionCodes.Geofencing.View, PermissionCodes.Geofencing.Manage }),
            new AuthorizationScopeSnapshot(organizationWide, sites),
            sites,
            "devices");

    private static Device AddDevice(
        TitanMdmDbContext db,
        string name,
        string serial,
        DevicePlatform platform,
        Guid? siteId = null,
        Guid? organizationId = null)
    {
        var device = new Device(organizationId ?? Org, name, platform, serial);

        if (siteId.HasValue)
        {
            device.AssignSite(siteId);
        }

        db.Devices.Add(device);
        db.SaveChanges();
        return device;
    }

    private static (DeviceSendCommandTool Send, DeviceRequestLocationTool Locate, AssistantDeviceResolver Resolver) Tools(
        TitanMdmDbContext db,
        IScopeAccessService? scope = null)
    {
        var resolver = new AssistantDeviceResolver(db, scope ?? new AllowAllScope());
        var commands = new DeviceCommandService(db, new NullNotifier());

        return (
            new DeviceSendCommandTool(resolver, commands),
            new DeviceRequestLocationTool(resolver, commands),
            resolver);
    }

    [Fact]
    public async Task Resolver_EncuentraPorSerieNombreOId()
    {
        using var db = CreateDb();
        var ck65 = AddDevice(db, "CK65 Almacen", "21234B0001", DevicePlatform.Android);
        var (_, _, resolver) = Tools(db);

        Assert.Equal(ck65.Id, (await resolver.ResolveAsync(Context(), "21234B0001", default)).Device!.Id);
        Assert.Equal(ck65.Id, (await resolver.ResolveAsync(Context(), "CK65 Almacen", default)).Device!.Id);
        Assert.Equal(ck65.Id, (await resolver.ResolveAsync(Context(), ck65.Id.ToString(), default)).Device!.Id);
        Assert.Equal(ck65.Id, (await resolver.ResolveAsync(Context(), "Almacen", default)).Device!.Id);
    }

    [Fact]
    public async Task Resolver_NoEligeSiHayVariasCoincidencias()
    {
        using var db = CreateDb();
        AddDevice(db, "CK65 Almacen 1", "SER-1", DevicePlatform.Android);
        AddDevice(db, "CK65 Almacen 2", "SER-2", DevicePlatform.Android);
        var (_, _, resolver) = Tools(db);

        var (device, error) = await resolver.ResolveAsync(Context(), "CK65", default);

        Assert.Null(device);
        Assert.Contains("varios equipos", error);
        Assert.Contains("SER-1", error);
    }

    [Fact]
    public async Task Resolver_NoSaleDeLaOrganizacionNiDelAlcance()
    {
        using var db = CreateDb();
        var siteA = Guid.NewGuid();
        var siteB = Guid.NewGuid();
        AddDevice(db, "Otro tenant", "FOREIGN-1", DevicePlatform.Android, organizationId: Guid.NewGuid());
        AddDevice(db, "CK65 Sitio B", "SITE-B-1", DevicePlatform.Android, siteB);
        var (_, _, resolver) = Tools(db);

        Assert.Null((await resolver.ResolveAsync(Context(), "FOREIGN-1", default)).Device);
        Assert.Null((await resolver.ResolveAsync(Context(false, siteA), "SITE-B-1", default)).Device);
        Assert.NotNull((await resolver.ResolveAsync(Context(false, siteB), "SITE-B-1", default)).Device);
    }

    [Fact]
    public async Task Resolver_RespetaElChequeoDeAlcanceDelEquipo()
    {
        using var db = CreateDb();
        AddDevice(db, "CK65", "DENIED-1", DevicePlatform.Android);
        var (_, _, resolver) = Tools(db, new DenyDevicesScope());

        var (device, error) = await resolver.ResolveAsync(Context(), "DENIED-1", default);

        Assert.Null(device);
        Assert.Contains("alcance", error);
    }

    [Fact]
    public async Task EnviarComando_PreparaSinCrearComando()
    {
        using var db = CreateDb();
        AddDevice(db, "CK65 Almacen", "SER-1", DevicePlatform.Android);
        var (send, _, _) = Tools(db);

        var preview = await send.PrepareAsync(
            Context(),
            new JsonObject { ["device"] = "SER-1", ["command"] = "PLAY_ALARM" });

        Assert.True(preview.Success);
        Assert.Contains("Hacer sonar la alarma", preview.Summary);
        Assert.Contains("SER-1", preview.Summary);
        Assert.Equal(0, await db.DeviceCommands.CountAsync());
    }

    [Theory]
    [InlineData("WIPE")]
    [InlineData("LOCK_DEVICE")]
    [InlineData("SCRIPT_EXECUTE")]
    [InlineData("RESTART_DEVICE")]
    [InlineData("LOST_MODE_ENABLE")]
    [InlineData(null)]
    public async Task EnviarComando_RechazaComandosNoPermitidos(string? command)
    {
        using var db = CreateDb();
        AddDevice(db, "PC-01", "SER-1", DevicePlatform.Windows);
        var (send, _, _) = Tools(db);

        var arguments = new JsonObject { ["device"] = "SER-1" };
        if (command is not null)
        {
            arguments["command"] = command;
        }

        var preview = await send.PrepareAsync(Context(), arguments);
        var executed = await send.ExecuteAsync(Context(), arguments);

        Assert.False(preview.Success);
        Assert.False(executed.Success);
        Assert.Equal(0, await db.DeviceCommands.CountAsync());
    }

    [Fact]
    public async Task EnviarComando_AlarmaSoloEnAndroid()
    {
        using var db = CreateDb();
        AddDevice(db, "PC-01", "SER-W", DevicePlatform.Windows);
        var (send, _, _) = Tools(db);

        var preview = await send.PrepareAsync(
            Context(),
            new JsonObject { ["device"] = "SER-W", ["command"] = "PLAY_ALARM" });

        Assert.False(preview.Success);
        Assert.Contains("Android", preview.Summary);
    }

    [Fact]
    public async Task EnviarComando_AlConfirmar_CreaElComandoEnCola()
    {
        using var db = CreateDb();
        var device = AddDevice(db, "CK65 Almacen", "SER-1", DevicePlatform.Android);
        var (send, _, _) = Tools(db);

        var result = await send.ExecuteAsync(
            Context(),
            new JsonObject { ["device"] = device.Id.ToString(), ["command"] = "ping" });

        Assert.True(result.Success, result.ErrorMessage);
        var command = await db.DeviceCommands.SingleAsync();
        Assert.Equal(device.Id, command.DeviceId);
        Assert.Equal("PING", command.CommandType);
        Assert.Equal(User, command.CreatedByUserId);
    }

    [Fact]
    public async Task PedirUbicacion_CreaLocationRequest()
    {
        using var db = CreateDb();
        AddDevice(db, "CK65 Almacen", "SER-1", DevicePlatform.Android);
        var (_, locate, _) = Tools(db);

        var preview = await locate.PrepareAsync(Context(), new JsonObject { ["device"] = "SER-1" });
        var result = await locate.ExecuteAsync(Context(), new JsonObject { ["device"] = "SER-1" });

        Assert.True(preview.Success);
        Assert.True(result.Success);
        Assert.Equal("LOCATION_REQUEST", (await db.DeviceCommands.SingleAsync()).CommandType);
    }

    [Fact]
    public async Task FlujoCompleto_ConRegistroReal_SoloCreaComandoAlConfirmar()
    {
        using var db = CreateDb();
        AddDevice(db, "CK65 Almacen", "SER-1", DevicePlatform.Android);
        var (send, locate, _) = Tools(db);
        var registry = new AssistantToolRegistry(new IAssistantTool[] { send, locate });
        var arguments = new JsonObject { ["device"] = "SER-1", ["command"] = "PING" };

        var direct = await registry.ExecuteAsync("devices.send_command", Context(), arguments);
        Assert.Equal("confirmation_required", direct.ErrorCode);
        Assert.Equal(0, await db.DeviceCommands.CountAsync());

        var confirmed = await registry.ExecuteConfirmedActionAsync("devices.send_command", Context(), arguments);
        Assert.True(confirmed.Success, confirmed.ErrorMessage);
        Assert.Equal(1, await db.DeviceCommands.CountAsync());
    }

    [Fact]
    public async Task Ubicacion_DevuelveLaUltimaConocida()
    {
        using var db = CreateDb();
        var device = AddDevice(db, "CK65 Almacen", "SER-1", DevicePlatform.Android);
        var resolver = new AssistantDeviceResolver(db, new AllowAllScope());
        var locations = new FakeLocations(new DeviceLocationDto(
            Guid.NewGuid(), device.Id, 18.4861, -69.9312, 12, null, null, "gps",
            new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 12, 3, 12, 0, 5, DateTimeKind.Utc)));

        var tool = new DeviceLocationTool(resolver, locations);
        var result = await tool.ExecuteAsync(Context(), new JsonObject { ["device"] = "SER-1" });

        Assert.True(result.Success);
        Assert.Contains("18.4861", result.DataJson);
        Assert.Contains("BEGIN_UNTRUSTED_TOOL_DATA", result.DataJson);
    }

    private sealed class AllowAllScope : IScopeAccessService
    {
        public Task<bool> HasOrganizationScopeAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<IReadOnlyCollection<Guid>> GetAccessibleSiteIdsAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyCollection<Guid>>(Array.Empty<Guid>());
        public Task<AuthorizationScopeSnapshot> GetScopeSnapshotAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken = default) => Task.FromResult(new AuthorizationScopeSnapshot(true, Array.Empty<Guid>()));
        public Task<bool> CanAccessSiteAsync(Guid organizationId, Guid userId, Guid siteId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> CanAccessDeviceAsync(Guid organizationId, Guid userId, Guid deviceId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> CanAccessTicketAsync(Guid organizationId, Guid userId, Guid ticketId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class DenyDevicesScope : IScopeAccessService
    {
        public Task<bool> HasOrganizationScopeAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<IReadOnlyCollection<Guid>> GetAccessibleSiteIdsAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyCollection<Guid>>(Array.Empty<Guid>());
        public Task<AuthorizationScopeSnapshot> GetScopeSnapshotAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken = default) => Task.FromResult(new AuthorizationScopeSnapshot(true, Array.Empty<Guid>()));
        public Task<bool> CanAccessSiteAsync(Guid organizationId, Guid userId, Guid siteId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> CanAccessDeviceAsync(Guid organizationId, Guid userId, Guid deviceId, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<bool> CanAccessTicketAsync(Guid organizationId, Guid userId, Guid ticketId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class NullNotifier : IDeviceCommandNotifier
    {
        public Task NotifyAvailableAsync(Guid deviceId, Guid commandId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task NotifyUpdatedAsync(DeviceCommandDto command, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeLocations : IDeviceLocationService
    {
        private readonly DeviceLocationDto _latest;

        public FakeLocations(DeviceLocationDto latest) => _latest = latest;

        public Task<DeviceLocationDto?> GetLatestAsync(Guid organizationId, Guid deviceId, CancellationToken cancellationToken = default) =>
            Task.FromResult<DeviceLocationDto?>(deviceId == _latest.DeviceId ? _latest : null);

        public Task ProcessLocationAsync(Guid deviceId, string resultJson, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyCollection<DeviceLocationDto>> GetHistoryAsync(Guid organizationId, Guid deviceId, int limit, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyCollection<FleetLocationDto>> GetFleetLocationsAsync(Guid organizationId, FleetLocationFilters filters, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LocationReportingPolicyDto?> GetReportingPolicyAsync(Guid organizationId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LocationReportingPolicyDto> UpdateReportingPolicyAsync(Guid organizationId, UpdateReportingPolicyRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task PurgeOldLocationsAsync(Guid organizationId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyCollection<GeofenceDto>> GetGeofencesAsync(Guid organizationId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyCollection<DeviceGeofenceDto>> GetDeviceGeofencesAsync(Guid deviceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<GeofenceDto> CreateGeofenceAsync(Guid organizationId, CreateGeofenceRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteGeofenceAsync(Guid organizationId, Guid geofenceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AssignDevicesAsync(Guid organizationId, Guid geofenceId, IReadOnlyCollection<Guid> deviceIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
