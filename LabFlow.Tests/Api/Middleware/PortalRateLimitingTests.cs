using System.Net;
using LabFlow.Api.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LabFlow.Tests.Api.Middleware;

/// <summary>Runs a small app on a local port, so the real rate limiter middleware is exercised.</summary>
public class PortalRateLimitingTests
{
    [Fact]
    public async Task Default_limit_allows_five_requests_per_window_then_returns_429()
    {
        await using var app = await Start(new Dictionary<string, string?>());
        using var client = Client(app);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            statuses.Add((await client.PostAsync("/portal", null)).StatusCode);
        }

        Assert.Equal(Enumerable.Repeat(HttpStatusCode.OK, 5).Append(HttpStatusCode.TooManyRequests), statuses);
    }

    [Fact]
    public async Task The_limit_comes_from_configuration()
    {
        await using var app = await Start(new Dictionary<string, string?>
        {
            ["RateLimiting:Portal:PermitLimit"] = "2",
            ["RateLimiting:Portal:WindowSeconds"] = "60"
        });
        using var client = Client(app);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/portal", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/portal", null)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsync("/portal", null)).StatusCode);
    }

    [Fact]
    public async Task Endpoints_without_the_policy_are_not_limited()
    {
        await using var app = await Start(new Dictionary<string, string?> { ["RateLimiting:Portal:PermitLimit"] = "1" });
        using var client = Client(app);

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/other")).StatusCode);
        }
    }

    [Fact]
    public void Invalid_configuration_fails_at_startup()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:Portal:PermitLimit"] = "0" })
            .Build();

        Assert.Throws<ArgumentOutOfRangeException>(() => new ServiceCollection().AddPortalRateLimiting(configuration));
    }

    private static async Task<WebApplication> Start(Dictionary<string, string?> settings)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddPortalRateLimiting(builder.Configuration);

        var app = builder.Build();
        app.UseRateLimiter();
        app.MapPost("/portal", () => Results.Ok()).RequireRateLimiting(PortalRateLimiting.PolicyName);
        app.MapGet("/other", () => Results.Ok());
        await app.StartAsync();
        return app;
    }

    private static HttpClient Client(WebApplication app)
    {
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new HttpClient { BaseAddress = new Uri(address) };
    }
}
