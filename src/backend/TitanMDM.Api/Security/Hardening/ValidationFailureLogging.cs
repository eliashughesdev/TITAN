using Microsoft.AspNetCore.Mvc;

namespace TitanMDM.Api.Security.Hardening;

public static class ValidationFailureLogging
{
    public const string Category = "TitanMDM.Api.Validation";

    /// <summary>
    /// Las respuestas 400 automáticas de [ApiController] quedan en el registro
    /// con su motivo (por ejemplo "Failed to read the request form" cuando se
    /// corta la subida de un APK). El formato de la respuesta no cambia.
    /// </summary>
    public static IServiceCollection AddValidationFailureLogging(this IServiceCollection services)
    {
        services.PostConfigure<ApiBehaviorOptions>(options =>
        {
            var original = options.InvalidModelStateResponseFactory;

            options.InvalidModelStateResponseFactory = context =>
            {
                var errors = context.ModelState
                    .Where(entry => entry.Value?.Errors.Count > 0)
                    .Select(entry =>
                        $"{entry.Key}: {string.Join(" | ", entry.Value!.Errors.Select(error => error.ErrorMessage))}");

                context.HttpContext.RequestServices
                    .GetService<ILoggerFactory>()
                    ?.CreateLogger(Category)
                    .LogWarning(
                        "Solicitud rechazada por validación. Ruta={Path}, Errores={Errors}",
                        context.HttpContext.Request.Path.Value,
                        string.Join("; ", errors));

                return original(context);
            };
        });

        return services;
    }
}
