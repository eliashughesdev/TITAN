using System.Globalization;

namespace TitanMDM.Infrastructure.Persistence.Bootstrap;

/// <summary>
/// Construye el comando T-SQL de respaldo previo a migraciones.
///
/// Solo LEE la base de datos: BACKUP ... WITH COPY_ONLY no modifica datos
/// ni la cadena de respaldos diferenciales/log existente. Nunca borra
/// archivos (INIT solo aplica al archivo nuevo, con nombre unico por fecha).
/// </summary>
public static class PreMigrationBackup
{
    public static string BuildFileName(
        string databaseName,
        DateTimeOffset nowUtc)
    {
        var safeName =
            new string(
                databaseName
                    .Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_')
                    .ToArray());

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{safeName}_premigrate_{nowUtc.UtcDateTime:yyyyMMdd_HHmmss}.bak");
    }

    public static string BuildCommand(
        string databaseName,
        string? backupDirectory,
        DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(databaseName))
        {
            throw new ArgumentException(
                "Database name is required.",
                nameof(databaseName));
        }

        var fileName =
            BuildFileName(databaseName, nowUtc);

        var target =
            string.IsNullOrWhiteSpace(backupDirectory)
                ? fileName
                : Path.Combine(backupDirectory.Trim(), fileName);

        return
            $"BACKUP DATABASE {QuoteIdentifier(databaseName)} " +
            $"TO DISK = N'{EscapeLiteral(target)}' " +
            "WITH COPY_ONLY, INIT, CHECKSUM, STATS = 25";
    }

    public static string QuoteIdentifier(
        string identifier)
    {
        return "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";
    }

    public static string EscapeLiteral(
        string value)
    {
        return value.Replace("'", "''", StringComparison.Ordinal);
    }
}
