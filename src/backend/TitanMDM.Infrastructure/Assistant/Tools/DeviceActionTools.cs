using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.EntityFrameworkCore;

using TitanMDM.Application.Assistant;
using TitanMDM.Application.Commands;
using TitanMDM.Application.Location;
using TitanMDM.Application.Security;
using TitanMDM.Domain.Enums;
using TitanMDM.Infrastructure.Persistence;

namespace TitanMDM.Infrastructure.Assistant.Tools;

/// <summary>
/// Equipo resuelto para una herramienta del asistente, siempre
/// dentro de la organización y del alcance de sitios del usuario.
/// </summary>
public sealed record AssistantDeviceRef(
    Guid Id,
    string Name,
    string SerialNumber,
    DevicePlatform Platform,
    string? Model);

/// <summary>
/// Resuelve un equipo a partir de lo que escribe el usuario: id,
/// número de serie, nombre o alias. Nunca sale del alcance del
/// usuario y, si hay varias coincidencias, no elige por él.
/// </summary>
public sealed class AssistantDeviceResolver
{
    private const int MaxCandidates = 5;

    private readonly TitanMdmDbContext _db;
    private readonly IScopeAccessService _scopeAccess;

    public AssistantDeviceResolver(
        TitanMdmDbContext db,
        IScopeAccessService scopeAccess)
    {
        _db = db;
        _scopeAccess = scopeAccess;
    }

    public async Task<(AssistantDeviceRef? Device, string? Error)> ResolveAsync(
        AssistantToolContext context,
        string? reference,
        CancellationToken cancellationToken)
    {
        var text = reference?.Trim();

        if (string.IsNullOrEmpty(text))
        {
            return (null, "Indica el equipo (nombre, número de serie o identificador).");
        }

        if (text.Length > 120)
        {
            text = text[..120];
        }

        var principal = context.Principal;

        var query = _db.Devices
            .AsNoTracking()
            .Where(device =>
                device.OrganizationId == principal.OrganizationId &&
                !device.IsDeleted);

        if (!context.Scope.OrganizationWide)
        {
            var sites = context.AccessibleSiteIds.ToList();

            query = query.Where(device =>
                device.SiteId.HasValue &&
                sites.Contains(device.SiteId.Value));
        }

        List<AssistantDeviceRef> matches;

        if (Guid.TryParse(text, out var id))
        {
            matches = await Project(query.Where(device => device.Id == id))
                .Take(1)
                .ToListAsync(cancellationToken);
        }
        else
        {
            // Coincidencia exacta primero (serie, nombre, alias); si no
            // hay, búsqueda parcial.
            matches = await Project(query.Where(device =>
                    device.SerialNumber == text ||
                    device.DeviceName == text ||
                    device.Alias == text))
                .Take(MaxCandidates + 1)
                .ToListAsync(cancellationToken);

            if (matches.Count == 0)
            {
                matches = await Project(query.Where(device =>
                        device.SerialNumber.Contains(text) ||
                        device.DeviceName.Contains(text) ||
                        (device.Alias != null && device.Alias.Contains(text))))
                    .Take(MaxCandidates + 1)
                    .ToListAsync(cancellationToken);
            }
        }

        if (matches.Count == 0)
        {
            return (null, $"No encontré ningún equipo «{text}» dentro de tu alcance.");
        }

        if (matches.Count > 1)
        {
            var names = string.Join(
                ", ",
                matches
                    .Take(MaxCandidates)
                    .Select(device => $"{device.Name} (serie {device.SerialNumber})"));

            return (null, $"Hay varios equipos que coinciden con «{text}»: {names}. Indica cuál, por ejemplo con su número de serie.");
        }

        var match = matches[0];

        if (!await _scopeAccess.CanAccessDeviceAsync(
                principal.OrganizationId,
                principal.UserId,
                match.Id,
                cancellationToken))
        {
            return (null, "Ese equipo no está dentro de tu alcance.");
        }

        return (match, null);
    }

    private static IQueryable<AssistantDeviceRef> Project(
        IQueryable<TitanMDM.Domain.Entities.Device> query) =>
        query.Select(device => new AssistantDeviceRef(
            device.Id,
            device.Alias ?? device.DeviceName,
            device.SerialNumber,
            device.Platform,
            device.Model));
}

