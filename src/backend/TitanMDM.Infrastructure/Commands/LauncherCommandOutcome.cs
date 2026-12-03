using System.Text.Json;

namespace TitanMDM.Infrastructure.Commands;

/// <summary>
/// Interpreta el resultado de APPLY_LAUNCHER_POLICY. El agente informa
/// POLICY_APPS_FAILED cuando el launcher quedó configurado pero alguna app
/// obligatoria no se pudo instalar (por ejemplo, sin APK en el Catálogo).
/// En ese caso el perfil sí está aplicado en el equipo: la asignación no
/// debe mostrarse como fallida; las apps pendientes quedan en el comando.
/// </summary>
public static class LauncherCommandOutcome
{
    public const string AppsFailedCode = "POLICY_APPS_FAILED";

    public static bool LauncherWasApplied(string? errorCode, string? resultJson)
    {
        if (!string.Equals(errorCode?.Trim(), AppsFailedCode, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(resultJson))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(resultJson);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("launcherConfigured", out var configured) ||
                configured.ValueKind != JsonValueKind.True)
            {
                return false;
            }

            return !root.TryGetProperty("launcherState", out var state) ||
                   state.ValueKind != JsonValueKind.String ||
                   !string.Equals(state.GetString(), "Invalid", StringComparison.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
