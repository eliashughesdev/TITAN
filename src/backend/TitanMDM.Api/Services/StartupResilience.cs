using System.Net.NetworkInformation;

namespace TitanMDM.Api.Services;

/// <summary>
/// Comprobaciones de arranque tolerantes a fallos.
///
/// Un servicio de Windows que arranca junto con el servidor puede encontrar
/// sus propios puertos (o los de dependencias locales) todavia en proceso de
/// liberacion. <see cref="WaitForHttpPortsAsync"/> espera con backoff
/// exponencial antes de dejar que Kestrel falle y el SCM reinicie el proceso.
/// </summary>
internal static class StartupResilience
{
    public static async Task WaitForHttpPortsAsync(
        IConfiguration configuration,
        ILogger logger,
        bool runningAsWindowsService,
        CancellationToken cancellationToken = default)
    {
        if (!configuration.GetValue(
                "Startup:PortCheckEnabled",
                true))
        {
            return;
        }

        var ports =
            ResolvePorts(
                configuration);

        if (ports.Count == 0)
        {
            if (!runningAsWindowsService)
            {
                // dotnet run / IIS: no hay un puerto Kestrel configurado de
                // forma explicita que valga la pena comprobar.
                return;
            }

            ports.Add(5000);
        }

        var maxAttempts =
            Math.Max(
                1,
                configuration.GetValue(
                    "Startup:PortCheckMaxAttempts",
                    4));

        var initialDelay =
            TimeSpan.FromSeconds(
                Math.Max(
                    1,
                    configuration.GetValue(
                        "Startup:PortCheckInitialDelaySeconds",
                        2)));

        var maxDelay =
            TimeSpan.FromSeconds(
                Math.Max(
                    initialDelay.TotalSeconds,
                    configuration.GetValue(
                        "Startup:PortCheckMaxDelaySeconds",
                        8)));

        var delay =
            initialDelay;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var busyPorts =
                ports
                    .Where(IsPortInUse)
                    .Distinct()
                    .ToArray();

            if (busyPorts.Length == 0)
            {
                if (attempt > 1)
                {
                    logger.LogInformation(
                        "Verificacion de puertos de arranque superada en el intento {Attempt}/{MaxAttempts}.",
                        attempt,
                        maxAttempts);
                }

                return;
            }

            if (attempt == maxAttempts)
            {
                throw new InvalidOperationException(
                    $"Los puertos HTTP {string.Join(", ", busyPorts)} siguen ocupados " +
                    $"tras {maxAttempts} intento(s). Libere los puertos o ajuste " +
                    "Startup:PortCheckMaxAttempts.");
            }

            logger.LogWarning(
                "Puerto(s) {Ports} ocupado(s) al arrancar (intento {Attempt}/{MaxAttempts}). " +
                "Se reintenta en {DelaySeconds} s.",
                string.Join(", ", busyPorts),
                attempt,
                maxAttempts,
                (int)delay.TotalSeconds);

            await Task.Delay(
                delay,
                cancellationToken);

            delay =
                TimeSpan.FromTicks(
                    Math.Min(
                        maxDelay.Ticks,
                        delay.Ticks * 2));
        }
    }

    private static List<int> ResolvePorts(
        IConfiguration configuration)
    {
        var raw =
            configuration["urls"]
            ?? configuration["ASPNETCORE_URLS"]
            ?? Environment.GetEnvironmentVariable(
                "ASPNETCORE_URLS");

        var ports =
            new List<int>();

        if (string.IsNullOrWhiteSpace(raw))
        {
            return ports;
        }

        foreach (var candidate in raw.Split(
                     ';',
                     StringSplitOptions.RemoveEmptyEntries |
                     StringSplitOptions.TrimEntries))
        {
            var normalized =
                candidate
                    .Replace(
                        "*",
                        "0.0.0.0",
                        StringComparison.Ordinal)
                    .Replace(
                        "+",
                        "0.0.0.0",
                        StringComparison.Ordinal);

            if (Uri.TryCreate(
                    normalized,
                    UriKind.Absolute,
                    out var uri)
                &&
                uri.Port > 0)
            {
                ports.Add(uri.Port);
            }
        }

        return ports;
    }

    private static bool IsPortInUse(
        int port)
    {
        try
        {
            return IPGlobalProperties
                .GetIPGlobalProperties()
                .GetActiveTcpListeners()
                .Any(endpoint =>
                    endpoint.Port == port);
        }
        catch (NetworkInformationException)
        {
            // Si el sistema no puede enumerar los listeners, no se bloquea
            // el arranque: Kestrel dara el error definitivo si aplica.
            return false;
        }
    }
}
