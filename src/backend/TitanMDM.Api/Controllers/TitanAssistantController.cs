using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

using TitanMDM.Api.AI.Assistant;
using TitanMDM.Api.Security;
using TitanMDM.Application.Assistant;
using TitanMDM.Application.Security;
using TitanMDM.Infrastructure.Assistant;

namespace TitanMDM.Api.Controllers;

/// <summary>
/// Superficie HTTP del asistente empresarial. Toda ejecución de
/// herramientas se revalida en el backend; el modelo nunca decide
/// permisos ni ejecuta acciones: solo las propone y el usuario las
/// confirma o cancela con los endpoints de actions.
/// </summary>
[ApiController]
[Authorize]
[Route("api/titan-assistant")]
public sealed class TitanAssistantController
    : ControllerBase
{
    private readonly AssistantPrincipalResolver _resolver;
    private readonly IAssistantOrchestrator _orchestrator;
    private readonly IAssistantSessionStore _sessionStore;
    private readonly IScopeAccessService _scopeAccess;
    private readonly IAssistantProviderRegistry _providerRegistry;
    private readonly AssistantOptions _options;

    public TitanAssistantController(
        AssistantPrincipalResolver resolver,
        IAssistantOrchestrator orchestrator,
        IAssistantSessionStore sessionStore,
        IScopeAccessService scopeAccess,
        IAssistantProviderRegistry providerRegistry,
        IOptions<AssistantOptions> options)
    {
        _resolver =
            resolver;

        _orchestrator =
            orchestrator;

        _sessionStore =
            sessionStore;

        _scopeAccess =
            scopeAccess;

        _providerRegistry =
            providerRegistry;

        _options =
            options.Value;
    }

    [HttpGet("providers")]
    [RequirePermission(PermissionCodes.Settings.View)]
    public async Task<IActionResult> GetProviders(
        CancellationToken cancellationToken)
    {
        var statuses =
            await _providerRegistry.GetStatusesAsync(
                cancellationToken);

        return Ok(
            new
            {
                preferredProvider =
                    _options.Provider,
                requestTimeoutSeconds =
                    _options.RequestTimeoutSeconds,
                maxTokens =
                    _options.MaxTokens,
                maxTurnsPerWindow =
                    _options.MaxTurnsPerWindow,
                quotaWindowSeconds =
                    _options.QuotaWindowSeconds,
                providers = statuses
            });
    }

    [HttpGet("capabilities")]
    public async Task<IActionResult> GetCapabilities(
        [FromQuery] string? module,
        [FromQuery] string? workspace,
        [FromQuery] string? route,
        CancellationToken cancellationToken)
    {
        var principal =
            await _resolver.ResolveAsync(
                User,
                cancellationToken);

        if (principal is null)
        {
            return Unauthorized();
        }

        if (!principal.AssistantEnabled)
        {
            return Forbid();
        }

        var capabilities =
            await _orchestrator.GetCapabilitiesAsync(
                principal,
                SanitizeModule(module),
                SanitizeWorkspace(workspace),
                SanitizeRoute(route),
                cancellationToken);

        return Ok(
            capabilities);
    }

    [HttpPost("messages")]
    public async Task<IActionResult> SendMessage(
        [FromBody] AssistantMessageRequest request,
        CancellationToken cancellationToken)
    {
        var principal =
            await _resolver.ResolveAsync(
                User,
                cancellationToken);

        if (principal is null)
        {
            return Unauthorized();
        }

        if (!principal.AssistantEnabled)
        {
            return Forbid();
        }

        var module =
            SanitizeModule(request.Module);

        var toolContext =
            await BuildToolContextAsync(
                principal,
                module,
                request.Workspace,
                request.Route,
                cancellationToken);

        try
        {
            var response =
                await _orchestrator.ExecuteTurnAsync(
                    principal,
                    toolContext,
                    new AssistantTurnRequest(
                        request.ConversationId,
                        request.Message ?? string.Empty,
                        module),
                    cancellationToken);

            return Ok(
                response);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(
                new
                {
                    message =
                        exception.Message
                });
        }
    }

    [HttpPost("actions/{actionId:guid}/confirm")]
    public Task<IActionResult> ConfirmAction(
        Guid actionId,
        [FromBody] AssistantActionRequest? request,
        CancellationToken cancellationToken) =>
        ResolveActionAsync(
            actionId,
            request,
            confirm: true,
            cancellationToken);

    [HttpPost("actions/{actionId:guid}/cancel")]
    public Task<IActionResult> CancelAction(
        Guid actionId,
        [FromBody] AssistantActionRequest? request,
        CancellationToken cancellationToken) =>
        ResolveActionAsync(
            actionId,
            request,
            confirm: false,
            cancellationToken);

    private async Task<IActionResult> ResolveActionAsync(
        Guid actionId,
        AssistantActionRequest? request,
        bool confirm,
        CancellationToken cancellationToken)
    {
        var principal =
            await _resolver.ResolveAsync(
                User,
                cancellationToken);

        if (principal is null)
        {
            return Unauthorized();
        }

        if (!principal.AssistantEnabled)
        {
            return Forbid();
        }

        // Permisos y alcance se recalculan ahora, no al proponer.
        var toolContext =
            await BuildToolContextAsync(
                principal,
                SanitizeModule(request?.Module),
                request?.Workspace,
                request?.Route,
                cancellationToken);

        var outcome =
            await _orchestrator.ResolveActionAsync(
                principal,
                toolContext,
                actionId,
                confirm,
                cancellationToken);

        return outcome.ErrorCode == "action_not_found"
            ? NotFound(outcome)
            : Ok(outcome);
    }

    private async Task<AssistantToolContext> BuildToolContextAsync(
        AssistantPrincipal principal,
        string? module,
        string? workspace,
        string? route,
        CancellationToken cancellationToken)
    {
        var scope =
            await _scopeAccess.GetScopeSnapshotAsync(
                principal.OrganizationId,
                principal.UserId,
                cancellationToken);

        var accessibleSiteIds =
            scope.OrganizationWide
                ? Array.Empty<Guid>()
                : (await _scopeAccess.GetAccessibleSiteIdsAsync(
                        principal.OrganizationId,
                        principal.UserId,
                        cancellationToken))
                    .ToArray();

        return new AssistantToolContext(
            principal,
            scope,
            accessibleSiteIds,
            module,
            HttpContext.Connection
                .RemoteIpAddress
                ?.ToString(),
            SanitizeWorkspace(workspace),
            SanitizeRoute(route));
    }

    [HttpGet("conversations")]
    public async Task<IActionResult> ListConversations(
        CancellationToken cancellationToken)
    {
        var principal =
            await _resolver.ResolveAsync(
                User,
                cancellationToken);

        if (principal is null)
        {
            return Unauthorized();
        }

        if (!principal.AssistantEnabled)
        {
            return Forbid();
        }

        var conversations =
            _sessionStore.List(
                principal.OrganizationId,
                principal.UserId);

        return Ok(
            new
            {
                conversations
            });
    }

    [HttpGet("conversations/{conversationId:guid}")]
    public async Task<IActionResult> GetConversation(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var principal =
            await _resolver.ResolveAsync(
                User,
                cancellationToken);

        if (principal is null)
        {
            return Unauthorized();
        }

        if (!principal.AssistantEnabled)
        {
            return Forbid();
        }

        var conversation =
            _sessionStore.Get(
                principal.OrganizationId,
                principal.UserId,
                conversationId);

        if (conversation is null)
        {
            return NotFound();
        }

        return Ok(
            conversation);
    }

    [HttpDelete("conversations/{conversationId:guid}")]
    public async Task<IActionResult> DeleteConversation(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var principal =
            await _resolver.ResolveAsync(
                User,
                cancellationToken);

        if (principal is null)
        {
            return Unauthorized();
        }

        if (!principal.AssistantEnabled)
        {
            return Forbid();
        }

        var deleted =
            _sessionStore.Delete(
                principal.OrganizationId,
                principal.UserId,
                conversationId);

        if (!deleted)
        {
            return NotFound();
        }

        return NoContent();
    }

    public sealed record AssistantMessageRequest(
        Guid? ConversationId,
        string? Message,
        string? Module,
        string? Workspace = null,
        string? Route = null);

    public sealed record AssistantActionRequest(
        string? Module = null,
        string? Workspace = null,
        string? Route = null);

    private static readonly HashSet<string> KnownWorkspaces =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "windows",
            "android",
            "inventory",
            "helpdesk",
            "administration",
            "ponches",
        };

    /*
     * El espacio de trabajo y la ruta llegan del navegador y se incluyen
     * en el prompt: solo valores conocidos / caracteres de ruta seguros.
     * Los permisos NUNCA se toman del cliente: salen del token.
     */
    private static string? SanitizeWorkspace(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed is not null && KnownWorkspaces.Contains(trimmed)
            ? trimmed.ToLowerInvariant()
            : null;
    }

    /*
     * El módulo llega del navegador: solo claves del catálogo. Uno
     * desconocido se trata como "general".
     */
    private static string SanitizeModule(string? value) =>
        AssistantModuleCatalog.Normalize(value);

    private static string? SanitizeRoute(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) ||
            trimmed.Length > 120 ||
            trimmed[0] != '/' ||
            !trimmed.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_'))
        {
            return null;
        }

        return trimmed;
    }
}
