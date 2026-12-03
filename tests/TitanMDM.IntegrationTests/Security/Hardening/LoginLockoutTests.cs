using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging.Abstractions;

using TitanMDM.Api.Controllers;
using TitanMDM.Api.Security.Hardening;
using TitanMDM.Application.Authentication;
using TitanMDM.Application.Interfaces;

namespace TitanMDM.IntegrationTests.Security.Hardening;

public sealed class LoginLockoutServiceTests
{
    private readonly ManualTimeProvider _time = new();

    private LoginLockoutService Create(
        bool enabled = true,
        int maxFailed = 3,
        int baseSeconds = 60,
        int maxSeconds = 300)
    {
        return new LoginLockoutService(
            new LoginLockoutOptions
            {
                Enabled = enabled,
                MaxFailedAttempts = maxFailed,
                BaseLockoutSeconds = baseSeconds,
                MaxLockoutSeconds = maxSeconds,
                FailureWindowMinutes = 30
            },
            _time);
    }

    [Fact]
    public void Locks_after_max_failed_attempts_and_releases_after_duration()
    {
        var service = Create();

        Assert.Null(service.RegisterFailure("user@titan.local"));
        Assert.Null(service.RegisterFailure("user@titan.local"));
        Assert.Null(service.GetRemainingLockout("user@titan.local"));

        var lockout = service.RegisterFailure("user@titan.local");

        Assert.Equal(TimeSpan.FromSeconds(60), lockout);
        Assert.NotNull(service.GetRemainingLockout("user@titan.local"));

        _time.Advance(TimeSpan.FromSeconds(61));

        Assert.Null(service.GetRemainingLockout("user@titan.local"));
    }

    [Fact]
    public void Lockout_doubles_on_each_repeated_lockout_and_is_capped()
    {
        var service = Create(maxFailed: 1, baseSeconds: 100, maxSeconds: 300);

        Assert.Equal(TimeSpan.FromSeconds(100), service.RegisterFailure("a@b.c"));
        Assert.Equal(TimeSpan.FromSeconds(200), service.RegisterFailure("a@b.c"));
        Assert.Equal(TimeSpan.FromSeconds(300), service.RegisterFailure("a@b.c"));
        Assert.Equal(TimeSpan.FromSeconds(300), service.RegisterFailure("a@b.c"));
    }

    [Fact]
    public void Success_resets_the_counter()
    {
        var service = Create(maxFailed: 2);

        service.RegisterFailure("a@b.c");
        service.RegisterSuccess("a@b.c");

        Assert.Null(service.RegisterFailure("a@b.c"));
        Assert.Null(service.GetRemainingLockout("a@b.c"));
    }

    [Fact]
    public void Email_key_is_case_and_whitespace_insensitive()
    {
        var service = Create(maxFailed: 2);

        service.RegisterFailure("  User@Titan.Local ");
        service.RegisterFailure("user@titan.local");

        Assert.NotNull(service.GetRemainingLockout("USER@TITAN.LOCAL"));
    }

    [Fact]
    public void Failures_outside_window_are_forgotten()
    {
        var service = Create(maxFailed: 2);

        service.RegisterFailure("a@b.c");
        _time.Advance(TimeSpan.FromMinutes(31));

        Assert.Null(service.RegisterFailure("a@b.c"));
    }

    [Fact]
    public void Disabled_never_locks()
    {
        var service = Create(enabled: false, maxFailed: 1);

        Assert.Null(service.RegisterFailure("a@b.c"));
        Assert.Null(service.GetRemainingLockout("a@b.c"));
    }
}

public sealed class AuthControllerLockoutTests
{
    private static readonly LoginResponse ValidResponse =
        new(
            "access",
            DateTime.UtcNow.AddMinutes(15),
            "refresh",
            DateTime.UtcNow.AddDays(1),
            null!);

