using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Options;

namespace TitanMDM.Api.Ponches;

/// <summary>
/// Ciclo de vida del servicio Python (Ponches / Fiorella) desde el API.
///
/// - Al arrancar: si ya hay un Python sano escuchando en el puerto de
///   <c>Ponches:BaseUrl</c> (p. ej. el stack de desarrollo), no lanza nada.
///   Si el puerto esta ocupado pero no responde a <c>/api/health</c>, intenta
///   limpiar el proceso huerfano y relanza.
/// - En ejecucion: watchdog activo. Vigila <see cref="Process.HasExited"/> y
///   la salud HTTP; si Python muere o se congela, lo termina y lo relanza
///   con backoff exponencial.
/// - Al detener el API (servicio de Windows, consola o reciclado de IIS),
///   termina el arbol de procesos de Python. Ademas, el proceso hijo se
///   asocia a un Job Object de Windows con KILL_ON_JOB_CLOSE: si el API
///   muere de golpe, Windows termina Python y no quedan huerfanos.
/// </summary>
public sealed class PythonServiceSupervisor : BackgroundService
{
    /*
     * Secretos del API que Python no necesita: no se heredan al hijo.
     */
    private static readonly string[] PrivateVariablePrefixes =
    [
        "ConnectionStrings__",
        "Jwt__",
        "AI__",
        "AndroidManagement__",
        "DataProtection__",
        "Ponches__",
        "PythonService__",
    ];

    private static readonly TimeSpan StableUptime =
        TimeSpan.FromSeconds(60);

    private readonly PythonServiceOptions _options;
    private readonly PonchesOptions _ponches;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<PythonServiceSupervisor> _logger;
    private readonly HttpClient _httpClient =
        new() { Timeout = Timeout.InfiniteTimeSpan };

    private readonly object _sync = new();
    private Process? _process;
    private WindowsJob? _job;

    public PythonServiceSupervisor(
        IOptions<PythonServiceOptions> options,
        IOptions<PonchesOptions> ponches,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<PythonServiceSupervisor> logger)
    {
        _options = options.Value;
        _ponches = ponches.Value;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("Supervisor de Python deshabilitado (PythonService:Enabled=false).");
            return;
        }

        if (!TryResolveEndpoint(out var host, out var port))
        {
            return;
        }

        var workingDirectory = ResolvePath(_environment.ContentRootPath, _options.WorkingDirectory);
        var pythonExe = ResolvePath(workingDirectory, _options.PythonExecutable);

        if (!File.Exists(pythonExe))
        {
            _logger.LogError(
                "No existe el intérprete de Python {PythonExe}. Cree el venv en {WorkingDirectory} e instale requirements.txt. Ponches y Fiorella no estarán disponibles.",
                pythonExe,
                workingDirectory);
            return;
        }

