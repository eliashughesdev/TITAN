using System.Text.Json.Nodes;
using TitanMDM.Application.Security;

namespace TitanMDM.Application.Assistant;

/// <summary>
/// Clasificación de seguridad de una herramienta del
/// asistente. Solo <see cref="Read"/> puede ejecutarse
/// sin confirmación adicional del usuario.
/// </summary>
public enum AssistantToolKind
{
    /// <summary>
    /// Consulta de solo lectura. No modifica estado.
    /// </summary>
    Read = 0,

    /// <summary>
    /// Acción que modifica estado. Requiere confirmación
    /// explícita del usuario y auditoría antes de habilitarse.
    /// </summary>
    Action = 1,

    /// <summary>
    /// Acción de alto impacto (bloqueo, borrado, cambio de
    /// políticas, ejecución remota). Permanemente deshabilitada
    /// hasta contar con confirmaciones fuertes y auditoría.
    /// </summary>
    Sensitive = 2
}

/// <summary>
/// Identidad verificada del usuario que conversa con el
/// asistente. Se resuelve en el backend a partir del token,
/// nunca a partir del texto del modelo.
/// </summary>
public sealed record AssistantPrincipal(
    Guid OrganizationId,
    Guid UserId,
    string DisplayName,
    string Email,
    bool AssistantEnabled,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions)
{
    public bool HasPermission(string code)
    {
        return Permissions.Contains(
            code,
            StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Contexto de ejecución de una herramienta: quién la
/// ejecuta, con qué alcance de sitio y desde qué módulo.
/// </summary>
public sealed record AssistantToolContext(
    AssistantPrincipal Principal,
    AuthorizationScopeSnapshot Scope,
    IReadOnlyCollection<Guid> AccessibleSiteIds,
    string? Module,
    string? IpAddress = null,
    string? Workspace = null,
    string? Route = null);

/// <summary>
/// Descripción pública de una herramienta. El backend es
/// la única fuente de verdad sobre disponibilidad y permisos.
/// </summary>
public sealed record AssistantToolDescriptor(
    string Name,
    string Title,
    string Description,
    AssistantToolKind Kind,
    IReadOnlyList<string> RequiredPermissions,
    IReadOnlyList<string>? Modules = null,
    bool RequireAnyPermission = false)
{
    /// <summary>
    /// Verdadero si la herramienta pertenece al módulo indicado.
    /// Sin módulos declarados es general (aplica en todos).
    /// </summary>
    public bool AppliesTo(string? module)
    {
        if (Modules is null || Modules.Count == 0)
        {
            return true;
        }

        return module is not null &&
            Modules.Contains(
                module,
                StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Resultado de ejecutar una herramienta. <see cref="DataJson"/>
/// ya viene saneado y truncado hacia el modelo.
/// </summary>
public sealed record AssistantToolResult(
    bool Success,
    string Summary,
    string? DataJson = null,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    AssistantDownload? Download = null)
{
    public static AssistantToolResult Ok(
        string summary,
        string? dataJson = null)
    {
        return new AssistantToolResult(
            true,
            summary,
            dataJson);
    }

    public static AssistantToolResult Fail(
        string errorCode,
        string errorMessage)
    {
        return new AssistantToolResult(
            false,
            errorMessage,
            null,
            errorCode,
            errorMessage);
    }
}

/// <summary>
/// Traza de una invocación de herramienta. Se persiste como
/// historial y se usa para trazabilidad de la sesión.
/// </summary>
public sealed record AssistantToolInvocation(
    string Tool,
    string Kind,
    DateTime StartedAtUtc,
    long DurationMs,
    bool Success,
    string? ErrorCode);

public sealed record AssistantConversationEntry(
    Guid Id,
    string Role,
    string Content,
    DateTime CreatedAtUtc,
    IReadOnlyList<AssistantToolInvocation> ToolInvocations);

public sealed record AssistantConversation(
    Guid Id,
    Guid OrganizationId,
    Guid UserId,
    string Title,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    IReadOnlyList<AssistantConversationEntry> Entries);

public sealed record AssistantConversationSummary(
    Guid Id,
    string Title,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    int MessageCount);

public sealed record AssistantTurnRequest(
    Guid? ConversationId,
    string Message,
    string? Module);

public sealed record AssistantTurnResponse(
    Guid ConversationId,
    string Answer,
    string Provider,
    string Model,
    IReadOnlyList<AssistantToolInvocation> ToolInvocations,
    IReadOnlyList<string> AvailableTools,
    bool Cancelled = false,
    AssistantPendingAction? PendingAction = null,
    IReadOnlyList<AssistantDownload>? Downloads = null);

/// <summary>
/// Archivo que generó una herramienta (p. ej. Excel de entregas). La
/// consola lo descarga por el API con la sesión del usuario.
/// </summary>
public sealed record AssistantDownload(
    string Title,
    string Url,
    string FileName);

/// <summary>
/// Acción propuesta por el asistente que todavía NO se ejecutó.
/// Solo se ejecuta si el usuario la confirma explícitamente
/// (POST actions/{id}/confirm) dentro de su vigencia.
/// </summary>
public sealed record AssistantPendingAction(
    Guid Id,
    string Tool,
    string Title,
    string Summary,
    DateTime ExpiresAtUtc);

/// <summary>
/// Validación previa de una acción: resumen legible para el
/// usuario y argumentos normalizados que se ejecutarán.
/// </summary>
public sealed record AssistantActionPreview(
    bool Success,
    string Summary,
    string? ArgumentsJson = null,
    string? ErrorCode = null)
{
    public static AssistantActionPreview Ready(
        string summary,
        string argumentsJson) =>
        new(true, summary, argumentsJson);

    public static AssistantActionPreview Fail(
        string errorCode,
        string message) =>
        new(false, message, null, errorCode);
}

/// <summary>
/// Resultado de confirmar o cancelar una acción pendiente.
/// </summary>
public sealed record AssistantActionOutcome(
    bool Success,
    string Message,
    string? ErrorCode = null,
    AssistantToolInvocation? Invocation = null);

public sealed record AssistantProviderMessage(
    string Role,
    string Content);

public sealed record AssistantProviderRequest(
    string SystemPrompt,
    IReadOnlyList<AssistantProviderMessage> Messages,
    double Temperature,
    int MaxTokens,
    bool JsonMode,
    string? Model);

public sealed record AssistantProviderResponse(
    string Content,
    string Model,
    string Provider);

public sealed record AssistantProviderStatus(
    string Name,
    bool Enabled,
    bool Available,
    string Model,
    string? Detail = null,
    DateTime? CheckedAtUtc = null,
    long? LatencyMs = null);

public sealed record AssistantCapabilities(
    bool Enabled,
    bool Available,
    string Provider,
    string Model,
    IReadOnlyList<AssistantToolDescriptor> Tools,
    AssistantModuleInfo? Module = null,
    IReadOnlyList<AssistantToolDescriptor>? UnauthorizedTools = null);

/// <summary>
/// Módulo en el que está el usuario, tal como lo conoce Titan:
/// qué es, qué se hace ahí y si Titan atiende en él.
/// </summary>
public sealed record AssistantModuleInfo(
    string Key,
    string Title,
    string Purpose,
    bool Available,
    IReadOnlyList<string> Guide,
    IReadOnlyList<string> Suggestions,
    string? Workspace = null,
    string? WorkspaceTitle = null);
