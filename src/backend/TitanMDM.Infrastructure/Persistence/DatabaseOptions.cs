namespace TitanMDM.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public bool AutoMigrate { get; init; } = true;

    public bool SeedOnStartup { get; init; } = true;

    public int CommandTimeoutSeconds { get; init; } = 60;

    public int MigrationTimeoutSeconds { get; init; } = 300;

    public int MaxRetryCount { get; init; } = 5;

    public int MaxRetryDelaySeconds { get; init; } = 10;

    /*
     * Resiliencia de arranque (servicio de Windows tras un reinicio del
     * servidor): si SQL Server todavia no acepta conexiones, el bootstrap
     * espera y reintenta con backoff exponencial en lugar de terminar.
     */
    public int StartupMaxRetryCount { get; init; } = 12;

    public int StartupInitialRetryDelaySeconds { get; init; } = 2;

    public int StartupMaxRetryDelaySeconds { get; init; } = 30;
}