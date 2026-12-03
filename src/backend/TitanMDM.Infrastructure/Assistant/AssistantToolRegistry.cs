using System.Text.Json.Nodes;
using TitanMDM.Application.Assistant;

namespace TitanMDM.Infrastructure.Assistant;

/// <summary>
/// Registro de herramientas del asistente. Expone herramientas de
/// lectura y acciones cuyos permisos requeridos posee el usuario.
/// Las acciones nunca se ejecutan por la vía del modelo: solo se
/// validan (<see cref="PrepareActionAsync"/>) y se ejecutan tras la
/// confirmación explícita del usuario. Las herramientas
/// <see cref="AssistantToolKind.Sensitive"/> nunca se registran.
/// Nunca usa dispatch por reflexión: el nombre debe existir en el
/// catálogo y pasar la revalidación de permisos en el backend.
/// </summary>
public sealed class AssistantToolRegistry
    : IAssistantToolRegistry
{
    private readonly IReadOnlyDictionary<string, IAssistantTool>
        _tools;

    public AssistantToolRegistry(
        IEnumerable<IAssistantTool> tools)
    {
        _tools =
            tools
                .Where(
                    tool =>
                        tool.Descriptor.Kind ==
                            AssistantToolKind.Read ||
                        (tool.Descriptor.Kind ==
                            AssistantToolKind.Action &&
                         tool is IAssistantActionTool))
                .GroupBy(
                    tool =>
                        tool.Descriptor.Name,
                    StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group =>
                        group.Key,
                    group =>
                        group.First(),
                    StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<AssistantToolDescriptor> Describe(
        AssistantPrincipal principal)
    {
        return _tools
            .Values
            .Where(
                tool =>
                    IsAuthorized(
                        tool.Descriptor,
                        principal))
            .Select(
                tool =>
                    tool.Descriptor)
            .OrderBy(
                descriptor =>
                    descriptor.Name,
                    StringComparer.Ordinal)
            .ToList();
    }

    public IReadOnlyList<AssistantToolDescriptor> DescribeUnauthorized(
        AssistantPrincipal principal)
    {
        return _tools
            .Values
            .Where(
                tool =>
                    !IsAuthorized(
                        tool.Descriptor,
                        principal))
            .Select(
                tool =>
                    tool.Descriptor)
            .OrderBy(
                descriptor =>
                    descriptor.Name,
                    StringComparer.Ordinal)
            .ToList();
    }

    public async Task<AssistantToolResult> ExecuteAsync(
        string toolName,
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        var name =
            toolName
                ?.Trim()
            ?? string.Empty;

        if (!_tools.TryGetValue(
                name,
                out var tool))
        {
            return AssistantToolResult.Fail(
                "tool_not_found",
                "La herramienta solicitada no existe o no está habilitada.");
        }

        if (!IsAuthorized(
                tool.Descriptor,
                context.Principal))
        {
            return AssistantToolResult.Fail(
                "forbidden",
                "No tienes permisos para ejecutar esa herramienta.");
        }

        if (tool.Descriptor.Kind != AssistantToolKind.Read)
        {
            // Una acción jamás se ejecuta sin confirmación del usuario.
            return AssistantToolResult.Fail(
                "confirmation_required",
                "Esa acción requiere la confirmación del usuario.");
        }

        return await tool.ExecuteAsync(
            context,
            arguments,
            cancellationToken);
    }

    public bool IsAction(string toolName)
    {
        return _tools.TryGetValue(
                   toolName?.Trim() ?? string.Empty,
                   out var tool) &&
               tool.Descriptor.Kind == AssistantToolKind.Action;
    }

    public async Task<AssistantActionPreview> PrepareActionAsync(
        string toolName,
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        var action = FindAction(toolName);

        if (action is null)
        {
            return AssistantActionPreview.Fail(
                "tool_not_found",
                "La acción solicitada no existe o no está habilitada.");
        }

        if (!IsAuthorized(action.Descriptor, context.Principal))
        {
            return AssistantActionPreview.Fail(
                "forbidden",
                "Tu rol no tiene permiso para esa acción.");
        }

        return await action.PrepareAsync(
            context,
            arguments,
            cancellationToken);
    }

    public async Task<AssistantToolResult> ExecuteConfirmedActionAsync(
        string toolName,
        AssistantToolContext context,
        JsonObject arguments,
        CancellationToken cancellationToken = default)
    {
        var action = FindAction(toolName);

        if (action is null)
        {
            return AssistantToolResult.Fail(
                "tool_not_found",
                "La acción solicitada no existe o no está habilitada.");
        }

        if (!IsAuthorized(action.Descriptor, context.Principal))
        {
            return AssistantToolResult.Fail(
                "forbidden",
                "Tu rol no tiene permiso para esa acción.");
        }

        // Se revalida todo (argumentos, alcance, existencia) en el
        // momento de ejecutar: pudo cambiar desde la propuesta.
        var preview = await action.PrepareAsync(
            context,
            arguments,
            cancellationToken);

        if (!preview.Success)
        {
            return AssistantToolResult.Fail(
                preview.ErrorCode ?? "invalid_argument",
                preview.Summary);
        }

        return await action.ExecuteAsync(
            context,
            arguments,
            cancellationToken);
    }

    private IAssistantActionTool? FindAction(string? toolName)
    {
        return _tools.TryGetValue(
                   toolName?.Trim() ?? string.Empty,
                   out var tool) &&
               tool.Descriptor.Kind == AssistantToolKind.Action
            ? tool as IAssistantActionTool
            : null;
    }

    private static bool IsAuthorized(
        AssistantToolDescriptor descriptor,
        AssistantPrincipal principal)
    {
        if (!principal.AssistantEnabled)
        {
            return false;
        }

        if (descriptor.RequiredPermissions.Count == 0)
        {
            return true;
        }

        // Igual que la pantalla equivalente: algunas consultas aceptan
        // cualquiera de varios permisos.
        return descriptor.RequireAnyPermission
            ? descriptor.RequiredPermissions.Any(principal.HasPermission)
            : descriptor.RequiredPermissions.All(principal.HasPermission);
    }
}
