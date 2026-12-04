using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using TitanMDM.Api.Controllers;
using TitanMDM.Api.Security.Hardening;
using TitanMDM.Application.Applications;
using TitanMDM.Application.Commands;
using TitanMDM.Infrastructure.Applications;
using TitanMDM.Infrastructure.Commands;
using TitanMDM.Infrastructure.Persistence;

namespace TitanMDM.IntegrationTests.Applications;

/// <summary>
/// POST /api/software-packages por HTTP real (Kestrel con sus límites por
/// defecto), con el mismo multipart que envía la consola.
/// </summary>
public sealed class SoftwarePackageHttpUploadTests
{
    private static async Task<(WebApplication App, HttpClient Client)> StartAsync(CapturingLoggerProvider? logs = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        if (logs is not null) builder.Logging.AddProvider(logs);
        builder.Services.AddValidationFailureLogging();
        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(SoftwarePackagesController).Assembly);
        builder.Services
            .AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuth>("Test", _ => { });
        builder.Services.AddAuthorization();

        var dbName = Guid.NewGuid().ToString("N");
        builder.Services.AddDbContext<TitanMdmDbContext>(options => options.UseInMemoryDatabase(dbName));
        builder.Services.AddScoped<IDeviceCommandNotifier, NullNotifier>();
        builder.Services.AddScoped<IDeviceCommandService, DeviceCommandService>();
        builder.Services.AddScoped<ISoftwareDeploymentService>(provider =>
            new SoftwareDeploymentService(
                provider.GetRequiredService<TitanMdmDbContext>(),
                provider.GetRequiredService<IDeviceCommandService>()));

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return (app, new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromMinutes(5) });
    }

    private static MultipartFormDataContent Form(Stream file, string fileName, string packageType = "APK")
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("WMS"), "name" },
            { new StringContent("4.3.0.0"), "version" },
            { new StringContent(packageType), "packageType" },
        };
        var content = new StreamContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.android.package-archive");
        form.Add(content, "file", fileName);
        return form;
    }

    [Fact]
    public async Task ApkRealDeMasDe30Mb_SeSubeSinError()
    {
        var path = Environment.GetEnvironmentVariable("TITAN_REAL_APK");
        if (path is null || !File.Exists(path)) return;

        var (app, client) = await StartAsync();
        await using var _ = app;

        await using var file = File.OpenRead(path);
        var response = await client.PostAsync("/api/software-packages", Form(file, Path.GetFileName(path)));
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"HTTP {(int)response.StatusCode}: {body}");
    }

    [Fact]
    public async Task ArchivoQueNoEsApk_DevuelveMotivoClaro()
    {
        var (app, client) = await StartAsync();
        await using var _ = app;

        await using var file = new MemoryStream(new byte[] { 1, 2, 3, 4 });
        var response = await client.PostAsync("/api/software-packages", Form(file, "falso.apk"));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("APK", body);
    }

    [Fact]
    public async Task SinVersion_Responde400ConElMotivoYQuedaEnElRegistro()
    {
        var logs = new CapturingLoggerProvider();
        var (app, client) = await StartAsync(logs);
        await using var _ = app;

        var form = new MultipartFormDataContent
        {
            { new StringContent("WMS"), "name" },
            { new StringContent("APK"), "packageType" },
            { new ByteArrayContent(new byte[] { 1 }), "file", "a.apk" },
        };

        var response = await client.PostAsync("/api/software-packages", form);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("errors", body);
        Assert.Contains("version", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(logs.Messages, message =>
            message.Contains("Solicitud rechazada por validación") &&
            message.Contains("/api/software-packages"));
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public System.Collections.Concurrent.ConcurrentBag<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Capture(this);

        public void Dispose()
        {
        }

        private sealed class Capture(CapturingLoggerProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel)) owner.Messages.Add(formatter(state, exception));
            }
        }
    }

    private sealed class TestAuth : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
            : base(options, logger, encoder)
        {
        }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity(
                new[]
                {
                    new Claim("organization_id", Guid.NewGuid().ToString()),
                    new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                },
                "Test");

            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "Test")));
        }
    }

    private sealed class NullNotifier : IDeviceCommandNotifier
    {
        public Task NotifyAvailableAsync(Guid deviceId, Guid commandId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task NotifyUpdatedAsync(DeviceCommandDto command, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
