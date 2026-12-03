using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using TitanMDM.Api.AI;
using TitanMDM.Api.AI.Assistant;
using TitanMDM.Application.Assistant;
using TitanMDM.Application.Security;
using TitanMDM.Domain.Entities;
using TitanMDM.Infrastructure.Persistence;

namespace TitanMDM.IntegrationTests.Assistant;

/// <summary>
/// Titan siempre contesta (modelo de respaldo) y un SuperAdmin nunca
/// queda restringido.
/// </summary>
public sealed class TitanAssistantReliabilityTests
{
    private static AssistantProviderRequest Request() =>
        new("system", new[] { new AssistantProviderMessage("user", "hola") }, 0.2, 200, true, null);

    private static OpenRouterAssistantProvider Provider(FakeOpenRouter ai, string assistantModel, string model) =>
        new(ai, Options.Create(new OpenRouterOptions
        {
            Enabled = true,
            EnableAssistant = true,
            AssistantModel = assistantModel,
            Model = model,
        }));

    [Fact]
    public async Task SiElModeloPrincipalFalla_UsaElDeRespaldo()
    {
        var ai = new FakeOpenRouter(model =>
            model == "big:free"
                ? throw new OpenRouterUnavailableException("429")
                : "{\"toolCalls\":[],\"answer\":\"hola\"}");

        var response = await Provider(ai, "big:free", "openrouter/free").CompleteAsync(Request());

        Assert.Equal("openrouter/free", response.Model);
        Assert.Contains("hola", response.Content);
        Assert.Equal(new[] { "big:free", "openrouter/free" }, ai.Calls);
    }

    [Fact]
    public async Task SiElPrincipalRespondeVacio_UsaElDeRespaldo()
    {
        var ai = new FakeOpenRouter(model => model == "big:free" ? "" : "ok");

        var response = await Provider(ai, "big:free", "openrouter/free").CompleteAsync(Request());

        Assert.Equal("ok", response.Content);
    }

    [Fact]
    public async Task SiElPrincipalResponde_NoLlamaAlRespaldo()
    {
        var ai = new FakeOpenRouter(_ => "ok");

        await Provider(ai, "big:free", "openrouter/free").CompleteAsync(Request());

        Assert.Equal(new[] { "big:free" }, ai.Calls);
    }

    [Fact]
    public async Task SinModeloDistinto_NoHayRespaldo()
    {
        var ai = new FakeOpenRouter(_ => throw new OpenRouterUnavailableException("caído"));

        await Assert.ThrowsAsync<OpenRouterUnavailableException>(() =>
            Provider(ai, "openrouter/free", "openrouter/free").CompleteAsync(Request()));

        Assert.Single(ai.Calls);
    }

    [Fact]
    public async Task SiElUsuarioCancela_NoReintenta()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        var ai = new FakeOpenRouter(_ => throw new OperationCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Provider(ai, "big:free", "openrouter/free").CompleteAsync(Request(), cancelled.Token));

        Assert.Single(ai.Calls);
    }

    [Theory]
    [InlineData("SuperAdmin")]
    [InlineData("Super Admin")]
    public async Task SuperAdminSinRegistroDeHabilitacion_TieneElAsistenteYTodosLosPermisos(string roleName)
    {
        await using var db = new TitanMdmDbContext(
            new DbContextOptionsBuilder<TitanMdmDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options);

        var organization = Guid.NewGuid();
        var user = new User(organization, "Admin", "Total", "admin@example.com");
        var role = new Role(organization, roleName);
        db.Users.Add(user);
        db.Roles.Add(role);
        db.UserRoles.Add(new UserRole(user.Id, role.Id));
        await db.SaveChangesAsync();

        var principal = await new AssistantPrincipalResolver(db).ResolveAsync(
            new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity(
                    new[]
                    {
                        new System.Security.Claims.Claim("organization_id", organization.ToString()),
                        new System.Security.Claims.Claim("sub", user.Id.ToString()),
                    },
                    "test")));

        Assert.NotNull(principal);
        Assert.True(principal!.AssistantEnabled);
        Assert.True(principal.HasPermission(PermissionCodes.Devices.Commands));
        Assert.True(principal.HasPermission(PermissionCodes.Geofencing.Manage));
    }

    [Fact]
    public async Task UsuarioNormalSinHabilitacion_SigueSinAsistente()
    {
        await using var db = new TitanMdmDbContext(
            new DbContextOptionsBuilder<TitanMdmDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options);

        var organization = Guid.NewGuid();
        var user = new User(organization, "Op", "Uno", "op@example.com");
        var role = new Role(organization, "Operador");
        db.Users.Add(user);
        db.Roles.Add(role);
        db.UserRoles.Add(new UserRole(user.Id, role.Id));
        await db.SaveChangesAsync();

        var principal = await new AssistantPrincipalResolver(db).ResolveAsync(
            new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity(
                    new[]
                    {
                        new System.Security.Claims.Claim("organization_id", organization.ToString()),
                        new System.Security.Claims.Claim("sub", user.Id.ToString()),
                    },
                    "test")));

        Assert.False(principal!.AssistantEnabled);
    }

    private sealed class FakeOpenRouter : IOpenRouterAiService
    {
        private readonly Func<string, string> _respond;

        public FakeOpenRouter(Func<string, string> respond) => _respond = respond;

        public List<string> Calls { get; } = new();

        public bool IsEnabled => true;

        public Task<bool> CheckHealthAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<string> CompleteAsync(OpenRouterRequest request, CancellationToken cancellationToken = default)
        {
            Calls.Add(request.Model ?? "");
            return Task.FromResult(_respond(request.Model ?? ""));
        }
    }
}
