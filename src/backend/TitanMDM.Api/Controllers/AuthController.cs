using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TitanMDM.Api.Security.Hardening;
using TitanMDM.Application.Authentication;
using TitanMDM.Application.Interfaces;

namespace TitanMDM.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController
    : ControllerBase
{
    private readonly IAuthenticationService
        _authenticationService;

    private readonly LoginLockoutService
        _lockout;

    private readonly ILogger<AuthController>
        _logger;

    public AuthController(
        IAuthenticationService authenticationService,
        LoginLockoutService lockout,
        ILogger<AuthController> logger)
    {
        _authenticationService =
            authenticationService;

        _lockout =
            lockout;

        _logger =
            logger;
    }

    [AllowAnonymous]
    [EnableRateLimiting(TitanRateLimitPolicies.Auth)]
    [HttpPost("login")]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(
                request.Email) ||
            string.IsNullOrWhiteSpace(
                request.Password))
        {
            return BadRequest(
                new
                {
                    message =
                        "Email and password are required."
                });
        }

        var remaining =
            _lockout.GetRemainingLockout(
                request.Email);

        if (remaining is not null)
        {
            return LockedOut(
                remaining.Value);
        }

        var result =
            await _authenticationService.LoginAsync(
                request,
                GetIpAddress(),
                cancellationToken);

        if (result is null)
        {
            var lockout =
                _lockout.RegisterFailure(
                    request.Email);

            _logger.LogWarning(
                "Failed login for {Email} from {RemoteIp}.",
                LoginLockoutService.NormalizeKey(request.Email),
                GetIpAddress());

            if (lockout is not null)
            {
                _logger.LogWarning(
                    "Account {Email} temporarily locked for {Seconds} s after repeated failed logins.",
                    LoginLockoutService.NormalizeKey(request.Email),
                    (int)lockout.Value.TotalSeconds);
            }

            return Unauthorized(
                new
                {
                    message =
                        "Invalid email or password."
                });
        }

        _lockout.RegisterSuccess(
            request.Email);

        return Ok(result);
    }

    private ObjectResult LockedOut(
        TimeSpan remaining)
    {
        var seconds =
            (int)Math.Ceiling(
                remaining.TotalSeconds);

        Response.Headers.RetryAfter =
            seconds.ToString(
                System.Globalization.CultureInfo.InvariantCulture);

        return StatusCode(
            StatusCodes.Status429TooManyRequests,
            new
            {
                message =
                    $"Demasiados intentos fallidos. Intente de nuevo en {seconds} segundos.",
                retryAfterSeconds = seconds
            });
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(
        [FromBody] RefreshRequest request,
        CancellationToken cancellationToken)
    {
        var result =
            await _authenticationService.RefreshAsync(
                request.RefreshToken,
                GetIpAddress(),
                cancellationToken);

        if (result is null)
        {
            return Unauthorized(
                new
                {
                    message =
                        "Invalid or expired refresh token."
                });
        }

        return Ok(result);
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(
        [FromBody] RefreshRequest request,
        CancellationToken cancellationToken)
    {
        await _authenticationService.LogoutAsync(
            request.RefreshToken,
            GetIpAddress(),
            cancellationToken);

        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me(
        CancellationToken cancellationToken)
    {
        var value =
            User.FindFirstValue(
                ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(
                value,
                out var userId))
        {
            return Unauthorized();
        }

        var result =
            await _authenticationService
                .GetCurrentUserAsync(
                    userId,
                    cancellationToken);

        if (result is null)
            return Unauthorized();

        return Ok(result);
    }

    private string? GetIpAddress()
    {
        return HttpContext
            .Connection
            .RemoteIpAddress?
            .ToString();
    }
}

public sealed record RefreshRequest(
    string RefreshToken);