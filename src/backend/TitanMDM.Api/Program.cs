using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

using TitanMDM.Api.AI;
using TitanMDM.Api.Hubs;
using TitanMDM.Api.Ponches;
using TitanMDM.Api.RemoteSupport;
using TitanMDM.Api.Security;
using TitanMDM.Api.Security.Hardening;
using TitanMDM.Api.Services;
using TitanMDM.Api.Inventory;
using TitanMDM.Application.Contracts.Persistence;
using TitanMDM.Application.Commands;
using TitanMDM.Application.Location;

using TitanMDM.Infrastructure.DependencyInjection;
using TitanMDM.Infrastructure.Automation.Enterprise;
using TitanMDM.Infrastructure.Location;
using TitanMDM.Infrastructure.Persistence;

// ============================================================================
// WINDOWS SERVICE (produccion IIS)
//
// Como servicio, el directorio de trabajo es System32: el content root se
// fija a la carpeta publicada para encontrar appsettings*.json. En
// desarrollo (dotnet run) el comportamiento no cambia.
// ============================================================================

var runningAsWindowsService =
    Microsoft.Extensions.Hosting.WindowsServices
        .WindowsServiceHelpers
        .IsWindowsService();

var builder =
    WebApplication.CreateBuilder(
        new WebApplicationOptions
        {
            Args = args,
            ContentRootPath =
                runningAsWindowsService
                    ? AppContext.BaseDirectory
                    : null
        });

builder.Host.UseWindowsService(
    options =>
    {
        options.ServiceName =
            Environment.GetEnvironmentVariable(
                "TITAN_WINDOWS_SERVICE_NAME")
            ?? "TitanMDMService";
    });

// ============================================================================
// ENVIRONMENT / CONFIGURATION
// ============================================================================

var environment =
    builder.Environment;

var configuration =
    builder.Configuration;

var isDevelopment =
    environment.IsDevelopment();

var applicationName =
    configuration["Application:Name"]
    ?? "TitanMDM";

var applicationVersion =
    configuration["Application:Version"]
    ?? "1.0.0";

var frontendUrl =
    configuration["Application:FrontendUrl"];

// ============================================================================
// DATA PROTECTION
// ============================================================================

var keyRingPath =
    configuration[
        "DataProtection:KeyRingPath"];

if (string.IsNullOrWhiteSpace(
        keyRingPath))
{
    keyRingPath =
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder
                    .CommonApplicationData),
            "TitanMDM",
            "DataProtectionKeys");
}

Directory.CreateDirectory(
    keyRingPath);

var dataProtection =
    builder.Services
        .AddDataProtection()
        .SetApplicationName(
            "TitanMDM")
        .PersistKeysToFileSystem(
            new DirectoryInfo(
                keyRingPath));

// Las claves NUEVAS se cifran en reposo con DPAPI (ambito maquina: el
// servicio y la instancia de desarrollo del mismo equipo las comparten).
// Las claves existentes sin cifrar se siguen leyendo, asi que no se
// invalidan sesiones ni secretos protegidos.
if (OperatingSystem.IsWindows() &&
    configuration.GetValue(
        "DataProtection:ProtectKeysWithDpapi",
        true))
{
    dataProtection.ProtectKeysWithDpapi(
        protectToLocalMachine: true);
}

// ============================================================================
// MVC / API
// ============================================================================

builder.Services.AddControllers(
    options =>
    {
        options.Filters.Add<
            HelpdeskAudienceFilter>();
    });

if (isDevelopment)
{
    builder.Services.AddOpenApi();
}

// ============================================================================
// CACHE
//
// IMPORTANTE:
// TODA la configuraciÃ³n DI debe existir ANTES de builder.Build().
// ============================================================================

builder.Services.AddMemoryCache();

// ============================================================================
// HARDENING: rate limiting, bloqueo de login, errores (ProblemDetails)
// ============================================================================

