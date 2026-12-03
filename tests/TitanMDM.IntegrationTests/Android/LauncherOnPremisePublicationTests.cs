using System.Net;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using TitanMDM.Api.Android;
using TitanMDM.Application.Commands;
using TitanMDM.Domain.Entities;
using TitanMDM.Domain.Enums;
using TitanMDM.Infrastructure.Android;
using TitanMDM.Infrastructure.Android.Policies;
using TitanMDM.Infrastructure.Commands;
using TitanMDM.Infrastructure.Persistence;

namespace TitanMDM.IntegrationTests.Android;

/// <summary>
/// Titan Launcher on-premise: publicar sin Google AMAPI ni D-U-N-S y
/// entregar el perfil a la CK65 por la cola local del TitanMDM Agent.
/// </summary>
public sealed class LauncherOnPremisePublicationTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private const string LauncherConfiguration =
        """
        {
          "android": {
            "launcher": { "enabled": true, "companyName": "CISA", "welcomeMessage": "WMS" },
            "applications": {
              "packages": [
                { "packageName": "com.microsoft.dynamics.wms", "label": "WMS", "installType": "FORCE_INSTALLED" }
              ]
            }
          }
        }
        """;

    private static TitanMdmDbContext Open() =>
        new(new DbContextOptionsBuilder<TitanMdmDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options);

    private static async Task<Policy> SeedPolicyAsync(TitanMdmDbContext db, Guid organizationId)
    {
        var policy = new Policy(organizationId, "WMS", null, PolicyPlatform.Android, UserId);
        policy.SetCurrentVersion(1);
        policy.Activate();
        db.Policies.Add(policy);
        db.PolicyVersions.Add(new PolicyVersion(organizationId, policy.Id, 1, LauncherConfiguration, UserId));
        await db.SaveChangesAsync();
        return policy;
    }

    private static AndroidPolicyPublisher CreatePublisher(
        TitanMdmDbContext db,
        AndroidManagementOptions options,
        HttpStatusCode googleStatus = HttpStatusCode.InternalServerError)
    {
        var client = new AndroidManagementClient(
            new HttpClient(new FixedHandler(googleStatus)),
            Options.Create(options),
            new StubTokenProvider(),
            NullLogger<AndroidManagementClient>.Instance);

        return new AndroidPolicyPublisher(
            db,
            new AndroidPolicyCompiler(),
            client,
            Options.Create(options),
            new LauncherAssetStore(new TestEnvironment(), Options.Create(options), db),
            NullLogger<AndroidPolicyPublisher>.Instance);
    }

    private static AndroidManagementOptions Options_(bool allowLocal = true) =>
        new() { ProjectId = "titan-test", MaxRetryAttempts = 0, AllowLocalPublication = allowLocal };

    [Fact]
    public async Task SinAndroidEnterprise_SePublicaEnModoLocal()
    {
        await using var db = Open();
        var organization = Guid.NewGuid();
        var policy = await SeedPolicyAsync(db, organization);

        var result = await CreatePublisher(db, Options_()).PublishAsync(organization, policy.Id);

        Assert.Equal("Published", result.Status);
        Assert.True(AndroidPolicyPublisher.IsLocalPublication(result.GooglePolicyName));
        Assert.Contains(result.Warnings, warning => warning.Contains("modo local"));

        var publication = await db.AndroidPolicyPublications.SingleAsync();
        Assert.Equal(AndroidPolicyPublicationStatus.Published, publication.Status);
        Assert.Contains("titan_launcher_enabled", publication.CompiledPolicyJson);
    }

    [Fact]
    public async Task AvisaLasAppsObligatoriasSinApkEnElCatalogo()
    {
        await using var db = Open();
        var organization = Guid.NewGuid();
        var policy = await SeedPolicyAsync(db, organization);

        var result = await CreatePublisher(db, Options_()).PublishAsync(organization, policy.Id);

        var warning = Assert.Single(result.Warnings, item => item.Contains("Sin APK en el Catálogo"));
        Assert.Contains("com.microsoft.dynamics.wms", warning);
        Assert.Equal("Published", result.Status);
    }

    [Fact]
    public async Task SiGoogleFalla_TambienQuedaPublicadaLocalmente()
    {
        await using var db = Open();
        var organization = Guid.NewGuid();
        var policy = await SeedPolicyAsync(db, organization);

        var enterprise = new AndroidEnterpriseConfiguration(organization, "titan-test");
        enterprise.Activate("enterprises/LC123", "CISA");
        db.AndroidEnterpriseConfigurations.Add(enterprise);
        await db.SaveChangesAsync();

        var result = await CreatePublisher(db, Options_(), HttpStatusCode.Unauthorized).PublishAsync(organization, policy.Id);

        Assert.Equal("Published", result.Status);
        Assert.True(AndroidPolicyPublisher.IsLocalPublication(result.GooglePolicyName));
        Assert.Contains(result.Warnings, warning => warning.Contains("Google Android Management no aceptó"));
    }

    [Fact]
    public async Task SinModoLocal_ConservaElComportamientoAnterior()
    {
        await using var db = Open();
        var organization = Guid.NewGuid();
        var policy = await SeedPolicyAsync(db, organization);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreatePublisher(db, Options_(allowLocal: false)).PublishAsync(organization, policy.Id));
    }

    [Fact]
    public async Task VerificarPublicacionLocal_NoFalla()
    {
        await using var db = Open();
        var organization = Guid.NewGuid();
        var policy = await SeedPolicyAsync(db, organization);
        var publisher = CreatePublisher(db, Options_());
        await publisher.PublishAsync(organization, policy.Id);

        var verification = await publisher.VerifyRemoteAsync(organization, policy.Id);

        Assert.False(verification.ExistsInGoogle);
    }

    [Fact]
    public async Task PublicacionLocal_SeAsignaALaCK65PorLaColaDelAgente()
    {
        await using var db = Open();
        var organization = Guid.NewGuid();
        var policy = await SeedPolicyAsync(db, organization);
        await CreatePublisher(db, Options_()).PublishAsync(organization, policy.Id);

        var ck65 = new Device(organization, "CK65-ALMACEN", DevicePlatform.Android, "21234B0001");
        ck65.CompleteEnrollment();
        db.Devices.Add(ck65);
        await db.SaveChangesAsync();

        var client = new AndroidManagementClient(
            new HttpClient(new FixedHandler(HttpStatusCode.InternalServerError)),
            Options.Create(Options_()),
            new StubTokenProvider(),
            NullLogger<AndroidManagementClient>.Instance);

        var assignments = new AndroidPolicyAssignmentService(
            db,
            client,
            NullLogger<AndroidPolicyAssignmentService>.Instance,
            new DeviceCommandService(db, new NullNotifier()));

        await assignments.AssignAsync(organization, policy.Id, ck65.Id, actorUserId: UserId);

        var command = await db.DeviceCommands.SingleAsync();
        Assert.Equal("APPLY_LAUNCHER_POLICY", command.CommandType);
        Assert.Contains("titan_launcher_enabled", command.PayloadJson);
    }

    [Theory]
    [InlineData(true, "Applied")]
    [InlineData(false, "Failed")]
    public async Task SiFaltanAppsPeroElLauncherSeAplico_LaAsignacionQuedaAplicada(bool launcherConfigured, string expected)
    {
        await using var db = Open();
        var organization = Guid.NewGuid();
        var policy = await SeedPolicyAsync(db, organization);
        await CreatePublisher(db, Options_()).PublishAsync(organization, policy.Id);

        var ck65 = new Device(organization, "CK65-ALMACEN", DevicePlatform.Android, "21234B0001");
        ck65.CompleteEnrollment();
        db.Devices.Add(ck65);
        await db.SaveChangesAsync();

        var client = new AndroidManagementClient(
            new HttpClient(new FixedHandler(HttpStatusCode.InternalServerError)),
            Options.Create(Options_()),
            new StubTokenProvider(),
            NullLogger<AndroidManagementClient>.Instance);

        await new AndroidPolicyAssignmentService(
                db,
                client,
                NullLogger<AndroidPolicyAssignmentService>.Instance,
                new DeviceCommandService(db, new NullNotifier()))
            .AssignAsync(organization, policy.Id, ck65.Id, actorUserId: UserId);

        var command = await db.DeviceCommands.SingleAsync();

        var agent = new DeviceCommandAgentService(db, null!, null!, null!, null!, new NullNotifier());
        await agent.MarkFailedAsync(
            ck65.Id,
            command.Id,
            "POLICY_APPS_FAILED",
            "Política aplicada, pero faltan apps: com.microsoft.dynamics.wms: APK_NOT_IN_REPOSITORY",
            $"{{\"launcherConfigured\":{(launcherConfigured ? "true" : "false")},\"launcherState\":\"Valid\"}}");

        var assignment = await db.DevicePolicyAssignments.SingleAsync();
        Assert.Equal(expected, assignment.Status.ToString());
        Assert.Equal("Failed", (await db.DeviceCommands.SingleAsync()).Status.ToString());
    }

    [Theory]
    [InlineData("POLICY_APPS_FAILED", "{\"launcherConfigured\":true,\"launcherState\":\"Valid\"}", true)]
    [InlineData("POLICY_APPS_FAILED", "{\"launcherConfigured\":true,\"launcherState\":\"Invalid\"}", false)]
    [InlineData("POLICY_APPS_FAILED", "{\"launcherConfigured\":false}", false)]
    [InlineData("INVALID_LAUNCHER_POLICY", "{\"launcherConfigured\":true}", false)]
    [InlineData("POLICY_APPS_FAILED", "no-json", false)]
    [InlineData("POLICY_APPS_FAILED", null, false)]
    public void ResultadoDelLauncher(string code, string? json, bool applied)
    {
        Assert.Equal(applied, LauncherCommandOutcome.LauncherWasApplied(code, json));
    }

    [Theory]
    [InlineData("http://172.21.20.14:8020", "http://172.21.20.14:8020/")]
    [InlineData("https://titanmdm.local/", "https://titanmdm.local/")]
    [InlineData("http://127.0.0.1:8020", null)]
    [InlineData("http://localhost:3020", null)]
    [InlineData("https://titanmdm.empresa.local", null)]
    [InlineData("ftp://172.21.20.14", null)]
    [InlineData("", null)]
    public void UrlBase_DescartaLoopbackYEjemplos(string candidate, string? expected)
    {
        Assert.Equal(expected, LauncherAssetBaseUrl.FirstUsable(candidate));
    }

    [Fact]
    public void UrlBase_SinConfiguracion_UsaLaDireccionDeLaConsola()
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("127.0.0.1", 8020);
        context.Request.Headers.Origin = "http://172.21.20.14:3020";

        var provider = new RequestLauncherAssetBaseUrlProvider(
            Options.Create(new AndroidManagementOptions()),
            new ConfigurationBuilder().Build(),
            new HttpContextAccessor { HttpContext = context });

        Assert.Equal("http://172.21.20.14:3020/", provider.Resolve());
    }

    [Fact]
    public void UrlBase_LaConfiguradaTienePrioridad()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Origin = "http://172.21.20.14:3020";

        var provider = new RequestLauncherAssetBaseUrlProvider(
            Options.Create(new AndroidManagementOptions { LauncherAssetBaseUrl = "http://172.21.20.14:8020" }),
            new ConfigurationBuilder().Build(),
            new HttpContextAccessor { HttpContext = context });

        Assert.Equal("http://172.21.20.14:8020/", provider.Resolve());
    }

    private sealed class FixedHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        public FixedHandler(HttpStatusCode status) => _status = status;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent("{\"error\":{\"message\":\"denied\"}}") });
    }

    private sealed class StubTokenProvider : IGoogleAndroidAccessTokenProvider
    {
        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult("token");
        public Task<bool> CanAuthenticateAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class NullNotifier : IDeviceCommandNotifier
    {
        public Task NotifyAvailableAsync(Guid deviceId, Guid commandId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task NotifyUpdatedAsync(DeviceCommandDto command, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "TitanMDM.Tests";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "titan-launcher-tests");
        public string EnvironmentName { get; set; } = "Test";
    }
}
