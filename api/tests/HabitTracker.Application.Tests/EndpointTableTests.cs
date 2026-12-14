using HabitTracker.Api;
using HabitTracker.Application;
using HabitTracker.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HabitTracker.Application.Tests;

/// <summary>
/// Builds the real route table. Minimal APIs only validate parameter binding when endpoints are built,
/// so a bad signature (e.g. a body on DELETE without [FromBody]) would otherwise crash at startup.
/// </summary>
public class EndpointTableTests
{
    [Fact]
    public void Every_endpoint_builds()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Server=unused;Database=unused",
        });
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
        builder.Services.AddAuthorization();
        builder.Services.AddAntiforgery();
        builder.Services.AddRateLimiter(_ => { });

        var app = builder.Build();
        app.MapApi();
        app.MapSpaFallback();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>().ToList();

        Assert.Contains(endpoints, e => e.RoutePattern.RawText == "/api/push/subscribe" && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("DELETE"));
        Assert.Contains(endpoints, e => e.RoutePattern.RawText == "/api/internal/dispatch-notifications");
        Assert.Contains(endpoints, e => e.RoutePattern.RawText == "/api/health");
        Assert.Contains(endpoints, e => e.RoutePattern.RawText == "/api/insights/habits");
        Assert.True(endpoints.Count > 40);
        var dispatchMethods = endpoints.Single(e => e.RoutePattern.RawText == "/api/internal/dispatch-notifications")
            .Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods;
        Assert.Equal(["GET", "POST"], dispatchMethods.Order());
    }

    [Theory]
    [InlineData("secret", null, null, true, true)]        // header
    [InlineData(null, "secret", null, true, true)]        // ?key= (host planned task)
    [InlineData("wrong", null, null, false, true)]
    [InlineData(null, "secre", null, false, true)]        // prefix must not match
    [InlineData(null, null, null, false, true)]           // missing
    [InlineData("secret", null, "", false, false)]        // no key configured → endpoint disabled
    public void Dispatch_key_check(string? header, string? query, string? expectedOverride, bool ok, bool configured)
    {
        var ctx = new DefaultHttpContext();
        if (header is not null) ctx.Request.Headers["X-Dispatch-Key"] = header;
        if (query is not null) ctx.Request.QueryString = new QueryString("?key=" + query);

        Assert.Equal(ok, Endpoints.DispatchKeyMatches(ctx, expectedOverride ?? "secret", out var isConfigured));
        Assert.Equal(configured, isConfigured);
    }
}
