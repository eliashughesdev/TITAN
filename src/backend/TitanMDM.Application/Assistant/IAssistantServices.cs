using System.Text.Json.Nodes;

namespace TitanMDM.Application.Assistant;

public interface IAssistantTool
{
    AssistantToolDescriptor Descriptor { get; }

    Task<AssistantToolResult> ExecuteAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Herramienta que modifica estado (<see cref="AssistantToolKind.Action"/>).
/// El modelo solo puede PROPONERLA: <see cref="PrepareAsync"/> valida
/// argumentos, permisos y alcance y devuelve un resumen. La ejecución
/// real ocurre únicamente cuando el usuario confirma.
/// </summary>
public interface IAssistantActionTool : IAssistantTool
{
    Task<AssistantActionPreview> PrepareAsync(
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Acciones propuestas pendientes de confirmación. De un solo uso,
/// con vencimiento corto y aisladas por organización y usuario.
/// </summary>
public interface IAssistantPendingActionStore
{
    AssistantPendingAction Add(
        Guid organizationId,
        Guid userId,
        Guid conversationId,
        string tool,
        string title,
        string summary,
        string argumentsJson);

    /// <summary>
    /// Retira la acción (un solo uso). Null si no existe, venció o
    /// pertenece a otro usuario.
    /// </summary>
    StoredAssistantAction? Take(
        Guid organizationId,
        Guid userId,
        Guid actionId);
}

public sealed record StoredAssistantAction(
    AssistantPendingAction Action,
    Guid ConversationId,
    string ArgumentsJson);

public interface IAssistantToolRegistry
{
    /// <summary>
    /// Herramientas que el usuario puede ejecutar según sus
    /// permisos efectivos. Nunca incluye acciones de escritura.
    /// </summary>
    IReadOnlyList<AssistantToolDescriptor> Describe(
        AssistantPrincipal principal);

    /// <summary>
    /// Herramientas registradas que el rol del usuario NO puede usar.
    /// Solo informa al modelo para que explique la negativa; nunca
    /// habilita su ejecución.
    /// </summary>
    IReadOnlyList<AssistantToolDescriptor> DescribeUnauthorized(
        AssistantPrincipal principal) =>
        Array.Empty<AssistantToolDescriptor>();

    /// <summary>
    /// Ejecuta una herramienta revalidando nombre y permisos
    /// en el backend. Una herramienta desconocida o no
    /// autorizada devuelve un resultado fallido, nunca ejecuta.
    /// </summary>
    Task<AssistantToolResult> ExecuteAsync(
        string toolName,
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Verdadero si el nombre corresponde a una acción registrada.
    /// </summary>
    bool IsAction(string toolName) => false;

    /// <summary>
    /// Valida una acción propuesta por el modelo sin ejecutarla.
    /// </summary>
    Task<AssistantActionPreview> PrepareActionAsync(
        string toolName,
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(
            AssistantActionPreview.Fail(
                "tool_not_found",
                "La acción solicitada no existe o no está habilitada."));

    /// <summary>
    /// Ejecuta una acción ya confirmada por el usuario, revalidando
    /// permisos y alcance en ese momento.
    /// </summary>
    Task<AssistantToolResult> ExecuteConfirmedActionAsync(
        string toolName,
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(
            AssistantToolResult.Fail(
                "tool_not_found",
                "La acción solicitada no existe o no está habilitada."));
}

public interface IAssistantSessionStore
{
    AssistantConversation Create(
        Guid organizationId,
        Guid userId,
        Guid conversationId,
        string title);

    AssistantConversation? Get(
        Guid organizationId,
        Guid userId,
        Guid conversationId);

    IReadOnlyList<AssistantConversationSummary> List(
        Guid organizationId,
        Guid userId);

    bool Delete(
        Guid organizationId,
        Guid userId,
        Guid conversationId);

    void Append(
        Guid organizationId,
        Guid userId,
        Guid conversationId,
        AssistantConversationEntry entry);

    int CountActive(
        Guid organizationId,
        Guid userId);
}

public interface IAssistantProvider
{
    string Name { get; }

    Task<AssistantProviderStatus> GetStatusAsync(
        CancellationToken cancellationToken = default);

    Task<AssistantProviderResponse> CompleteAsync(
        AssistantProviderRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Selecciona el proveedor activo (OpenRouter / Ollama)
/// según configuración y disponibilidad, sin exponer
/// credenciales al resto del sistema.
/// </summary>
public interface IAssistantProviderRegistry
{
    Task<IAssistantProvider?> GetActiveAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AssistantProviderStatus>> GetStatusesAsync(
        CancellationToken cancellationToken = default);
}

public interface IAssistantOrchestrator
{
    Task<AssistantCapabilities> GetCapabilitiesAsync(
        AssistantPrincipal principal,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Capacidades para un módulo concreto: herramientas, acciones y
    /// lo que el rol no puede hacer.
    /// </summary>
    Task<AssistantCapabilities> GetCapabilitiesAsync(
        AssistantPrincipal principal,
        string? module,
        string? workspace,
        string? route = null,
        CancellationToken cancellationToken = default) =>
        GetCapabilitiesAsync(principal, cancellationToken);

    Task<AssistantTurnResponse> ExecuteTurnAsync(
        AssistantPrincipal principal,
        AssistantToolContext toolContext,
        AssistantTurnRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Confirma (ejecuta) o cancela una acción pendiente.
    /// </summary>
    Task<AssistantActionOutcome> ResolveActionAsync(
        AssistantPrincipal principal,
        AssistantToolContext toolContext,
        Guid actionId,
        bool confirm,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(
            new AssistantActionOutcome(
                false,
                "Las acciones no están habilitadas.",
                "not_supported"));
}
