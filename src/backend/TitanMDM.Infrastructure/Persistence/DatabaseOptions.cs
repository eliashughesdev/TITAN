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

    /*
     * Respaldo previo a migraciones: si AutoMigrate encuentra migraciones
     * pendientes, primero ejecuta BACKUP DATABASE ... WITH COPY_ONLY (no
     * altera la cadena de backups ni ningun registro). Sin BackupDirectory
     * se usa el directorio de backups por defecto de la instancia SQL.
     *
     * RequireBackupBeforeMigrate=false: si el respaldo falla (p. ej. la
     * cuenta del servicio no tiene permiso BACKUP DATABASE) se registra
     * una advertencia y la migracion continua, igual que antes.
     */
    public bool BackupBeforeMigrate { get; init; } = true;

    public bool RequireBackupBeforeMigrate { get; init; }

    public string? BackupDirectory { get; init; }
}