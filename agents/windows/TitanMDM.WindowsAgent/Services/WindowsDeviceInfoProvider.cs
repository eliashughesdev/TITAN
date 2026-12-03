
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace TitanMDM.WindowsAgent.Services;

[SupportedOSPlatform("windows")]
public sealed class WindowsDeviceInfoProvider
{
    private static readonly TimeSpan QueryTimeout =
        TimeSpan.FromSeconds(15);

    private const string WindowsVersionKey =
        @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    private const string HardwareScript = """
        $ErrorActionPreference = 'Stop'
        $computer = Get-CimInstance -ClassName Win32_ComputerSystem -ErrorAction Stop
        $bios = Get-CimInstance -ClassName Win32_BIOS -ErrorAction SilentlyContinue
        $processor = Get-CimInstance -ClassName Win32_Processor -ErrorAction SilentlyContinue |
            Select-Object -First 1
        $sockets = @(Get-CimInstance -ClassName Win32_Processor -ErrorAction SilentlyContinue).Count
        $memory = @(Get-CimInstance -ClassName Win32_PhysicalMemory -ErrorAction SilentlyContinue)
        $gpu = Get-CimInstance -ClassName Win32_VideoController -ErrorAction SilentlyContinue |
            Where-Object { $_.Name } | Select-Object -First 1
        $board = Get-CimInstance -ClassName Win32_BaseBoard -ErrorAction SilentlyContinue |
            Select-Object -First 1
        $os = Get-CimInstance -ClassName Win32_OperatingSystem -ErrorAction SilentlyContinue
        $memorySpeed = ($memory | Where-Object { $_.Speed } | Measure-Object -Property Speed -Maximum).Maximum
        $result = @{
            Manufacturer = [string]$computer.Manufacturer
            Model = [string]$computer.Model
            TotalMemoryBytes = [long]$computer.TotalPhysicalMemory
            SerialNumber = [string]$bios.SerialNumber
            BiosVersion = [string]$bios.SMBIOSBIOSVersion
            BiosReleaseDate = if ($bios.ReleaseDate) { $bios.ReleaseDate.ToUniversalTime().ToString('o') } else { $null }
            CpuName = [string]$processor.Name
            CpuManufacturer = [string]$processor.Manufacturer
            CpuCores = [int]$processor.NumberOfCores
            CpuLogicalProcessors = [int]$processor.NumberOfLogicalProcessors
            CpuMaxClockMhz = [int]$processor.MaxClockSpeed
            CpuSockets = [int]$sockets
            MemoryModules = [int]$memory.Count
            MemorySpeedMhz = if ($memorySpeed) { [int]$memorySpeed } else { $null }
            GpuName = [string]$gpu.Name
            GpuMemoryBytes = if ($gpu.AdapterRAM) { [long]$gpu.AdapterRAM } else { $null }
            Motherboard = (@([string]$board.Manufacturer, [string]$board.Product) | Where-Object { $_ }) -join ' '
            SystemType = [string]$computer.SystemType
            PcSystemType = [int]$computer.PCSystemType
            LastBootUtc = if ($os.LastBootUpTime) { $os.LastBootUpTime.ToUniversalTime().ToString('o') } else { $null }
        }
        $result | ConvertTo-Json -Compress -Depth 3
        """;

