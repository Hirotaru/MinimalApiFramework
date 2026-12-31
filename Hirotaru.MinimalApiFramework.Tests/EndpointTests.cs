using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Hirotaru.MinimalApiFramework.Tests;

public class EndpointTests
{
    [Fact]
    public void Repeated_scans_register_only_framework_contracts_once()
    {
        var services = new ServiceCollection()
            .AddEndpointsFromAssemblyContaining<WeatherEndpoint>()
            .AddEndpointsFromAssemblyContaining<WeatherGroup>();

        using var provider = services.BuildServiceProvider();
        var endpoint = Assert.Single(provider.GetServices<IEndpoint>());
        Assert.IsType<WeatherEndpoint>(endpoint);
        Assert.Same(endpoint, provider.GetRequiredService<IEndpoint>());
        Assert.IsType<WeatherGroup>(Assert.Single(provider.GetServices<IEndpointGroup>()));
        Assert.Empty(provider.GetServices<IUnrelated>());
    }

    [Fact]
    public async Task Opt_in_scan_maps_grouped_and_root_routes_with_separate_metadata()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddEndpointsFromAssemblyContaining<WeatherEndpoint>()
            .AddEndpointsFromAssemblyContaining<WeatherEndpoint>(includeNonPublic: true);
        await using var app = builder.Build();

        var routes = app.MapAllEndpoints().DataSources
            .SelectMany(source => source.Endpoints).OfType<RouteEndpoint>().ToArray();

        Assert.Equal(3, routes.Length);
        var weather = Assert.Single(routes, r => r.RoutePattern.RawText == "/api/weather/today");
        Assert.Equal("reader", weather.Metadata.GetMetadata<IAuthorizeData>()?.Policy);
        var root = Assert.Single(routes, r => r.RoutePattern.RawText == "/health");
        Assert.Null(root.Metadata.GetMetadata<IAuthorizeData>());
        Assert.Single(routes, r => r.RoutePattern.RawText == "/internal/status");
    }

    [Fact]
    public async Task Missing_group_fails_at_startup()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<IEndpoint, WeatherEndpoint>();
        await using var app = builder.Build();

        var error = Assert.Throws<InvalidOperationException>(() => app.MapAllEndpoints());
        Assert.Contains("missing groups: Weather", error.Message);
    }

    [Fact]
    public async Task Duplicate_group_names_fail_at_startup()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<IEndpointGroup, WeatherGroup>();
        builder.Services.AddSingleton<IEndpointGroup, WeatherGroup>();
        await using var app = builder.Build();

        var error = Assert.Throws<InvalidOperationException>(() => app.MapAllEndpoints());
        Assert.Contains("Duplicate endpoint group names detected: Weather", error.Message);
    }
}

public interface IUnrelated { }

public sealed class WeatherGroup : BaseEndpointGroup, IUnrelated
{
    public override string Name => "Weather";
    public override string RoutePrefix => "/api/weather";
    protected override RouteGroupBuilder ConfigureGroup(RouteGroupBuilder group)
        => group.RequireAuthorization("reader");
}

public sealed class WeatherEndpoint : IEndpoint, IUnrelated
{
    public string GroupName => "Weather";
    public void Map(IEndpointRouteBuilder app) => app.MapGet("/today", () => "Sunny");
}

internal sealed class HealthEndpoint : IEndpoint
{
    public string? GroupName => null;
    public void Map(IEndpointRouteBuilder app) => app.MapGet("/health", () => "OK");
}

internal sealed class InternalGroup : BaseEndpointGroup
{
    public override string Name => "Internal";
    public override string RoutePrefix => "/internal";
    protected override RouteGroupBuilder ConfigureGroup(RouteGroupBuilder group) => group;
}

internal sealed class StatusEndpoint : IEndpoint
{
    public string GroupName => "Internal";
    public void Map(IEndpointRouteBuilder app) => app.MapGet("/status", () => "OK");
}