/// <summary>
/// Última ubicación conocida de un equipo (lectura).
/// </summary>
public sealed class DeviceLocationTool
    : AssistantToolBase
{
    private readonly AssistantDeviceResolver _resolver;
    private readonly IDeviceLocationService _locations;

    public DeviceLocationTool(
        AssistantDeviceResolver resolver,
        IDeviceLocationService locations)
    {
        _resolver = resolver;
        _locations = locations;
    }

    public override AssistantToolDescriptor Descriptor =>
        new(
            "devices.location",
            "Última ubicación de un equipo",
            "Devuelve la última ubicación reportada por un equipo (coordenadas, precisión, origen y hora). Argumento: device (nombre, número de serie o id).",
            AssistantToolKind.Read,
            new[]
            {
                PermissionCodes.Geofencing.View
            },
            AssistantToolModules.DeviceActions);

    public override async Task<AssistantToolResult> ExecuteAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        var (device, error) = await _resolver.ResolveAsync(
            context,
            ReadString(arguments, "device") ?? ReadString(arguments, "deviceId"),
            cancellationToken);

        if (device is null)
        {
            return AssistantToolResult.Fail("invalid_argument", error!);
        }

        var latest = await _locations.GetLatestAsync(
            context.Principal.OrganizationId,
            device.Id,
            cancellationToken);

        if (latest is null)
        {
            return AssistantToolResult.Ok(
                $"{device.Name} todavía no ha reportado ubicación.",
                AssistantDataSanitizer.WrapUntrustedData(
                    "devices.location",
                    AssistantDataSanitizer.ToCompactJson(
                        new { device = device.Name, device.SerialNumber, location = (object?)null },
                        1000)));
        }

        return AssistantToolResult.Ok(
            $"Última ubicación de {device.Name}.",
            AssistantDataSanitizer.WrapUntrustedData(
                "devices.location",
                AssistantDataSanitizer.ToCompactJson(
                    new { device = device.Name, device.SerialNumber, location = latest },
                    2000)));
    }
}

/// <summary>
/// Base de las acciones sobre un equipo: resuelve el equipo dentro
/// del alcance, valida la plataforma y crea el comando por el mismo
/// servicio que usa la consola. La acción solo se ejecuta tras la
/// confirmación del usuario.
/// </summary>
public abstract class DeviceCommandActionToolBase
    : AssistantToolBase, IAssistantActionTool
{
    private readonly AssistantDeviceResolver _resolver;
    private readonly IDeviceCommandService _commands;

    protected DeviceCommandActionToolBase(
        AssistantDeviceResolver resolver,
        IDeviceCommandService commands)
    {
        _resolver = resolver;
        _commands = commands;
    }

    protected sealed record PlannedCommand(
        string CommandType,
        string Label,
        string PayloadJson,
        int ExpirationMinutes);

    /// <summary>
    /// Traduce los argumentos al comando concreto, o devuelve un error.
    /// </summary>
    protected abstract (PlannedCommand? Command, string? Error) Plan(
        JsonObject arguments,
        AssistantDeviceRef device);

    public async Task<AssistantActionPreview> PrepareAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        var (device, error) = await _resolver.ResolveAsync(
            context,
            ReadString(arguments, "device") ?? ReadString(arguments, "deviceId"),
            cancellationToken);

        if (device is null)
        {
            return AssistantActionPreview.Fail("invalid_argument", error!);
        }

        var (command, planError) = Plan(arguments, device);

        if (command is null)
        {
            return AssistantActionPreview.Fail("invalid_argument", planError!);
        }

        var normalized = new JsonObject
        {
            ["device"] = device.Id.ToString(),
        };

        foreach (var pair in arguments)
        {
            if (pair.Key is not ("device" or "deviceId"))
            {
                normalized[pair.Key] = pair.Value?.DeepClone();
            }
        }

        var platform = device.Platform switch
        {
            DevicePlatform.Android => "Android",
            DevicePlatform.Windows => "Windows",
            _ => "plataforma desconocida",
        };

        return AssistantActionPreview.Ready(
            $"{command.Label} en {device.Name} (serie {device.SerialNumber}, {platform})",
            normalized.ToJsonString());
    }

    public override async Task<AssistantToolResult> ExecuteAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        var (device, error) = await _resolver.ResolveAsync(
            context,
            ReadString(arguments, "device") ?? ReadString(arguments, "deviceId"),
            cancellationToken);

        if (device is null)
        {
            return AssistantToolResult.Fail("invalid_argument", error!);
        }

        var (command, planError) = Plan(arguments, device);

        if (command is null)
        {
            return AssistantToolResult.Fail("invalid_argument", planError!);
        }

        try
        {
            var created = await _commands.CreateAsync(
                context.Principal.OrganizationId,
                context.Principal.UserId,
                new CreateDeviceCommandRequest(
                    device.Id,
                    command.CommandType,
                    command.PayloadJson,
                    command.ExpirationMinutes),
                cancellationToken);

            return AssistantToolResult.Ok(
                $"Listo: {command.Label} enviado a {device.Name}. El equipo lo ejecutará en su próxima conexión; puedes seguirlo en el historial de comandos del equipo.",
                AssistantDataSanitizer.ToCompactJson(
                    new { commandId = created.Id, created.CommandType, created.Status },
                    500));
        }
        catch (DeviceCommandException exception)
        {
            return AssistantToolResult.Fail(
                exception.Code.ToLowerInvariant(),
                exception.Message);
        }
    }
}