        var healthPath = NormalizeHealthPath(_options.HealthPath);
        var unhealthyThreshold = Math.Max(1, _options.UnhealthyThreshold);
        var restartDelay = TimeSpan.FromSeconds(Math.Max(1, _options.RestartDelaySeconds));
        var maxDelay = TimeSpan.FromSeconds(Math.Max(_options.RestartDelaySeconds, _options.MaxRestartDelaySeconds));
        var delay = restartDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            if (await IsListeningAsync(host, port, stoppingToken))
            {
                if (await IsHealthyAsync(host, port, healthPath, stoppingToken))
                {
                    // Otro proceso (stack de desarrollo, servicio NSSM) ya lo atiende.
                    _logger.LogInformation(
                        "Python ya responde en {Host}:{Port}{Path}; no se lanza otra instancia.",
                        host,
                        port,
                        healthPath);

                    await MonitorExternalAsync(host, port, healthPath, unhealthyThreshold, stoppingToken);

                    delay = restartDelay;
                    continue;
                }

                // El puerto esta ocupado pero el proceso no responde: probable
                // huerfano de una ejecucion anterior o Python congelado.
                _logger.LogWarning(
                    "El puerto {Port} esta ocupado pero Python no responde a {Path}. Se intenta limpiar el proceso huerfano.",
                    port,
                    healthPath);

                TryKillPortOwner(port, pythonExe);

                try
                {
                    await Task.Delay(restartDelay, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                continue;
            }

            var startedAt = DateTime.UtcNow;
            RunResult result;

            try
            {
                result = await RunOnceAsync(
                    pythonExe,
                    workingDirectory,
                    host,
                    port,
                    healthPath,
                    unhealthyThreshold,
                    stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "No fue posible iniciar Python ({PythonExe}).", pythonExe);
                result = new RunResult(RunOutcome.FailedToStart, null);
            }

            if (stoppingToken.IsCancellationRequested || result.Outcome == RunOutcome.Stopped)
            {
                break;
            }

            // Caída tras un rato estable: espera corta. Caída al arrancar: creciente.
            var stable = DateTime.UtcNow - startedAt >= StableUptime;

            delay = stable
                ? restartDelay
                : TimeSpan.FromTicks(Math.Min(maxDelay.Ticks, delay.Ticks * 2));

            _logger.LogWarning(
                "Python terminó inesperadamente ({Reason}; código {ExitCode}). Se reinicia en {Delay} s.",
                Describe(result.Outcome),
                result.ExitCode?.ToString() ?? "n/d",
                (int)delay.TotalSeconds);

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        StopChild("detención del API");
    }

    public override void Dispose()
    {
        StopChild("liberación del supervisor");
        _httpClient.Dispose();
        base.Dispose();
    }

    private async Task<RunResult> RunOnceAsync(
        string pythonExe,
        string workingDirectory,
        string host,
        int port,
        string healthPath,
        int unhealthyThreshold,
        CancellationToken stoppingToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = pythonExe,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in new[]
                 {
                     "-m", "uvicorn", _options.AppModule,
                     "--host", host,
                     "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        ConfigureEnvironment(startInfo.Environment, port);

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => LogChildLine(e.Data);
        process.ErrorDataReceived += (_, e) => LogChildLine(e.Data);

        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException("Process.Start devolvió false.");
            }

            lock (_sync)
            {
                _process = process;
                AttachToJob(process);
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            _logger.LogInformation(
                "Python iniciado (PID {Pid}) en {Host}:{Port} desde {WorkingDirectory}.",
                process.Id,
                host,
                port,
                workingDirectory);

            var outcome = await WaitUntilReadyAsync(
                process,
                host,
                port,
                healthPath,
                stoppingToken);

            if (outcome == RunOutcome.Ready)
            {
                outcome = await MonitorProcessAsync(
                    process,
                    host,
                    port,
                    healthPath,
                    unhealthyThreshold,
                    stoppingToken);
            }

            int? exitCode = null;

            try
            {
                if (process.HasExited)
                {
                    exitCode = process.ExitCode;
                }
            }
            catch (InvalidOperationException)
            {
                // El proceso nunca llego a iniciar o ya fue liberado.
            }

            return new RunResult(outcome, exitCode);
        }
        finally
        {
            lock (_sync)
            {
                if (ReferenceEquals(_process, process))
                {
                    _process = null;
                }
            }

            if (!HasExited(process))
            {
                Kill(process, "reinicio del supervisor");
            }

            process.Dispose();
        }
    }

    private async Task<RunOutcome> WaitUntilReadyAsync(
        Process process,
        string host,
        int port,
        string healthPath,
        CancellationToken stoppingToken)
    {
        var startupSeconds = Math.Max(5, _options.StartupTimeoutSeconds);
        var deadline = DateTime.UtcNow.AddSeconds(startupSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            if (HasExited(process))
            {
                return RunOutcome.Exited;
            }

            if (DateTime.UtcNow >= deadline)
            {
                _logger.LogError(
                    "Python no respondió a {Path} en {Seconds} s al arrancar; se considera congelado.",
                    healthPath,
                    startupSeconds);

                return RunOutcome.StartupTimeout;
            }

            if (await IsHealthyAsync(host, port, healthPath, stoppingToken))
            {
                _logger.LogInformation("Python respondió a {Path}; watchdog activo.", healthPath);
                return RunOutcome.Ready;
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return RunOutcome.Stopped;
            }
        }

        return RunOutcome.Stopped;
    }

    private async Task<RunOutcome> MonitorProcessAsync(
        Process process,
        string host,
        int port,
        string healthPath,
        int unhealthyThreshold,
        CancellationToken stoppingToken)
    {
        var failures = 0;
        var interval = TimeSpan.FromSeconds(Math.Max(2, _options.HealthCheckIntervalSeconds));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return RunOutcome.Stopped;
            }

            if (HasExited(process))
            {
                _logger.LogWarning("Python (PID {Pid}) terminó.", process.Id);
                return RunOutcome.Exited;
            }

            if (await IsHealthyAsync(host, port, healthPath, stoppingToken))
            {
                if (failures > 0)
                {
                    _logger.LogInformation("Python volvió a responder a {Path}.", healthPath);
                    failures = 0;
                }

                continue;
            }

            failures++;

            _logger.LogWarning(
                "Python no responde a {Path} ({Failures}/{Threshold}).",
                healthPath,
                failures,
                unhealthyThreshold);

            if (failures >= unhealthyThreshold)
            {
                _logger.LogError("Python parece congelado o no saludable; se reinicia.");
                return RunOutcome.Unhealthy;
            }
        }

