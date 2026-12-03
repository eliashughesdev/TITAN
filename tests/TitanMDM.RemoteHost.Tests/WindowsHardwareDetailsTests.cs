using TitanMDM.WindowsAgent.Services;

namespace TitanMDM.RemoteHost.Tests;

/// <summary>
/// Características ampliadas del equipo Windows (pestaña Características):
/// se leen de la salida JSON del script de hardware sin inventar valores.
/// </summary>
public sealed class WindowsHardwareDetailsTests
{
    private const string ScriptOutput = """
        {"Manufacturer":"Dell Inc.","Model":"Latitude 5440","TotalMemoryBytes":17032675328,
         "SerialNumber":"ABC1234","BiosVersion":"1.12.0","BiosReleaseDate":"2025-03-10T00:00:00.0000000Z",
         "CpuName":"13th Gen Intel(R) Core(TM) i5-1345U","CpuManufacturer":"GenuineIntel",
         "CpuCores":10,"CpuLogicalProcessors":12,"CpuMaxClockMhz":1600,"CpuSockets":1,
         "MemoryModules":2,"MemorySpeedMhz":3200,"GpuName":"Intel(R) Iris(R) Xe Graphics",
         "GpuMemoryBytes":1073741824,"Motherboard":"Dell Inc. 0X6YCX","SystemType":"x64-based PC",
         "PcSystemType":2,"LastBootUtc":"2026-12-02T12:30:00.0000000Z"}
        """;

    [Fact]
    public void LeeNucleosHilosVelocidadYMemoria()
    {
        var details = WindowsDeviceInfoProvider.ToDetails(
            WindowsDeviceInfoProvider.ParseHardware(ScriptOutput));

        Assert.NotNull(details);
        Assert.Equal(10, details!.CpuCores);
        Assert.Equal(12, details.CpuLogicalProcessors);
        Assert.Equal(1600, details.CpuMaxClockMhz);
        Assert.Equal(2, details.MemoryModules);
        Assert.Equal(3200, details.MemorySpeedMhz);
        Assert.Equal("Intel(R) Iris(R) Xe Graphics", details.GpuName);
        Assert.Equal("Dell Inc. 0X6YCX", details.Motherboard);
        Assert.Equal("Portátil", details.FormFactor);
        Assert.Equal(new DateTime(2026, 12, 2, 12, 30, 0, DateTimeKind.Utc), details.LastBootUtc);
        Assert.Equal(DateTimeKind.Utc, details.BiosReleaseDateUtc!.Value.Kind);
    }

    [Fact]
    public void ValoresVaciosOCeroQuedanEnNull()
    {
        var details = WindowsDeviceInfoProvider.ToDetails(
            WindowsDeviceInfoProvider.ParseHardware(
                """{"CpuCores":0,"CpuLogicalProcessors":0,"GpuName":"  ","Motherboard":"Default string","PcSystemType":0,"LastBootUtc":null}"""));

        Assert.NotNull(details);
        Assert.Null(details!.CpuCores);
        Assert.Null(details.CpuLogicalProcessors);
        Assert.Null(details.GpuName);
        Assert.Null(details.Motherboard);
        Assert.Null(details.FormFactor);
        Assert.Null(details.LastBootUtc);
    }

    [Fact]
    public void SinSalidaDelScript_NoHayDetalles()
    {
        Assert.Null(WindowsDeviceInfoProvider.ToDetails(null));
    }

    [Theory]
    [InlineData(1, "Escritorio")]
    [InlineData(2, "Portátil")]
    [InlineData(8, "Tableta / convertible")]
    [InlineData(99, null)]
    [InlineData(null, null)]
    public void TipoDeEquipo(int? pcSystemType, string? expected)
    {
        Assert.Equal(expected, WindowsDeviceInfoProvider.FormFactorOf(pcSystemType));
    }
}
