using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TitanMDM.Application.Android.Policies;
using TitanMDM.Domain.Entities;
using TitanMDM.Domain.Enums;
using TitanMDM.Infrastructure.Persistence;

namespace TitanMDM.Infrastructure.Android.Policies;

/// <summary>
/// Servicio responsable de compilar, publicar, consultar y verificar
/// políticas Android de TitanMDM contra Google Android Management API.
/// </summary>
public sealed class AndroidPolicyPublisher
    : IAndroidPolicyPublisher
{
    private readonly TitanMdmDbContext _dbContext;
    private readonly IAndroidPolicyCompiler _compiler;
    private readonly AndroidManagementClient _androidManagementClient;
    private readonly AndroidManagementOptions _options;
    private readonly LauncherAssetStore _assets;
    private readonly ILogger<AndroidPolicyPublisher> _logger;
    private readonly ILauncherAssetBaseUrlProvider _assetBaseUrl;

    /// <summary>
    /// Prefijo del nombre de una publicación solo local (sin Google AMAPI):
    /// la reciben los equipos del TitanMDM Agent por la cola de comandos.
    /// </summary>
    public const string LocalPolicyNamePrefix = "titanmdm-local/";

    public static bool IsLocalPublication(string? googlePolicyName) =>
        googlePolicyName?.StartsWith(LocalPolicyNamePrefix, StringComparison.Ordinal) == true;

    public AndroidPolicyPublisher(
        TitanMdmDbContext dbContext,
        IAndroidPolicyCompiler compiler,
        AndroidManagementClient androidManagementClient,
        IOptions<AndroidManagementOptions> options,
        LauncherAssetStore assets,
        ILogger<AndroidPolicyPublisher> logger,
        ILauncherAssetBaseUrlProvider? assetBaseUrl = null)
    {
        _dbContext =
            dbContext ??
            throw new ArgumentNullException(
                nameof(dbContext));

        _compiler =
            compiler ??
            throw new ArgumentNullException(
                nameof(compiler));

        _androidManagementClient =
            androidManagementClient ??
            throw new ArgumentNullException(
                nameof(androidManagementClient));

        _options =
            options?.Value ??
            throw new ArgumentNullException(
                nameof(options));

        _assets =
            assets ??
            throw new ArgumentNullException(
                nameof(assets));

        _logger =
            logger ??
            throw new ArgumentNullException(
                nameof(logger));

        _assetBaseUrl =
            assetBaseUrl ??
            new ConfiguredLauncherAssetBaseUrlProvider(
                _options.LauncherAssetBaseUrl);
    }

    // ============================================================
    // PUBLICAR POLÍTICA EN GOOGLE ANDROID MANAGEMENT API
    // ============================================================

    public async Task<AndroidPolicyPublishResult> PublishAsync(
        Guid organizationId,
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        ValidateIdentifiers(
            organizationId,
            policyId);

        // --------------------------------------------------------
        // 1. Obtener política TitanMDM
        // --------------------------------------------------------

        var policy =
            await _dbContext.Policies
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x =>
                        x.Id == policyId &&
                        x.OrganizationId == organizationId,
                    cancellationToken);

        if (policy is null)
        {
            throw new InvalidOperationException(
                "La política TitanMDM no existe.");
        }

        if (policy.Platform != PolicyPlatform.Android)
        {
            throw new InvalidOperationException(
                "Solamente las políticas Android pueden publicarse en Android Management API.");
        }

        // --------------------------------------------------------
        // 2. Obtener versión actual
        // --------------------------------------------------------

        var policyVersion =
            await _dbContext.PolicyVersions
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x =>
                        x.OrganizationId == organizationId &&
                        x.PolicyId == policy.Id &&
                        x.VersionNumber == policy.CurrentVersion,
                    cancellationToken);

        if (policyVersion is null)
        {
            throw new InvalidOperationException(
                $"No existe la versión {policy.CurrentVersion} de la política.");
        }

        // --------------------------------------------------------
        // 3. Validar Android Enterprise
        // --------------------------------------------------------

        // On-premise: sin Android Enterprise activo la política se publica
        // igual en modo local para los equipos del TitanMDM Agent.
        AndroidEnterpriseConfiguration? enterprise = null;
        string? localReason = null;

        try
        {
            enterprise =
                await GetActiveEnterpriseAsync(
                    organizationId,
                    cancellationToken);
        }
        catch (InvalidOperationException exception)
            when (_options.AllowLocalPublication)
        {
            localReason = exception.Message;
        }

        // --------------------------------------------------------
        // 4. Compilar TitanMDM JSON -> Google AMAPI Policy JSON
        // --------------------------------------------------------

        var compilation =
            _compiler.Compile(
                policyVersion.ConfigurationJson);

        if (!compilation.IsValid ||
            compilation.GooglePolicy is null)
        {
            var message =
                compilation.Errors.Count == 0
                    ? "La política Android no pudo compilarse."
                    : string.Join(
                        " | ",
                        compilation.Errors);

            throw new InvalidOperationException(
                message);
        }

        // --------------------------------------------------------
        // 5. Generar Google Policy ID estable por versión
        // --------------------------------------------------------

        /*
         * Cada versión TitanMDM obtiene una Policy Google propia.
         *
         * Ejemplo:
         *
         * Policy TitanMDM
         *      |
         *      +-- Version 1
         *      |     |
         *      |     +-- titanmdm-{guid}-v1
         *      |
         *      +-- Version 2
         *            |
         *            +-- titanmdm-{guid}-v2
         *
         * Esto evita modificar silenciosamente una versión anterior
         * y mantiene trazabilidad completa.
         */

        var googlePolicyId =
            BuildGooglePolicyId(
                policy.Id,
                policyVersion.VersionNumber);

        // --------------------------------------------------------
        // 6. Buscar publicación existente
        // --------------------------------------------------------

        var publication =
            await _dbContext
                .AndroidPolicyPublications
                .SingleOrDefaultAsync(
                    x =>
                        x.OrganizationId == organizationId &&
                        x.PolicyVersionId == policyVersion.Id,
                    cancellationToken);

        // --------------------------------------------------------
        // 7. Crear publicación si no existe
        // --------------------------------------------------------

        if (publication is null)
        {
            publication =
                new AndroidPolicyPublication(
                    organizationId,
                    policy.Id,
                    policyVersion.Id,
                    policyVersion.VersionNumber,
                    googlePolicyId);

            _dbContext
                .AndroidPolicyPublications
                .Add(publication);

            await _dbContext.SaveChangesAsync(
                cancellationToken);
        }
        else if (!string.Equals(
                     publication.GooglePolicyId,
                     googlePolicyId,
                     StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "La publicación existente utiliza un GooglePolicyId diferente al esperado.");
        }

        // --------------------------------------------------------
        // 8. Sellar identidad de publicación en managed config
        //    Google aceptar el upsert no marca la política aplicada.
        // --------------------------------------------------------

        var googlePolicy =
            compilation.GooglePolicy
            ?? throw new InvalidOperationException(
                "La política Android compilada no contiene payload.");

        AndroidPolicyCompiler.StampLauncherPublication(
            googlePolicy,
            policy.Id,
            publication.Id,
            policyVersion.VersionNumber,
            policyVersion.CreatedAtUtc);

        var warnings =
            compilation.Warnings.ToList();

        var assetBaseUrl =
            _assetBaseUrl.Resolve();

        ResolveLauncherAssets(organizationId, googlePolicy, assetBaseUrl, warnings);

        await EnsureLauncherResourcesAuthorizedAsync(
            organizationId,
            googlePolicy,
            assetBaseUrl,
            cancellationToken);

        var compiledPolicyJson =
            googlePolicy.ToJsonString();

        await AddMissingApkWarningAsync(
            organizationId,
            compiledPolicyJson,
            warnings,
            cancellationToken);

        publication.BeginPublication(
            compiledPolicyJson);

        await _dbContext.SaveChangesAsync(
            cancellationToken);

        if (enterprise is null)
        {
            return await PublishLocallyAsync(
                publication,
                policy.Id,
                policyVersion.Id,
                policyVersion.VersionNumber,
                googlePolicyId,
                localReason ?? "Android Enterprise no está configurado.",
                warnings,
                cancellationToken);
        }

        // --------------------------------------------------------
        // 9. Publicar realmente en Google AMAPI
        // --------------------------------------------------------

        try
        {
            var googleResponse =
                await _androidManagementClient
                    .UpsertPolicyAsync(
                        enterprise.EnterpriseName!,
                        googlePolicyId,
                        googlePolicy,
                        updateMask: null,
                        cancellationToken);

            // ----------------------------------------------------
            // 10. Obtener nombre del recurso Google
            // ----------------------------------------------------

            var googlePolicyName =
                GetJsonString(
                    googleResponse,
                    "name");

            if (string.IsNullOrWhiteSpace(
                    googlePolicyName))
            {
                googlePolicyName =
                    $"{enterprise.EnterpriseName}/policies/{googlePolicyId}";
            }

            // ----------------------------------------------------
            // 11. Registrar publicación exitosa
            // ----------------------------------------------------

            publication.MarkPublished(
                googlePolicyName,
                googleResponse.ToJsonString());

            await _dbContext.SaveChangesAsync(
                cancellationToken);

            _logger.LogInformation(
                "Android policy published successfully. " +
                "OrganizationId={OrganizationId}, " +
                "PolicyId={PolicyId}, " +
                "PolicyVersion={PolicyVersion}, " +
                "GooglePolicyName={GooglePolicyName}",
                organizationId,
                policy.Id,
                policyVersion.VersionNumber,
                googlePolicyName);

            return new AndroidPolicyPublishResult(
                policy.Id,
                policyVersion.Id,
                policyVersion.VersionNumber,
                publication.Id,
                publication.GooglePolicyId,
                googlePolicyName,
                publication.Status.ToString(),
                warnings,
                publication.PublishedAtUtc ??
                    DateTime.UtcNow);
        }
        catch (Exception exception)
            when (_options.AllowLocalPublication &&
                  !cancellationToken.IsCancellationRequested)
        {
            // Google no aceptó (credenciales, red, cuota...): la política
            // queda publicada en modo local para el TitanMDM Agent y la
            // pantalla muestra el motivo. No bloquea a las CK65.
            _logger.LogWarning(
                exception,
                "Google AMAPI no aceptó la política; se publica en modo local. PolicyId={PolicyId}, Version={Version}",
                policy.Id,
                policyVersion.VersionNumber);

            return await PublishLocallyAsync(
                publication,
                policy.Id,
                policyVersion.Id,
                policyVersion.VersionNumber,
                googlePolicyId,
                $"Google Android Management no aceptó la política: {exception.Message}",
                warnings,
                cancellationToken);
        }
        catch (Exception exception)
        {
            // ----------------------------------------------------
            // 12. Registrar error de publicación
            // ----------------------------------------------------

            publication.MarkFailed(
                "GOOGLE_AMAPI_POLICY_PUBLISH_FAILED",
                exception.Message);

            await _dbContext.SaveChangesAsync(
                cancellationToken);

            _logger.LogError(
                exception,
                "Android policy publication failed. " +
                "OrganizationId={OrganizationId}, " +
                "PolicyId={PolicyId}, " +
                "PolicyVersion={PolicyVersion}",
                organizationId,
                policy.Id,
                policyVersion.VersionNumber);

            throw;
        }
    }

    // ============================================================
    // CONSULTAR PUBLICACIÓN ACTUAL EN TITANMDM
    // ============================================================

    public async Task<AndroidPolicyPublicationDto?>
        GetCurrentPublicationAsync(
            Guid organizationId,
            Guid policyId,
            CancellationToken cancellationToken = default)
    {
        if (organizationId == Guid.Empty ||
            policyId == Guid.Empty)
        {
            return null;
        }

        // --------------------------------------------------------
        // Obtener política actual
        // --------------------------------------------------------

        var policy =
            await _dbContext.Policies
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x =>
                        x.OrganizationId == organizationId &&
                        x.Id == policyId,
                    cancellationToken);

        if (policy is null)
        {
            return null;
        }

        if (policy.Platform != PolicyPlatform.Android)
        {
            return null;
        }

        // --------------------------------------------------------
        // Buscar publicación correspondiente a CurrentVersion
        // --------------------------------------------------------

        var publication =
            await _dbContext
                .AndroidPolicyPublications
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x =>
                        x.OrganizationId == organizationId &&
                        x.PolicyId == policyId &&
                        x.PolicyVersion == policy.CurrentVersion,
                    cancellationToken);

        if (publication is null)
        {
            return null;
        }

        return MapPublication(
            publication);
    }

    // ============================================================
    // VERIFICAR POLÍTICA DIRECTAMENTE CONTRA GOOGLE AMAPI
    // ============================================================

    public async Task<AndroidPolicyRemoteVerificationResult>
        VerifyRemoteAsync(
            Guid organizationId,
            Guid policyId,
            CancellationToken cancellationToken = default)
    {
        ValidateIdentifiers(
            organizationId,
            policyId);

        // --------------------------------------------------------
        // 1. Obtener política TitanMDM
        // --------------------------------------------------------

        var policy =
            await _dbContext.Policies
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x =>
                        x.OrganizationId == organizationId &&
                        x.Id == policyId,
                    cancellationToken)
            ?? throw new InvalidOperationException(
                "La política TitanMDM no existe.");

        if (policy.Platform != PolicyPlatform.Android)
        {
            throw new InvalidOperationException(
                "La política especificada no pertenece a Android.");
        }

        // --------------------------------------------------------
        // 2. Obtener publicación de la versión actual
        // --------------------------------------------------------

        var publication =
            await _dbContext
                .AndroidPolicyPublications
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x =>
                        x.OrganizationId == organizationId &&
                        x.PolicyId == policyId &&
                        x.PolicyVersion == policy.CurrentVersion,
                    cancellationToken)
            ?? throw new InvalidOperationException(
                "La versión actual todavía no ha sido publicada en Android Enterprise.");

        if (publication.Status !=
            AndroidPolicyPublicationStatus.Published)
        {
            throw new InvalidOperationException(
                $"La publicación se encuentra en estado {publication.Status}.");
        }

        // Publicación local (on-premise): no existe en Google; se informa
        // sin error para que la pantalla no muestre un fallo.
        if (IsLocalPublication(publication.GooglePolicyName))
        {
            return new AndroidPolicyRemoteVerificationResult(
                policy.Id,
                policy.CurrentVersion,
                publication.GooglePolicyId,
                publication.GooglePolicyName!,
                false,
                publication.CompiledPolicyJson ?? "{}");
        }

        // --------------------------------------------------------
        // 3. Obtener Enterprise
        // --------------------------------------------------------

        var enterprise =
            await GetActiveEnterpriseAsync(
                organizationId,
                cancellationToken);

        // --------------------------------------------------------
        // 4. Consultar Google AMAPI realmente
        // --------------------------------------------------------

        var remote =
            await _androidManagementClient
                .GetPolicyAsync(
                    enterprise.EnterpriseName!,
                    publication.GooglePolicyId,
                    cancellationToken);

        // --------------------------------------------------------
        // 5. Obtener nombre Google
        // --------------------------------------------------------

        var googlePolicyName =
            GetJsonString(
                remote,
                "name");

        if (string.IsNullOrWhiteSpace(
                googlePolicyName))
        {
            googlePolicyName =
                publication.GooglePolicyName;

            if (string.IsNullOrWhiteSpace(
                    googlePolicyName))
            {
                googlePolicyName =
                    $"{enterprise.EnterpriseName}/policies/{publication.GooglePolicyId}";
            }
        }

        _logger.LogInformation(
            "Android policy verified against Google AMAPI. " +
            "OrganizationId={OrganizationId}, " +
            "PolicyId={PolicyId}, " +
            "PolicyVersion={PolicyVersion}, " +
            "GooglePolicyName={GooglePolicyName}",
            organizationId,
            policy.Id,
            policy.CurrentVersion,
            googlePolicyName);

        return new AndroidPolicyRemoteVerificationResult(
            policy.Id,
            policy.CurrentVersion,
            publication.GooglePolicyId,
            googlePolicyName,
            true,
            remote.ToJsonString());
    }

    // ============================================================
    // OBTENER ANDROID ENTERPRISE ACTIVO
    // ============================================================

    /// <summary>
    /// Sin Android Enterprise las apps obligatorias se instalan desde el
    /// repositorio de TitanMDM (Aplicaciones › Catálogo), no desde Play
    /// Store. Se avisa qué paquetes no tienen APK para que no "falte la
    /// descarga" sin explicación. Nunca bloquea la publicación.
    /// </summary>
    private async Task AddMissingApkWarningAsync(
        Guid organizationId,
        string compiledPolicyJson,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        try
        {
            var plan = await AgentApplicationPlanner.BuildAsync(
                _dbContext,
                organizationId,
                compiledPolicyJson,
                cancellationToken);

            var missing = plan
                .OfType<JsonObject>()
                .Where(app => app["available"]?.GetValue<bool>() == false)
                .Select(app => app["packageName"]?.GetValue<string>())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList();

            if (missing.Count > 0)
            {
                warnings.Add(
                    "Sin APK en el Catálogo de TitanMDM, por eso no se descargan en las handhelds: " +
                    string.Join(", ", missing) +
                    ". Suba el APK en Aplicaciones › Catálogo y el agente lo instalará automáticamente.");
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(
                exception,
                "No se pudo comprobar los APK de las apps obligatorias.");
        }
    }

    private async Task<AndroidPolicyPublishResult> PublishLocallyAsync(
        AndroidPolicyPublication publication,
        Guid policyId,
        Guid policyVersionId,
        int versionNumber,
        string googlePolicyId,
        string reason,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        var localName =
            LocalPolicyNamePrefix + googlePolicyId;

        publication.MarkPublished(
            localName,
            new JsonObject
            {
                ["mode"] = "local",
                ["reason"] = reason,
            }.ToJsonString());

        await _dbContext.SaveChangesAsync(
            cancellationToken);

        warnings.Add(
            "Publicada en modo local (TitanMDM on-premise): los equipos con TitanMDM Agent la reciben desde este servidor. " +
            "No se envió a Google. Motivo: " + reason);

        _logger.LogInformation(
            "Android policy published locally. PolicyId={PolicyId}, Version={Version}, Reason={Reason}",
            policyId,
            versionNumber,
            reason);

        return new AndroidPolicyPublishResult(
            policyId,
            policyVersionId,
            versionNumber,
            publication.Id,
            publication.GooglePolicyId,
            localName,
            publication.Status.ToString(),
            warnings,
            publication.PublishedAtUtc ?? DateTime.UtcNow);
    }

    private void ResolveLauncherAssets(
        Guid organizationId,
        JsonNode googlePolicy,
        string? assetBaseUrl,
        List<string> warnings)
    {
        if (googlePolicy is not JsonObject policy ||
            policy["applications"] is not JsonArray applications)
        {
            return;
        }

        foreach (var configuration in applications
                     .OfType<JsonObject>()
                     .Select(application => application["managedConfiguration"] as JsonObject)
                     .Where(configuration => configuration is not null))
        {
            ResolveAssetKey(organizationId, configuration!, "titan_wallpaper_url", assetBaseUrl, warnings);
            ResolveAssetKey(organizationId, configuration!, "titan_logo_url", assetBaseUrl, warnings);
        }
    }

    private void ResolveAssetKey(
        Guid organizationId,
        JsonObject configuration,
        string key,
        string? assetBaseUrl,
        List<string> warnings)
    {
        var raw = configuration[key]?.GetValue<string>();
        var token = LauncherAssetStore.AssetToken(raw);
        if (token is null)
        {
            return;
        }

        if (!Guid.TryParse(token, out var assetId))
        {
            throw new InvalidOperationException("El recurso del launcher no es válido.");
        }

        var asset = _assets.Find(organizationId, assetId)
            ?? throw new InvalidOperationException(
                "El recurso del launcher no pertenece a esta organización.");

        if (!LauncherResourceUrlRules.TryCreateDistributionUri(
                assetBaseUrl,
                $"api/device/launcher-assets/{asset.Id:D}.{asset.Format}",
                out var normalized,
                out var error))
        {
            // Sin URL del servidor el recurso se omite: el launcher usa su
            // apariencia por defecto y la publicación no se bloquea.
            configuration.Remove(key);

            var message =
                "El logo/fondo del launcher se omitió: configure AndroidManagement:LauncherAssetBaseUrl " +
                "con la URL del servidor TitanMDM que alcanzan los equipos (" + (error ?? "URL no válida") + ").";

            if (!warnings.Contains(message))
            {
                warnings.Add(message);
            }

            return;
        }

        configuration[key] = normalized;
    }

    private async Task EnsureLauncherResourcesAuthorizedAsync(
        Guid organizationId,
        JsonNode googlePolicy,
        string? assetBaseUrl,
        CancellationToken cancellationToken)
    {
        var urls =
            AndroidPolicyCompiler.ReadLauncherResourceUrls(
                googlePolicy);

        if (urls.Count == 0)
        {
            return;
        }

        var organization =
            await _dbContext.Organizations
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.Id == organizationId,
                    cancellationToken);

        var assetHost = Uri.TryCreate(
                assetBaseUrl,
                UriKind.Absolute,
                out var assetBase)
            ? assetBase.IdnHost
            : string.Empty;

        var authorizedHosts =
            _options.LauncherResourceHosts
                .Append(organization?.PrimaryDomain ?? string.Empty)
                .Append(assetHost)
                .ToArray();

        if (authorizedHosts.All(string.IsNullOrWhiteSpace))
        {
            _logger.LogWarning(
                "Launcher resources published without a corporate host allowlist. OrganizationId={OrganizationId}",
                organizationId);
            return;
        }

        foreach (var url in urls)
        {
            if (!LauncherResourceUrlRules.HostIsAuthorized(
                    url,
                    authorizedHosts))
            {
                throw new InvalidOperationException(
                    "El recurso del launcher no pertenece a un host corporativo autorizado.");
            }
        }
    }

    private async Task<AndroidEnterpriseConfiguration>
        GetActiveEnterpriseAsync(
            Guid organizationId,
            CancellationToken cancellationToken)
    {
        var enterprise =
            await _dbContext
                .AndroidEnterpriseConfigurations
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x =>
                        x.OrganizationId == organizationId,
                    cancellationToken);

        if (enterprise is null)
        {
            throw new InvalidOperationException(
                "Android Enterprise no está configurado para esta organización.");
        }

        if (enterprise.Status !=
            AndroidEnterpriseStatus.Active)
        {
            throw new InvalidOperationException(
                $"Android Enterprise no está activo. Estado actual: {enterprise.Status}.");
        }

        if (string.IsNullOrWhiteSpace(
                enterprise.EnterpriseName))
        {
            throw new InvalidOperationException(
                "Android Enterprise está activo pero no contiene EnterpriseName.");
        }

        return enterprise;
    }

    // ============================================================
    // MAPEO ENTITY -> DTO
    // ============================================================

    private static AndroidPolicyPublicationDto
        MapPublication(
            AndroidPolicyPublication publication)
    {
        return new AndroidPolicyPublicationDto(
            publication.Id,
            publication.PolicyId,
            publication.PolicyVersionId,
            publication.PolicyVersion,
            publication.GooglePolicyId,
            publication.GooglePolicyName,
            publication.Status.ToString(),
            publication.CompiledPolicyJson,
            publication.GoogleResponseJson,
            publication.ErrorCode,
            publication.ErrorMessage,
            publication.CreatedAtUtc,
            publication.UpdatedAtUtc,
            publication.PublishedAtUtc,
            publication.LastAttemptAtUtc,
            publication.DeletedAtUtc);
    }

    // ============================================================
    // GENERAR GOOGLE POLICY ID
    // ============================================================

    private static string BuildGooglePolicyId(
        Guid policyId,
        int version)
    {
        if (policyId == Guid.Empty)
        {
            throw new ArgumentException(
                "PolicyId is required.",
                nameof(policyId));
        }

        if (version < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(version));
        }

        /*
         * Formato:
         *
         * titanmdm-xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx-v1
         */

        return
            $"titanmdm-{policyId:N}-v{version}";
    }

    // ============================================================
    // VALIDACIÓN DE IDENTIFICADORES
    // ============================================================

    private static void ValidateIdentifiers(
        Guid organizationId,
        Guid policyId)
    {
        if (organizationId == Guid.Empty)
        {
            throw new InvalidOperationException(
                "La organización no es válida.");
        }

        if (policyId == Guid.Empty)
        {
            throw new InvalidOperationException(
                "La política no es válida.");
        }
    }

    // ============================================================
    // JSON HELPERS
    // ============================================================

    private static string? GetJsonString(
        JsonNode node,
        string propertyName)
    {
        if (node[propertyName] is not
            JsonValue value)
        {
            return null;
        }

        return value.TryGetValue<string>(
            out var result)
            ? result
            : null;
    }
}