    public WindowsDeviceInformation GetDeviceInformation()
    {
        var hardware = QueryHardware();

        var version = typeof(WindowsDeviceInfoProvider)
            .Assembly.GetName().Version?.ToString() ?? "1.0.0";

        var productName = ReadRegistry(
            WindowsVersionKey, "ProductName");

        var displayVersion = ReadRegistry(
            WindowsVersionKey, "DisplayVersion");

        var currentBuild = ReadRegistry(
            WindowsVersionKey, "CurrentBuildNumber")
            ?? ReadRegistry(WindowsVersionKey, "CurrentBuild");

        var machineGuid = ReadRegistry(
            @"SOFTWARE\Microsoft\Cryptography", "MachineGuid");

        var interactiveUser =
            new WindowsInteractiveUserResolver().GetActiveUser();

        var operatingSystem =
            Normalize(productName) ?? RuntimeInformation.OSDescription;

        return new WindowsDeviceInformation(
            DeviceName: Environment.MachineName,
            SerialNumber: Normalize(hardware?.SerialNumber)
                ?? Normalize(machineGuid)
                ?? Environment.MachineName,
            Manufacturer: Normalize(hardware?.Manufacturer),
            Model: Normalize(hardware?.Model),
            OperatingSystem: operatingSystem,
            OperatingSystemVersion: BuildWindowsVersion(
                displayVersion, currentBuild),
            AgentVersion: version,
            UserName: interactiveUser?.UserName,
            DomainName: interactiveUser?.DomainName,
            Architecture: RuntimeInformation.OSArchitecture.ToString(),
            BiosVersion: Normalize(hardware?.BiosVersion),
            CpuName: Normalize(hardware?.CpuName),
            TotalMemoryBytes: hardware?.TotalMemoryBytes is > 0
                ? hardware.TotalMemoryBytes
                : null,
            MachineGuid: Normalize(machineGuid),
            CollectedAtUtc: DateTime.UtcNow,
            Hardware: ToDetails(hardware));
    }

    /// <summary>
    /// Características ampliadas (núcleos, hilos, velocidad, RAM, GPU,
    /// placa base, BIOS, último arranque). Valores ausentes o en cero
    /// quedan en null: nunca se inventan.
    /// </summary>
    internal static WindowsHardwareDetails? ToDetails(HardwareSnapshot? hardware)
    {
        if (hardware is null)
            return null;

        static int? Positive(int? value) => value is > 0 ? value : null;
        static long? PositiveLong(long? value) => value is > 0 ? value : null;

        return new WindowsHardwareDetails(
            CpuManufacturer: Normalize(hardware.CpuManufacturer),
            CpuCores: Positive(hardware.CpuCores),
            CpuLogicalProcessors: Positive(hardware.CpuLogicalProcessors),
            CpuMaxClockMhz: Positive(hardware.CpuMaxClockMhz),
            CpuSockets: Positive(hardware.CpuSockets),
            MemoryModules: Positive(hardware.MemoryModules),
            MemorySpeedMhz: Positive(hardware.MemorySpeedMhz),
            GpuName: Normalize(hardware.GpuName),
            GpuMemoryBytes: PositiveLong(hardware.GpuMemoryBytes),
            Motherboard: Normalize(hardware.Motherboard),
            SystemType: Normalize(hardware.SystemType),
            FormFactor: FormFactorOf(hardware.PcSystemType),
            BiosReleaseDateUtc: ParseUtc(hardware.BiosReleaseDate),
            LastBootUtc: ParseUtc(hardware.LastBootUtc));
    }

    internal static string? FormFactorOf(int? pcSystemType) =>
        pcSystemType switch
        {
            1 => "Escritorio",
            2 => "Portátil",
            3 => "Estación de trabajo",
            4 => "Servidor empresarial",
            5 => "Servidor SOHO",
            6 => "Appliance",
            7 => "Servidor de alto rendimiento",
            8 => "Tableta / convertible",
            _ => null
        };