builder.Services.AddTitanRateLimiting(
    configuration);

builder.Services.AddSingleton(
    TimeProvider.System);

builder.Services.AddSingleton(
    configuration
        .GetSection(LoginLockoutOptions.SectionName)
        .Get<LoginLockoutOptions>()
    ?? new LoginLockoutOptions());

builder.Services.AddSingleton<
    LoginLockoutService>();

builder.Services.AddTitanErrorHandling();

// ============================================================================
// SIGNALR
// ============================================================================

builder.Services.AddSignalR(
    options =>
    {
        options.MaximumReceiveMessageSize =
            configuration.GetValue<long?>(
                "SignalR:MaximumReceiveMessageSizeBytes")
            ??
            8L * 1024L * 1024L;

        options.EnableDetailedErrors =
            isDevelopment &&
            configuration.GetValue<bool>(
                "SignalR:EnableDetailedErrors");

        options.KeepAliveInterval =
            TimeSpan.FromSeconds(
                configuration.GetValue<int?>(
                    "SignalR:KeepAliveSeconds")
                ??
                10);

        options.ClientTimeoutInterval =
            TimeSpan.FromSeconds(
                configuration.GetValue<int?>(
                    "SignalR:ClientTimeoutSeconds")
                ??
                30);
    })
    .AddMessagePackProtocol();

// ============================================================================
// OPENROUTER / AI
// ============================================================================

builder.Services.AddTitanOpenRouter(
    configuration);

// ============================================================================
// TITANMDM INFRASTRUCTURE
// ============================================================================

builder.Services.AddTitanMdmInfrastructure(
    configuration);

builder.Services.AddTitanAutomationPlatform(
    configuration);

builder.Services.AddTitanAuthorization();

// ============================================================================
// REMOTE SUPPORT / WINDOWS SERVICES
// ============================================================================

builder.Services.AddSingleton<
    RemoteSupportNotifier>();

builder.Services.AddSingleton<
    IDeviceCommandNotifier,
    DeviceCommandSignalRNotifier>();

builder.Services.AddSingleton<
    ILocationUpdateNotifier,
    LocationSignalRNotifier>();

builder.Services.AddHostedService<
    DeviceCommandExpirationService>();

builder.Services.AddHostedService<
    LocationCleanupBackgroundService>();

builder.Services.AddSingleton<
    RemoteHostTokenService>();

builder.Services.Configure<
    WindowsAgentDistributionOptions>(
        configuration.GetSection(
            WindowsAgentDistributionOptions
                .SectionName));

builder.Services.AddSingleton<
    IWindowsAgentDistributionService,
    WindowsAgentDistributionService>();

builder.Services.AddScoped<
    SessionSecurityService>();

builder.Services.AddScoped<
    RbacAuditFilter>();

builder.Services.AddSingleton<
    RemoteSupportConnectionRegistry>();

builder.Services.AddScoped<
    RemoteSupportParticipantService>();

builder.Services.AddScoped<
    RemoteControlLeaseService>();

// ============================================================================
// HELPDESK INTELLIGENCE + BACKGROUND SERVICES
// ============================================================================

builder.Services.AddScoped<
    HelpdeskRequesterIntelligenceService>();

builder.Services.AddScoped<
    HelpdeskAiRoutingEnrichmentService>();

builder.Services.AddSingleton<
    HelpdeskRoutingWorkerState>();

builder.Services.AddHostedService<
    HelpdeskMonitoringService>();

// Requester and AI enrichment are coordinated by HelpdeskRoutingWorker under
// the same persisted claim, before deterministic technician selection.

builder.Services.AddHostedService<
    HelpdeskRoutingWorker>();

// ITAM: "hoy" se evalua en la zona del negocio (Inventory:TimeZoneId).
builder.Services.AddSingleton(
    new TitanMDM.Infrastructure.Persistence.ItamDateRules(
        configuration["Inventory:TimeZoneId"]));