    private static (AuthController Controller, FakeAuthenticationService Auth, LoginLockoutService Lockout)
        Create(int maxFailed = 2)
    {
        var auth = new FakeAuthenticationService();

        var lockout =
            new LoginLockoutService(
                new LoginLockoutOptions { MaxFailedAttempts = maxFailed },
                new ManualTimeProvider());

        var controller =
            new AuthController(
                auth,
                lockout,
                NullLogger<AuthController>.Instance)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext()
                }
            };

        return (controller, auth, lockout);
    }

    [Fact]
    public async Task Successful_login_is_unchanged()
    {
        var (controller, auth, _) = Create();
        auth.Response = ValidResponse;

        var result = await controller.Login(new LoginRequest("a@b.c", "ok"), default);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Same(ValidResponse, ok.Value);
    }

    [Fact]
    public async Task Invalid_credentials_still_return_401()
    {
        var (controller, _, _) = Create();

        var result = await controller.Login(new LoginRequest("a@b.c", "bad"), default);

        var unauthorized = Assert.IsType<UnauthorizedObjectResult>(result);
        Assert.Equal(StatusCodes.Status401Unauthorized, unauthorized.StatusCode);
    }

    [Fact]
    public async Task Locked_account_returns_429_without_checking_password()
    {
        var (controller, auth, _) = Create(maxFailed: 2);

        await controller.Login(new LoginRequest("a@b.c", "bad"), default);
        await controller.Login(new LoginRequest("a@b.c", "bad"), default);

        auth.Response = ValidResponse;
        auth.Calls = 0;

        var result = await controller.Login(new LoginRequest("a@b.c", "ok"), default);

        var locked = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status429TooManyRequests, locked.StatusCode);
        Assert.Equal(0, auth.Calls);
        Assert.True(controller.Response.Headers.ContainsKey("Retry-After"));
    }

    [Fact]
    public async Task Lockout_of_one_account_does_not_affect_another()
    {
        var (controller, auth, _) = Create(maxFailed: 1);

        await controller.Login(new LoginRequest("attacked@b.c", "bad"), default);

        auth.Response = ValidResponse;

        var result = await controller.Login(new LoginRequest("other@b.c", "ok"), default);

        Assert.IsType<OkObjectResult>(result);
    }

    [Theory]
    [InlineData(typeof(AuthController), nameof(AuthController.Login), TitanRateLimitPolicies.Auth)]
    [InlineData(typeof(EntraLoginController), "Exchange", TitanRateLimitPolicies.Auth)]
    [InlineData(typeof(EnrollmentController), "ValidateToken", TitanRateLimitPolicies.Enrollment)]
    public void Anonymous_sensitive_endpoints_are_rate_limited(
        Type controller,
        string action,
        string policy)
    {
        var method = controller.GetMethod(action);

        Assert.NotNull(method);

        var attribute =
            Assert.Single(
                method!.GetCustomAttributes(typeof(EnableRateLimitingAttribute), inherit: true)
                    .Cast<EnableRateLimitingAttribute>());

        Assert.Equal(policy, attribute.PolicyName);
    }

    [Fact]
    public void Enrollment_register_is_rate_limited()
    {
        var methods =
            typeof(EnrollmentController)
                .GetMethods()
                .Where(m => m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpPostAttribute), true)
                    .Cast<Microsoft.AspNetCore.Mvc.HttpPostAttribute>()
                    .Any(a => a.Template == "register"))
                .ToList();

        var register = Assert.Single(methods);

        Assert.Contains(
            register.GetCustomAttributes(typeof(EnableRateLimitingAttribute), true)
                .Cast<EnableRateLimitingAttribute>(),
            a => a.PolicyName == TitanRateLimitPolicies.Enrollment);
    }

    private sealed class FakeAuthenticationService : IAuthenticationService
    {
        public LoginResponse? Response { get; set; }

        public int Calls { get; set; }

        public Task<LoginResponse?> LoginAsync(
            LoginRequest request,
            string? ipAddress,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(Response);
        }

        public Task<LoginResponse?> RefreshAsync(string refreshToken, string? ipAddress, CancellationToken cancellationToken = default)
            => Task.FromResult<LoginResponse?>(null);

        public Task<bool> LogoutAsync(string refreshToken, string? ipAddress, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<AuthenticatedUserDto?> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default)
            => Task.FromResult<AuthenticatedUserDto?>(null);
    }
}

internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