    private static DateTime? ParseUtc(string? value) =>
        DateTime.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out var parsed)
            ? parsed
            : null;

    private static HardwareSnapshot? QueryHardware()
    {
        Process? process = null;

        try
        {
            // EncodedCommand transporta el script en UTF-16LE;
            // no utiliza interpolación de entradas del usuario.
            var encoded = Convert.ToBase64String(
                Encoding.Unicode.GetBytes(HardwareScript));

            process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = Path.Combine(
                        Environment.GetFolderPath(
                            Environment.SpecialFolder.System),
                        @"WindowsPowerShell\v1.0\powershell.exe"),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                }
            };

            process.StartInfo.ArgumentList.Add("-NoLogo");
            process.StartInfo.ArgumentList.Add("-NoProfile");
            process.StartInfo.ArgumentList.Add("-NonInteractive");
            process.StartInfo.ArgumentList.Add("-EncodedCommand");
            process.StartInfo.ArgumentList.Add(encoded);

            if (!process.Start())
                return null;

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit((int)QueryTimeout.TotalMilliseconds))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(2000);
                }
                catch
                {
                    // Fallo de consulta: mantener el agente disponible.
                }

                return null;
            }

            var output = outputTask.GetAwaiter().GetResult();
            _ = errorTask.GetAwaiter().GetResult();

            if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
                return null;

            return ParseHardware(output);
        }
        catch (Exception ex) when (
            ex is InvalidOperationException
            or System.ComponentModel.Win32Exception
            or IOException
            or JsonException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            // El inventario no debe cerrar el servicio del agente.
            return null;
        }
        finally
        {
            process?.Dispose();
        }
    }

    internal static HardwareSnapshot? ParseHardware(string json) =>
        JsonSerializer.Deserialize<HardwareSnapshot>(
            json,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                NumberHandling =
                    System.Text.Json.Serialization.JsonNumberHandling
                        .AllowReadingFromString
            });

    private static string? ReadRegistry(string keyPath, string value)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(keyPath);
            return Normalize(key?.GetValue(value)?.ToString());
        }
        catch
        {
            return null;
        }
    }

    private static string BuildWindowsVersion(
        string? displayVersion,
        string? build)
    {
        if (!string.IsNullOrWhiteSpace(displayVersion)
            && !string.IsNullOrWhiteSpace(build))
        {
            return $"{displayVersion} (Build {build})";
        }

        if (!string.IsNullOrWhiteSpace(build))
            return $"Build {build}";

        return Environment.OSVersion.Version.ToString();
    }

    private static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = value.Trim();

        return normalized.Equals(
            "To Be Filled By O.E.M.",
            StringComparison.OrdinalIgnoreCase)
            || normalized.Equals(
                "System Product Name",
                StringComparison.OrdinalIgnoreCase)
            || normalized.Equals(
                "Default string",
                StringComparison.OrdinalIgnoreCase)
            ? null
            : normalized;
    }

    internal sealed class HardwareSnapshot
    {
        public string? Manufacturer { get; set; }
        public string? Model { get; set; }
        public string? SerialNumber { get; set; }
        public string? BiosVersion { get; set; }
        public string? BiosReleaseDate { get; set; }
        public string? CpuName { get; set; }
        public string? CpuManufacturer { get; set; }
        public int? CpuCores { get; set; }
        public int? CpuLogicalProcessors { get; set; }
        public int? CpuMaxClockMhz { get; set; }
        public int? CpuSockets { get; set; }
        public long? TotalMemoryBytes { get; set; }
        public int? MemoryModules { get; set; }
        public int? MemorySpeedMhz { get; set; }
        public string? GpuName { get; set; }
        public long? GpuMemoryBytes { get; set; }
        public string? Motherboard { get; set; }
        public string? SystemType { get; set; }
        public int? PcSystemType { get; set; }
        public string? LastBootUtc { get; set; }
    }
}

public sealed record WindowsHardwareDetails(
    string? CpuManufacturer,
    int? CpuCores,
    int? CpuLogicalProcessors,
    int? CpuMaxClockMhz,
    int? CpuSockets,
    int? MemoryModules,
    int? MemorySpeedMhz,
    string? GpuName,
    long? GpuMemoryBytes,
    string? Motherboard,
    string? SystemType,
    string? FormFactor,
    DateTime? BiosReleaseDateUtc,
    DateTime? LastBootUtc);

public sealed record WindowsDeviceInformation(
    string DeviceName,
    string SerialNumber,
    string? Manufacturer,
    string? Model,
    string OperatingSystem,
    string OperatingSystemVersion,
    string AgentVersion,
    string? UserName,
    string? DomainName,
    string Architecture,
    string? BiosVersion,
    string? CpuName,
    long? TotalMemoryBytes,
    string? MachineGuid,
    DateTime CollectedAtUtc,
    WindowsHardwareDetails? Hardware = null);
