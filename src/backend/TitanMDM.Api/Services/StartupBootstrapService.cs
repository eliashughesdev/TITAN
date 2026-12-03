using TitanMDM.Infrastructure.Persistence.Bootstrap;

namespace TitanMDM.Api.Services;

/// <summary>
/// Bootstrap de base de datos dentro del ciclo de vida del host.
///
/// No se ejecuta antes de <c>app.Run()</c> a proposito: el Administrador de
/// Control de Servicios ya marca el servicio como iniciado cuando arranca el
/// host, de modo que los reintentos largos de SQL Server (servidor recien
/// reiniciado) no provocan el error 1053 de timeout de arranque.
/// </summary>
public sealed class StartupBootstrapService : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public StartupBootstrapService(
        IServiceScopeFactory scopeFactory)
    {
        _scopeFactory =
            scopeFactory;
    }

    public async Task StartAsync(
        CancellationToken cancellationToken)
    {
        using var scope =
            _scopeFactory
                .CreateScope();

        var bootstrapper =
            scope
                .ServiceProvider
                .GetRequiredService<
                    DatabaseBootstrapper>();

        await bootstrapper
            .BootstrapAsync(
                cancellationToken);
    }

    public Task StopAsync(
        CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
