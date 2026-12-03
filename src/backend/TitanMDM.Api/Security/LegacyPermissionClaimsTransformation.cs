using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;

using TitanMDM.Application.Security;

namespace TitanMDM.Api.Security;

/// <summary>
/// Compatibilidad temporal para tokens emitidos antes de la
/// consolidación del catálogo RBAC: traduce los claims
/// "permission" con códigos heredados a sus equivalentes
/// canónicos (PermissionCatalog.LegacyMap).
///
/// Los tokens nuevos ya contienen solo códigos canónicos y no
/// se modifican. Los tokens de acceso duran minutos, así que esta
/// clase puede retirarse en una versión posterior.
/// </summary>
public sealed class LegacyPermissionClaimsTransformation
    : IClaimsTransformation
{
    private const string PermissionClaim = "permission";

    public Task<ClaimsPrincipal> TransformAsync(
        ClaimsPrincipal principal)
    {
        if (principal.Identity is not ClaimsIdentity { IsAuthenticated: true } identity)
        {
            return Task.FromResult(principal);
        }

        var granted =
            principal
                .FindAll(PermissionClaim)
                .Select(claim => claim.Value)
                .ToList();

        if (!granted.Any(PermissionCatalog.LegacyMap.ContainsKey))
        {
            return Task.FromResult(principal);
        }

        var present =
            granted.ToHashSet(
                StringComparer.OrdinalIgnoreCase);

        foreach (var code in PermissionCatalog.TranslateLegacy(granted))
        {
            if (present.Add(code))
            {
                identity.AddClaim(
                    new Claim(
                        PermissionClaim,
                        code));
            }
        }

        return Task.FromResult(principal);
    }
}
