using System.Net;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using TitanMDM.Api.Security.Hardening;

namespace TitanMDM.IntegrationTests.Security.Hardening;

public sealed class HardeningPipelineTests
{
    private static async Task<WebApplication> StartAsync(
        Dictionary<string, string?> settings,
        string environment = "Production")
    {
        var builder =
            WebApplication.CreateBuilder(
                new WebApplicationOptions
                {
                    EnvironmentName = environment
                });

        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(settings);

        builder.Services.AddTitanRateLimiting(builder.Configuration);
        builder.Services.AddTitanErrorHandling();

        var app = builder.Build();

        app.UseTitanHardening();
        app.UseRateLimiter();

        app.MapPost("/login", () => Results.Ok(new { ok = true }))
            .RequireRateLimiting(TitanRateLimitPolicies.Auth);

        app.MapGet("/free", () => Results.Ok(new { ok = true }));

        app.MapGet("/boom", (HttpContext _) =>
        {
            throw new InvalidOperationException("secret connection string Server=sql;Password=x");
        });

        app.MapGet("/handled", () => Results.BadRequest(new { message = "formato original" }));

        await app.StartAsync();

        return app;
    }

    [Fact]
    public async Task Auth_policy_returns_429_with_json_message_after_limit()
    {
        await using var app = await StartAsync(new()
        {
            ["Security:RateLimiting:AuthPermitLimit"] = "2",
            ["Security:RateLimiting:AuthWindowSeconds"] = "60"
        });

        var client = app.GetTestClient();

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/login", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/login", null)).StatusCode);

        var rejected = await client.PostAsync("/login", null);

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);

        using var json = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("message").GetString()));

        // Endpoints sin politica no se limitan.
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/free")).StatusCode);
        }
    }

    [Fact]
    public async Task Rate_limiting_can_be_disabled_by_configuration()
    {
        await using var app = await StartAsync(new()
        {
            ["Security:RateLimiting:Enabled"] = "false",
            ["Security:RateLimiting:AuthPermitLimit"] = "1"
        });

        var client = app.GetTestClient();

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/login", null)).StatusCode);
        }
    }

    [Fact]
    public async Task Unhandled_exception_returns_problem_details_without_internal_details()
    {
        await using var app = await StartAsync(new());

        var response = await app.GetTestClient().GetAsync("/boom");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("Password", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);

        using var json = JsonDocument.Parse(body);
        var correlationId = json.RootElement.GetProperty("correlationId").GetString();

        Assert.False(string.IsNullOrWhiteSpace(correlationId));
        Assert.Equal(TitanExceptionHandler.GenericMessage, json.RootElement.GetProperty("message").GetString());
        Assert.Equal(correlationId, response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single());
    }

    [Fact]
    public async Task Handled_errors_keep_their_original_format()
    {
        await using var app = await StartAsync(new());

        var response = await app.GetTestClient().GetAsync("/handled");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("formato original", json.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Valid_incoming_correlation_id_is_echoed_and_invalid_is_replaced()
    {
        await using var app = await StartAsync(new());
        var client = app.GetTestClient();

        var valid = new HttpRequestMessage(HttpMethod.Get, "/free");
        valid.Headers.Add(CorrelationIdMiddleware.HeaderName, "agent-123:abc");
        var validResponse = await client.SendAsync(valid);

        Assert.Equal("agent-123:abc", validResponse.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single());

        var invalid = new HttpRequestMessage(HttpMethod.Get, "/free");
        invalid.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, "<script>alert(1)</script>");
        var invalidResponse = await client.SendAsync(invalid);

        Assert.NotEqual(
            "<script>alert(1)</script>",
            invalidResponse.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single());
    }

    [Fact]
    public async Task Security_headers_are_added_to_api_responses()
    {
        await using var app = await StartAsync(new());

        var response = await app.GetTestClient().GetAsync("/free");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("SAMEORIGIN", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task Security_headers_can_be_disabled()
    {
        await using var app = await StartAsync(new() { ["Security:Headers:Enabled"] = "false" });

        var response = await app.GetTestClient().GetAsync("/free");

        Assert.False(response.Headers.Contains("X-Frame-Options"));
    }

    [Theory]
    [InlineData(null, "fallback")]
    [InlineData("", "fallback")]
    [InlineData("abc-DEF_1.2:3", "abc-DEF_1.2:3")]
    [InlineData("has space", "fallback")]
    [InlineData("x\r\nInjected: 1", "fallback")]
    [InlineData("abc\n", "fallback")]
    public void Correlation_id_validation(string? incoming, string expected)
    {
        Assert.Equal(expected, CorrelationIdMiddleware.Resolve(incoming, "fallback"));
    }

    [Fact]
    public void Correlation_id_longer_than_64_chars_is_rejected()
    {
        Assert.Equal("fallback", CorrelationIdMiddleware.Resolve(new string('a', 65), "fallback"));
    }
}