/// <summary>
/// Comandos seguros (no destructivos) sobre un equipo.
/// </summary>
public sealed class DeviceSendCommandTool
    : DeviceCommandActionToolBase
{
    private sealed record Allowed(
        string Label,
        bool AndroidOnly);

    // Solo comandos de diagnóstico o localización: nada que bloquee,
    // borre, reinicie o ejecute código en el equipo.
    private static readonly Dictionary<string, Allowed> Commands =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["PING"] = new("Comprobar conexión (ping)", false),
            ["DEVICE_INFO"] = new("Actualizar información del equipo", false),
            ["APP_INVENTORY"] = new("Actualizar inventario de apps", false),
            ["COMPLIANCE_CHECK"] = new("Revisar cumplimiento", false),
            ["SECURITY_STATUS"] = new("Actualizar estado de seguridad", false),
            ["PLAY_ALARM"] = new("Hacer sonar la alarma", true),
        };

    public DeviceSendCommandTool(
        AssistantDeviceResolver resolver,
        IDeviceCommandService commands)
        : base(resolver, commands)
    {
    }

    public override AssistantToolDescriptor Descriptor =>
        new(
            "devices.send_command",
            "Enviar comando seguro a un equipo",
            "Propone enviar un comando no destructivo a un equipo. Argumentos: device (nombre, serie o id) y command: PING, DEVICE_INFO, APP_INVENTORY, COMPLIANCE_CHECK, SECURITY_STATUS o PLAY_ALARM (solo Android, hace sonar el equipo para encontrarlo).",
            AssistantToolKind.Action,
            new[]
            {
                PermissionCodes.Devices.Commands
            },
            AssistantToolModules.DeviceActions);

    protected override (PlannedCommand? Command, string? Error) Plan(
        JsonObject arguments,
        AssistantDeviceRef device)
    {
        var requested = ReadString(arguments, "command");

        if (requested is null ||
            !Commands.TryGetValue(requested, out var allowed))
        {
            return (null, "Ese comando no está disponible desde Titan. Permitidos: " +
                string.Join(", ", Commands.Keys) + ".");
        }

        if (allowed.AndroidOnly &&
            device.Platform != DevicePlatform.Android)
        {
            return (null, $"«{allowed.Label}» solo está disponible para equipos Android.");
        }

        var type = requested.Trim().ToUpperInvariant();

        var payload = type == "PLAY_ALARM"
            ? JsonSerializer.Serialize(new { durationSeconds = 30, volume = "max", vibrate = true })
            : "{}";

        return (new PlannedCommand(type, allowed.Label, payload, 30), null);
    }
}

/// <summary>
/// Pide a un equipo que reporte su ubicación ahora.
/// </summary>
public sealed class DeviceRequestLocationTool
    : DeviceCommandActionToolBase
{
    public DeviceRequestLocationTool(
        AssistantDeviceResolver resolver,
        IDeviceCommandService commands)
        : base(resolver, commands)
    {
    }

    public override AssistantToolDescriptor Descriptor =>
        new(
            "devices.request_location",
            "Pedir ubicación actual a un equipo",
            "Propone pedir a un equipo que reporte su ubicación en este momento. Argumento: device (nombre, serie o id).",
            AssistantToolKind.Action,
            new[]
            {
                PermissionCodes.Geofencing.Manage
            },
            AssistantToolModules.DeviceActions);

    protected override (PlannedCommand? Command, string? Error) Plan(
        JsonObject arguments,
        AssistantDeviceRef device) =>
        (new PlannedCommand("LOCATION_REQUEST", "Pedir ubicación actual", "{}", 60), null);
}
