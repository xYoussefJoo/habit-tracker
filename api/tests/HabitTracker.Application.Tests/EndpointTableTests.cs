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
        Assert.True(endpoints.Count > 40);
    }
}