builder.Services.AddScoped<
    IInventoryService, InventoryService>();

builder.Services.AddScoped<
    TitanMDM.Infrastructure.Reports.InventoryRecordsExport>();

// 400 automáticos de validación: quedan en el registro con su motivo.
builder.Services.AddValidationFailureLogging();

// Titan Launcher on-premise: URL base de logo/fondo con respaldo a la
// dirección del servidor que usa la consola.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<
    TitanMDM.Infrastructure.Android.Policies.ILauncherAssetBaseUrlProvider,
    TitanMDM.Api.Android.RequestLauncherAssetBaseUrlProvider>();

builder.Services.AddHostedService<
    HelpdeskMailWorker>();

builder.Services.AddHostedService<
    HelpdeskOutboundEmailWorker>();



// ============================================================================
// CORS
// ============================================================================

var allowedOrigins =
    configuration
        .GetSection(
            "Cors:AllowedOrigins")
        .Get<string[]>()
    ??
    Array.Empty<string>();

builder.Services.AddCors(
    options =>
    {
        options.AddPolicy(
            "TitanMdmFrontend",
            policy =>
            {
                if (allowedOrigins.Length == 0)
                {
                    if (!isDevelopment)
                    {
                        throw new InvalidOperationException(
                            "Cors:AllowedOrigins debe contener al menos " +
                            "un origen en ambientes no Development.");
                    }

                    allowedOrigins =
                    [
                        "http://localhost:3020"
                    ];
                }

                policy
                    .WithOrigins(
                        allowedOrigins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
    });

// ============================================================================
// FORWARDED HEADERS
// IIS / REVERSE PROXY
// ============================================================================

builder.Services.Configure<
    ForwardedHeadersOptions>(
        options =>
        {
            options.ForwardedHeaders =
                ForwardedHeaders
                    .XForwardedFor
                |
                ForwardedHeaders
                    .XForwardedProto;
        });

// ============================================================================
// PONCHES / BIOMETRIC EDGE SERVICE
// ============================================================================

builder.Services
    .AddOptions<PonchesOptions>()
    .Bind(
        configuration.GetSection(
            PonchesOptions.SectionName));

// Python (Ponches / Fiorella) supervisado por el API: lo lanza si no está
// corriendo, lo reinicia si cae y lo termina al detener el API.
builder.Services
    .AddOptions<PythonServiceOptions>()
    .Bind(
        configuration.GetSection(
            PythonServiceOptions.SectionName));

builder.Services.AddHostedService<
    PythonServiceSupervisor>();

// ----------------------------------------------------------------------------
// PONCHES CACHE
//
// El navegador nunca consulta directamente BioTime o Python.
//
// React
//   â†“
// TitanMDM API
//   â†“
// Memory Cache
//   â†“
// Ponches Gateway
//   â†“
// Python Edge
//   â†“
// BioTime / ZKTeco
//
// Operaciones de escritura NO deben reutilizar respuestas cacheadas.
// ----------------------------------------------------------------------------

builder.Services
    .AddOptions<PonchesCacheOptions>()
    .Bind(
        configuration.GetSection(
            PonchesCacheOptions.SectionName));

builder.Services.AddSingleton<
    IPonchesQueryCache,
    PonchesQueryCache>();

// ----------------------------------------------------------------------------
// PONCHES HTTP GATEWAY
// ----------------------------------------------------------------------------

builder.Services
    .AddHttpClient<
        IPonchesGateway,
        PonchesGateway>(
        client =>
        {
            /*
             * El timeout real es controlado
             * por PonchesGateway mediante
             * CancellationTokenSource.
             *
             * Esto permite tiempos diferentes
             * para:
             *
             * - consultas
             * - SQL
             * - sincronizaciÃ³n
             * - operaciones ZKTeco
             */
            client.Timeout =
                Timeout.InfiniteTimeSpan;

            client
                .DefaultRequestHeaders
                .UserAgent
                .ParseAdd(
                    "TitanMDM-PonchesGateway/1.0");
        });

// ============================================================================
// INVENTORY HTTP GATEWAY
// ============================================================================

builder.Services
    .AddHttpClient<
        IInventoryGateway,
        InventoryGateway>(
    client =>
    {
        client.Timeout =
            Timeout.InfiniteTimeSpan;

        client
            .DefaultRequestHeaders
            .UserAgent
            .ParseAdd(
                "TitanMDM-InventoryGateway/1.0");
    });

// ============================================================================
// IMPORTANTE
//
// NO AGREGAR builder.Services DESPUÃ‰S DE ESTE PUNTO.
// ============================================================================

// ----------------------------------------------------------------------------
// PROCESOS EN SEGUNDO PLANO (una sola instancia activa)
//
// Correo de Helpdesk, automatizaciones, enrutamiento, avisos, expiración de
// comandos y el supervisor de Python no coordinan entre instancias. Si otra
// instancia (el servicio TitanMDMService) ya los ejecuta sobre la misma base,
// esta se inicia con BackgroundWorkers:Enabled=false y solo atiende HTTP y
// SignalR: así no se duplican tickets, correos ni acciones.
// ----------------------------------------------------------------------------

if (!configuration.GetValue(
        "BackgroundWorkers:Enabled",
        true))
{
    var ownWorkers =
        builder.Services
            .Where(descriptor =>
                descriptor.ServiceType ==
                    typeof(IHostedService)
                &&
                descriptor.ImplementationType?.Namespace?
                    .StartsWith(
                        "TitanMDM",
                        StringComparison.Ordinal) == true)
            .ToList();

    foreach (var descriptor in ownWorkers)
    {
        builder.Services.Remove(descriptor);
    }

    Console.WriteLine(
        $"BackgroundWorkers:Enabled=false: {ownWorkers.Count} procesos en segundo plano desactivados en esta instancia.");
}

// ----------------------------------------------------------------------------
// BOOTSTRAP DE BASE DE DATOS COMO HOSTED SERVICE
//
// Se registra DESPUES del filtro anterior para que tambien se ejecute en la
// instancia HTTP-only. Al correr dentro del ciclo de vida del host, el SCM ya
// reporto el servicio como iniciado: los reintentos exponenciales de SQL
// Server no disparan el error 1053 por timeout de arranque.
// ----------------------------------------------------------------------------

builder.Services.AddHostedService<
    StartupBootstrapService>();

var app =
    builder.Build();

// ============================================================================
// HTTP PIPELINE
// ============================================================================

app.UseForwardedHeaders();

app.UseTitanHardening();

if (!app.Environment
        .IsDevelopment())
{
    app.UseHsts();

    if (configuration.GetValue(
            "Security:RequireHttps",
            true))
    {
        app.UseHttpsRedirection();
    }
}

if (app.Environment
        .IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors(
    "TitanMdmFrontend");

app.UseRateLimiter();

app.UseAuthentication();

app.UseAuthorization();

// ============================================================================
// API CONTROLLERS
// ============================================================================

app.MapControllers();

// ============================================================================
// SIGNALR
// ============================================================================

app.MapHub<
    RemoteSupportHub>(
        RemoteSupportHub.Route);

app.MapHub<
    DeviceCommandHub>(
        DeviceCommandHub.Route,
        options =>
        {
            options.CloseOnAuthenticationExpiration = true;
        });

// ============================================================================
// ROOT INFORMATION
// ============================================================================

app.MapGet(
    "/",
    () =>
    {
        return Results.Ok(
            new
            {
                application =
                    applicationName,

                service =
                    "TitanMDM.Api",

                version =
                    applicationVersion,

                environment =
                    environment
                        .EnvironmentName,

                status =
                    "Running",

                frontend =
                    frontendUrl,

                health =
                    "/api/health",

                readiness =
                    "/api/health/ready",

                liveness =
                    "/api/health/live",

                ponchesHealth =
                    "/api/ponches/health",

                windowsAgentPackage =
                    "/api/enrollment/windows/package",

                windowsInstaller =
                    "/api/enrollment/windows/installer",

                remoteSupportHub =
                    RemoteSupportHub.Route,

                deviceCommandHub =
                    DeviceCommandHub.Route,

                utc =
                    DateTime.UtcNow
            });
    });

// ============================================================================
// LIVENESS
// ============================================================================

app.MapGet(
    "/api/health/live",
    () =>
    {
        return Results.Ok(
            new
            {
                service =
                    "TitanMDM.Api",

                status =
                    "Alive",

                utc =
                    DateTime.UtcNow
            });
    });

// ============================================================================
// READINESS
// ============================================================================

app.MapGet(
    "/api/health/ready",
    async (
        TitanMdmDbContext dbContext,
        CancellationToken cancellationToken) =>
    {
        try
        {
            var databaseAvailable =
                await dbContext
                    .Database
                    .CanConnectAsync(
                        cancellationToken);

            if (!databaseAvailable)
            {
                return Results.Json(
                    new
                    {
                        service =
                            "TitanMDM.Api",

                        status =
                            "Unhealthy",

                        database =
                            "Unavailable",

                        utc =
                            DateTime.UtcNow
                    },
                    statusCode:
                        StatusCodes
                            .Status503ServiceUnavailable);
            }

            return Results.Ok(
                new
                {
                    service =
                        "TitanMDM.Api",

                    status =
                        "Ready",

                    database =
                        "Available",

                    utc =
                        DateTime.UtcNow
                });
        }
        catch
        {
            return Results.Json(
                new
                {
                    service =
                        "TitanMDM.Api",

                    status =
                        "Unhealthy",

                    database =
                        "Unavailable",

                    utc =
                        DateTime.UtcNow
                },
                statusCode:
                    StatusCodes
                        .Status503ServiceUnavailable);
        }
    });

// ============================================================================
// GENERAL HEALTH
// ============================================================================

app.MapGet(
    "/api/health",
    async (
        TitanMdmDbContext dbContext,
        CancellationToken cancellationToken) =>
    {
        bool databaseAvailable;

        try
        {
            databaseAvailable =
                await dbContext
                    .Database
                    .CanConnectAsync(
                        cancellationToken);
        }
        catch
        {
            databaseAvailable =
                false;
        }

        var status =
            databaseAvailable
                ? "Healthy"
                : "Unhealthy";

        var response =
            new
            {
                service =
                    "TitanMDM.Api",

                status,

                database =
                    databaseAvailable
                        ? "Available"
                        : "Unavailable",

                signalR =
                    "Enabled",

                remoteSupport =
                    "Enabled",

                windowsAgentDistribution =
                    "Enabled",

                ponchesGateway =
                    "Enabled",

                memoryCache =
                    "Enabled",

                utc =
                    DateTime.UtcNow
            };

        return databaseAvailable
            ? Results.Ok(
                response)
            : Results.Json(
                response,
                statusCode:
                    StatusCodes
                        .Status503ServiceUnavailable);
    });

// ============================================================================
// STARTUP PORT VERIFICATION
//
// Si el servidor acaba de reiniciar y el puerto aun esta siendo liberado por
// la instancia anterior, se espera con backoff exponencial en lugar de dejar
// que Kestrel falle inmediatamente.
// ============================================================================

await StartupResilience.WaitForHttpPortsAsync(
    app.Configuration,
    app.Logger,
    runningAsWindowsService);

// ============================================================================
// RUN
// ============================================================================

app.Run();

// ============================================================================
// TEST HOST SUPPORT
// ============================================================================

public partial class Program
{
}




