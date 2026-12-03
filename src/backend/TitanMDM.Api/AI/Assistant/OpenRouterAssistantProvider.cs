using System.Diagnostics;

using Microsoft.Extensions.Options;

using TitanMDM.Application.Assistant;

namespace TitanMDM.Api.AI.Assistant;

/// <summary>
/// Adaptador de proveedor basado en el cliente OpenRouter
/// existente. No duplica el transporte HTTP ni maneja la API
/// key: reutiliza <see cref="IOpenRouterAiService"/>.
/// </summary>
public sealed class OpenRouterAssistantProvider
    : IAssistantProvider
{
    private readonly IOpenRouterAiService _ai;
    private readonly OpenRouterOptions _options;

    public OpenRouterAssistantProvider(
        IOpenRouterAiService ai,
        IOptions<OpenRouterOptions> options)
    {
        _ai =
            ai;

        _options =
            options.Value;
    }

    public string Name =>
        "OpenRouter";

    public async Task<AssistantProviderStatus> GetStatusAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken
            .ThrowIfCancellationRequested();

        var enabled =
            _options.Enabled &&
            _options.EnableAssistant;

        if (!enabled || !_ai.IsEnabled)
        {
            return new AssistantProviderStatus(
                Name,
                enabled,
                false,
                _options.ResolveAssistantModel(),
                enabled
                    ? "OpenRouter no tiene una credencial configurada en el servidor."
                    : "OpenRouter deshabilitado por configuración.",
                DateTime.UtcNow,
                0);
        }

        var stopwatch =
            Stopwatch.StartNew();
        var available =
            await _ai.CheckHealthAsync(
                cancellationToken);
        stopwatch.Stop();

        return new AssistantProviderStatus(
            Name,
            true,
            available,
            _options.ResolveAssistantModel(),
            available
                ? null
                : "OpenRouter no respondió a la verificación de conectividad.",
            DateTime.UtcNow,
            stopwatch.ElapsedMilliseconds);
    }

    /// <summary>
    /// Tiempo máximo para el modelo principal antes de pasar al modelo
    /// de respaldo. Los modelos gratuitos grandes a veces no responden o
    /// devuelven 429; sin respaldo, Titan se quedaba sin contestar.
    /// </summary>
    public static readonly TimeSpan PrimaryAttemptBudget =
        TimeSpan.FromSeconds(40);

    public async Task<AssistantProviderResponse> CompleteAsync(
        AssistantProviderRequest request,
        CancellationToken cancellationToken = default)
    {
        var primary =
            string.IsNullOrWhiteSpace(
                request.Model)
                ? _options.ResolveAssistantModel()
                : request.Model;

        var fallback =
            FallbackModel(primary);

        if (fallback is null)
        {
            return await CompleteWithAsync(
                primary,
                request,
                cancellationToken);
        }

        using var attempt =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);

        attempt.CancelAfter(
            PrimaryAttemptBudget);

        try
        {
            var response =
                await CompleteWithAsync(
                    primary,
                    request,
                    attempt.Token);

            if (!string.IsNullOrWhiteSpace(
                    response.Content))
            {
                return response;
            }
        }
        catch (Exception exception)
            when (!cancellationToken.IsCancellationRequested &&
                  exception is OperationCanceledException
                      or OpenRouterUnavailableException
                      or HttpRequestException)
        {
            // Se intenta con el modelo de respaldo.
        }

        return await CompleteWithAsync(
            fallback,
            request,
            cancellationToken);
    }

    /// <summary>
    /// Modelo de respaldo: el modelo general de OpenRouter (por defecto
    /// "openrouter/free", que elige un modelo gratuito disponible), si es
    /// distinto del principal.
    /// </summary>
    public string? FallbackModel(string primary)
    {
        var candidate =
            _options.Model?.Trim();

        return string.IsNullOrWhiteSpace(candidate) ||
               string.Equals(candidate, primary, StringComparison.OrdinalIgnoreCase)
            ? null
            : candidate;
    }

    private async Task<AssistantProviderResponse> CompleteWithAsync(
        string model,
        AssistantProviderRequest request,
        CancellationToken cancellationToken)
    {
        var content =
            await _ai.CompleteAsync(
                new OpenRouterRequest(
                    request.SystemPrompt,
                    Flatten(request.Messages),
                    model,
                    request.JsonMode,
                    request.Temperature,
                    request.MaxTokens),
                cancellationToken);

        return new AssistantProviderResponse(
            content ?? string.Empty,
            model,
            Name);
    }

    private static string Flatten(
        IReadOnlyList<AssistantProviderMessage> messages)
    {
        return string.Join(
            "\n",
            messages.Select(
                message =>
                    $"{message.Role}: {message.Content}"));
    }
}