        return RunOutcome.Stopped;
    }

    private async Task MonitorExternalAsync(
        string host,
        int port,
        string healthPath,
        int unhealthyThreshold,
        CancellationToken stoppingToken)
    {
        var failures = 0;
        var interval = TimeSpan.FromSeconds(Math.Max(2, _options.HealthCheckIntervalSeconds));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (!await IsListeningAsync(host, port, stoppingToken))
            {
                _logger.LogWarning(
                    "El proceso externo de Python dejó de escuchar en {Host}:{Port}; se reanuda la supervisión activa.",
                    host,
                    port);

                return;
            }

            if (await IsHealthyAsync(host, port, healthPath, stoppingToken))
            {
                failures = 0;
                continue;
            }

            failures++;

            if (failures >= unhealthyThreshold)
            {
                _logger.LogWarning(
                    "El proceso externo de Python no responde a {Path}; se reanuda la supervisión activa.",
                    healthPath);

                return;
            }
        }
    }

    private async Task<bool> IsHealthyAsync(
        string host,
        int port,
        string healthPath,
        CancellationToken stoppingToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.HealthCheckTimeoutSeconds)));

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                new Uri($"http://{host}:{port}{healthPath}"));

            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);

            return response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is HttpRequestException
                                              or TaskCanceledException
                                              or OperationCanceledException
                                              or SocketException)
        {
            return false;
        }
    }

    private void ConfigureEnvironment(IDictionary<string, string?> environment, int port)
    {
        foreach (var name in environment.Keys.ToList())
        {
            if (PrivateVariablePrefixes.Any(prefix =>
                    name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                environment.Remove(name);
            }
        }

        environment["PYTHONIOENCODING"] = "utf-8";
        environment["PYTHONUNBUFFERED"] = "1";
        environment["TITAN_PONCHES_PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // Sin valor configurado, Python usa el de su .env.
        SetIfConfigured(environment, "TITAN_PONCHES_INTEGRATION_KEY", _ponches.IntegrationKey);
        SetIfConfigured(environment, "FIORELLA_OPENROUTER_KEY", _configuration["AI:Fiorella:OpenRouterApiKey"]);
        SetIfConfigured(environment, "OPENROUTER_BASE_URL", _configuration["AI:OpenRouter:BaseUrl"]);
        SetIfConfigured(environment, "FIORELLA_MODEL", _configuration["AI:Fiorella:Model"]);

        if (!string.IsNullOrWhiteSpace(_options.DataDirectory))
        {
            var dataDirectory = ResolvePath(_environment.ContentRootPath, _options.DataDirectory);
            Directory.CreateDirectory(dataDirectory);
            environment["PONCHES_DATA_DIR"] = dataDirectory;
        }
    }

    private static void SetIfConfigured(
        IDictionary<string, string?> environment,
        string name,
        string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            environment[name] = value.Trim();
        }
    }

    private void LogChildLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        // uvicorn escribe su log normal en stderr: el nivel sale del texto.
        if (line.Contains("ERROR", StringComparison.Ordinal) ||
            line.Contains("Traceback", StringComparison.Ordinal))
        {
            _logger.LogWarning("[python] {Line}", line);
        }
        else
        {
            _logger.LogInformation("[python] {Line}", line);
        }
    }

    private bool TryResolveEndpoint(out string host, out int port)
    {
        host = "127.0.0.1";
        port = 0;

        if (!Uri.TryCreate(_ponches.BaseUrl, UriKind.Absolute, out var uri))
        {
            _logger.LogError("Ponches:BaseUrl no es una URL válida; no se lanza Python.");
            return false;
        }

        // Python solo debe escuchar en el propio servidor.
        if (!uri.IsLoopback)
        {
            _logger.LogInformation(
                "Ponches:BaseUrl apunta a {Host}, fuera de este servidor; el supervisor no lanza Python.",
                uri.Host);
            return false;
        }

        host = uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ? "127.0.0.1" : uri.Host;
        port = uri.Port;
        return true;
    }

    private static string NormalizeHealthPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "/api/health";
        }

        var trimmed = path.Trim();

        return trimmed.StartsWith('/')
            ? trimmed
            : "/" + trimmed;
    }

    private static async Task<bool> IsListeningAsync(string host, int port, CancellationToken cancellationToken)
    {
        try
        {
            using var client = new TcpClient();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            await client.ConnectAsync(IPAddress.Parse(host), port, timeout.Token);
            return true;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static bool HasExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private void StopChild(string reason)
    {
        Process? process;
        lock (_sync)
        {
            process = _process;
            _process = null;
        }

        if (process is not null)
        {
            Kill(process, reason);
        }

        lock (_sync)
        {
            _job?.Dispose();
            _job = null;
        }
    }

    private void Kill(Process process, string reason)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5_000);
                _logger.LogInformation("Python (PID {Pid}) detenido por {Reason}.", process.Id, reason);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // Ya terminó.
        }
    }

    private bool TryKillPortOwner(int port, string pythonExe)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            var processId = WindowsPortInspector.GetListeningProcessId(port);

            if (processId <= 0)
            {
                _logger.LogWarning(
                    "No se pudo identificar el proceso que ocupa el puerto {Port}; se reintentará.",
                    port);

                return false;
            }

            using var owner = Process.GetProcessById(processId);
            var expectedName = Path.GetFileNameWithoutExtension(pythonExe);

            if (!string.Equals(owner.ProcessName, expectedName, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning(
                    "El puerto {Port} lo ocupa {ProcessName} (PID {Pid}), no el Python configurado; no se termina.",
                    port,
                    owner.ProcessName,
                    processId);

                return false;
            }

            owner.Kill(entireProcessTree: true);
            owner.WaitForExit(5_000);

            _logger.LogWarning(
                "Python huérfano (PID {Pid}) terminado; puerto {Port} liberado.",
                processId,
                port);

            return true;
        }
        catch (Exception exception) when (exception is ArgumentException
                                              or InvalidOperationException
                                              or Win32Exception
                                              or NotSupportedException)
        {
            _logger.LogWarning(
                exception,
                "No se pudo terminar el proceso huérfano del puerto {Port}.",
                port);

            return false;
        }
    }

    private void AttachToJob(Process process)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            _job ??= WindowsJob.Create();
            _job.Assign(process);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "No se pudo asociar Python a un Job Object; si el API termina de forma abrupta podría quedar huérfano.");
        }
    }

    private static string ResolvePath(string basePath, string path)
    {
        // Admite %ProgramData% y similares en la configuración.
        var expanded = Environment.ExpandEnvironmentVariables(path);
        return Path.GetFullPath(Path.IsPathRooted(expanded) ? expanded : Path.Combine(basePath, expanded));
    }

    private static string Describe(RunOutcome outcome) => outcome switch
    {
        RunOutcome.Exited => "proceso terminado",
        RunOutcome.StartupTimeout => "sin respuesta al arrancar",
        RunOutcome.Unhealthy => "sin respuesta de salud",
        RunOutcome.FailedToStart => "no se pudo iniciar",
        RunOutcome.Stopped => "detenido",
        _ => "listo",
    };

    private enum RunOutcome
    {
        Ready,
        Exited,
        StartupTimeout,
        Unhealthy,
        FailedToStart,
        Stopped,
    }

    private readonly record struct RunResult(RunOutcome Outcome, int? ExitCode);

    /// <summary>Job Object con KILL_ON_JOB_CLOSE: los hijos mueren con el API.</summary>
    private sealed class WindowsJob : IDisposable
    {
        private const uint KillOnJobClose = 0x2000;
        private const int ExtendedLimitInformation = 9;

        private IntPtr _handle;

        private WindowsJob(IntPtr handle) => _handle = handle;

        public static WindowsJob Create()
        {
            var handle = CreateJobObject(IntPtr.Zero, null);
            if (handle == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            var info = new ExtendedLimits();
            info.Basic.LimitFlags = KillOnJobClose;

            if (!SetInformationJobObject(handle, ExtendedLimitInformation, ref info, (uint)Marshal.SizeOf<ExtendedLimits>()))
            {
                var error = Marshal.GetLastWin32Error();
                CloseHandle(handle);
                throw new Win32Exception(error);
            }

            return new WindowsJob(handle);
        }

        public void Assign(Process process)
        {
            if (!AssignProcessToJobObject(_handle, process.Handle))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        public void Dispose()
        {
            if (_handle != IntPtr.Zero)
            {
                CloseHandle(_handle);
                _handle = IntPtr.Zero;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BasicLimits
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoCounters
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ExtendedLimits
        {
            public BasicLimits Basic;
            public IoCounters Io;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr attributes, string? name);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, uint length);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);
    }

    /// <summary>
    /// Identifica el PID que escucha en un puerto TCP (IPv4) sin depender de
    /// netstat ni de WMI. Solo se usa para limpiar un Python huerfano; el
    /// llamador verifica que el nombre del proceso coincida con el configurado.
    /// </summary>
    private static class WindowsPortInspector
    {
        private const int AddressFamilyInterNetwork = 2;
        private const int TcpTableOwnerPidAll = 5;
        private const uint TcpStateListen = 2;
        private const uint ErrorInsufficientBuffer = 122;

        public static int GetListeningProcessId(int port)
        {
            if (!OperatingSystem.IsWindows())
            {
                return 0;
            }

            var size = 0;
            var result = GetExtendedTcpTable(
                IntPtr.Zero,
                ref size,
                false,
                AddressFamilyInterNetwork,
                TcpTableOwnerPidAll,
                0);

            if (result != ErrorInsufficientBuffer && result != 0)
            {
                return 0;
            }

            if (size <= 0)
            {
                return 0;
            }

            var buffer = Marshal.AllocHGlobal(size);

            try
            {
                result = GetExtendedTcpTable(
                    buffer,
                    ref size,
                    false,
                    AddressFamilyInterNetwork,
                    TcpTableOwnerPidAll,
                    0);

                if (result != 0)
                {
                    return 0;
                }

                var count = Marshal.ReadInt32(buffer);
                var rowSize = Marshal.SizeOf<MibTcpRowOwnerPid>();
                var firstRow = IntPtr.Add(buffer, sizeof(int));

                for (var index = 0; index < count; index++)
                {
                    var row = Marshal.PtrToStructure<MibTcpRowOwnerPid>(
                        IntPtr.Add(firstRow, index * rowSize));

                    var localPort = (ushort)IPAddress.NetworkToHostOrder(
                        (short)(row.LocalPort & 0xFFFF));

                    if (row.State == TcpStateListen
                        && localPort == port
                        && row.OwningProcessId != 0)
                    {
                        return (int)row.OwningProcessId;
                    }
                }

                return 0;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MibTcpRowOwnerPid
        {
            public uint State;
            public uint LocalAddress;
            public uint LocalPort;
            public uint RemoteAddress;
            public uint RemotePort;
            public uint OwningProcessId;
        }

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(
            IntPtr tcpTable,
            ref int size,
            [MarshalAs(UnmanagedType.Bool)] bool order,
            int addressFamily,
            int tableClass,
            uint reserved);
    }
}
