using Microsoft.AspNetCore.Mvc;

using TitanMDM.Application.Devices.Agent;
using TitanMDM.Infrastructure.Android.AgentUpdate;

namespace TitanMDM.Api.Controllers;

/// <summary>
/// Actualización remota (OTA) del agente Android. El equipo se autentica
/// con su identidad (X-Titan-Device-Id / X-Titan-Device-Secret).
/// </summary>
[ApiController]
[Route("api/device/agent-update")]
public sealed class DeviceAgentUpdateController : ControllerBase
{
    private readonly IDeviceAuthenticator _authenticator;
    private readonly AndroidAgentUpdateService _updates;

    public DeviceAgentUpdateController(
        IDeviceAuthenticator authenticator,
        AndroidAgentUpdateService updates)
    {
        _authenticator = authenticator;
        _updates = updates;
    }

    /// <summary>Agente más nuevo publicado en el Catálogo (204 si no hay).</summary>
    [HttpGet]
    public async Task<IActionResult> Latest(CancellationToken cancellationToken)
    {
        var deviceId = await AuthenticateAsync(cancellationToken);
        if (deviceId is null)
        {
            return Unauthorized();
        }

        var update = await _updates.GetLatestAsync(deviceId.Value, cancellationToken);
        return update is null ? NoContent() : Ok(update);
    }

    [HttpGet("{packageId:guid}/apk")]
    public async Task<IActionResult> Download(Guid packageId, CancellationToken cancellationToken)
    {
        var deviceId = await AuthenticateAsync(cancellationToken);
        if (deviceId is null)
        {
            return Unauthorized();
        }

        var path = await _updates.GetApkPathAsync(deviceId.Value, packageId, cancellationToken);
        return path is null
            ? NotFound()
            : PhysicalFile(path, "application/vnd.android.package-archive", "titanmdm-agent.apk");
    }

    private async Task<Guid?> AuthenticateAsync(CancellationToken cancellationToken)
    {
        if (!Request.Headers.TryGetValue("X-Titan-Device-Id", out var idValue) ||
            !Guid.TryParse(idValue, out var deviceId) ||
            !Request.Headers.TryGetValue("X-Titan-Device-Secret", out var secret) ||
            string.IsNullOrWhiteSpace(secret))
        {
            return null;
        }

        await _authenticator.AuthenticateAsync(deviceId, secret!, cancellationToken);
        return deviceId;
    }
}
