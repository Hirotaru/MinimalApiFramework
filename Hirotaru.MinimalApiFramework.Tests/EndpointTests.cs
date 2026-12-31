using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Hirotaru.MinimalApiFramework.Tests;

public class EndpointTests
{
    [Fact]
    public void Repeated_scans_register_only_framework_contracts_once()
    {
        var services = new ServiceCollection()
            .AddEndpointsFromAssemblyContaining<WeatherEndpoint>(includeNonPublic: false)
            .AddEndpointsFromAssemblyContaining<WeatherGroup>(includeNonPublic: false);

        using var provider = services.BuildServiceProvider();
        var endpoint = Assert.Single(provider.GetServices<IEndpoint>());
        Assert.IsType<WeatherEndpoint>(endpoint);
        Assert.Same(endpoint, provider.GetRequiredService<IEndpoint>());
        Assert.IsType<WeatherGroup>(Assert.Single(provider.GetServices<IEndpointGroup>()));
        Assert.Empty(provider.GetServices<IUnrelated>());
    }

    [Fact]
    public void Default_scan_maps_public_and_internal_endpoints_in_root_groups_and_nested_groups()
    {
        var (routes, logs) = Map(s => s.AddEndpointsFromAssemblyContaining<WeatherEndpoint>());

        Assert.Equal(
            ["/api/weather/admin/reset", "/api/weather/admin/status", "/api/weather/today", "/health"],
            routes.Select(r => r.RoutePattern.RawText).Order(StringComparer.Ordinal));

        Assert.Equal(["reader"], Policies(routes, "/api/weather/today"));
        Assert.Equal(["reader", "admin"], Policies(routes, "/api/weather/admin/status"));
        Assert.Empty(Policies(routes, "/health"));
        Assert.Equal([(LogLevel.Information, "Mapped 4 endpoint(s) in 2 group(s)")], logs);
    }

    [Fact]
    public void Mapping_nothing_logs_a_warning()
    {
        var (routes, logs) = Map(_ => { });

        Assert.Empty(routes);
        var (level, message) = Assert.Single(logs);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains("No endpoints were mapped", message);
    }

    [Fact]
    public void Group_without_endpoints_logs_a_warning()
    {
        var (_, logs) = Map(s => s
            .AddSingleton<IEndpoint, HealthEndpoint>()
            .AddSingleton<IEndpointGroup, WeatherGroup>());

        Assert.Contains(logs, l => l.Level == LogLevel.Warning && l.Message.Contains(nameof(WeatherGroup)));
    }

    [Fact]
    public void Missing_group_error_names_the_endpoint_and_the_group()
    {
        var error = MapError(s => s.AddSingleton<IEndpoint, WeatherEndpoint>());

        Assert.Contains($"{typeof(WeatherEndpoint)} refers to group {typeof(WeatherGroup)}", error);
    }

    [Fact]
    public void Missing_parent_group_fails()
    {
        var error = MapError(s => s.AddSingleton<IEndpointGroup, AdminGroup>());

        Assert.Contains($"{typeof(AdminGroup)} refers to parent group {typeof(WeatherGroup)}", error);
    }

    [Fact]
    public void Duplicate_group_fails()
    {
        var error = MapError(s => s
            .AddSingleton<IEndpointGroup, WeatherGroup>()
            .AddSingleton<IEndpointGroup, WeatherGroup>());

        Assert.Contains($"{typeof(WeatherGroup)} is registered more than once", error);
    }

    [Fact]
    public void Cyclic_groups_fail()
    {
        var error = MapError(s => s
            .AddSingleton<IEndpointGroup>(new CycleA())
            .AddSingleton<IEndpointGroup>(new CycleB()));

        Assert.Contains($"{typeof(CycleA)} is nested inside itself", error);
        Assert.Contains($"{typeof(CycleB)} is nested inside itself", error);
    }

    [Fact]
    public void Leftover_group_name_from_1x_fails_instead_of_mapping_at_the_root()
    {
        var error = MapError(s => s.AddSingleton<IEndpoint>(new LegacyEndpoint()));

        Assert.Contains($"{typeof(LegacyEndpoint)} sets GroupName to \"Weather\"", error);
    }

    [Fact]
    public async Task Debug_level_logs_one_message_with_every_group_endpoint_and_final_route()
    {
        var (_, logs) = await Start(LogLevel.Debug, s => s
            .AddSingleton<IEndpoint, HealthEndpoint>()
            .AddSingleton<IEndpoint, StatusEndpoint>()
            .AddSingleton<IEndpoint>(new MultiRouteEndpoint())
            .AddSingleton<IEndpoint>(new NoRoutesEndpoint())
            .AddSingleton<IEndpointGroup, WeatherGroup>()
            .AddSingleton<IEndpointGroup, AdminGroup>()
            .AddSingleton<IEndpointGroup>(new EmptyGroup()));

        const string ns = "Hirotaru.MinimalApiFramework.Tests.";
        var message = Assert.Single(logs, l => l.Level == LogLevel.Debug).Message;
        Assert.Equal(
            [
                "Endpoint map:",
                $"[endpoint] {ns}HealthEndpoint  GET /health",
                $"[endpoint] {ns}MultiRouteEndpoint  GET /items/{{id:int}}",
                $"[endpoint] {ns}MultiRouteEndpoint  PUT,PATCH /items/{{id:int}}",
                $"[endpoint] {ns}MultiRouteEndpoint  ANY /items/any",
                $"[endpoint] {ns}NoRoutesEndpoint  (no routes)",
                $"[group] {ns}WeatherGroup  /api/weather",
                $"  [group] {ns}AdminGroup  /admin",
                $"    [endpoint] {ns}StatusEndpoint  GET /api/weather/admin/status",
                $"[group] {ns}EmptyGroup  (empty, not mapped)",
            ],
            message.Split(Environment.NewLine));
    }

    [Fact]
    public async Task Debug_level_does_not_change_routes_or_their_metadata()
    {
        static void Configure(IServiceCollection s) => s
            .AddSingleton<IEndpoint, HealthEndpoint>()
            .AddSingleton<IEndpoint>(new MultiRouteEndpoint())
            .AddSingleton<IEndpoint, StatusEndpoint>()
            .AddSingleton<IEndpoint, WeatherEndpoint>()
            .AddSingleton<IEndpointGroup, WeatherGroup>()
            .AddSingleton<IEndpointGroup, AdminGroup>();

        var (plain, plainLogs) = await Start(LogLevel.Information, Configure);
        var (debug, _) = await Start(LogLevel.Debug, Configure);

        Assert.DoesNotContain(plainLogs, l => l.Level == LogLevel.Debug);
        Assert.Equal(plain.Select(Describe).Order(), debug.Select(Describe).Order());

        static string Describe(RouteEndpoint r) => string.Join(" | ", r.Metadata
            .Where(m => m.GetType().Assembly != typeof(IEndpoint).Assembly)
            .Select(m => $"{m.GetType()} {(m as IAuthorizeData)?.Policy}")
            .Prepend($"{r.DisplayName} {r.RoutePattern.RawText} {r.Order}"));
    }

    private static async Task<(RouteEndpoint[] Routes, List<(LogLevel Level, string Message)> Logs)> Start(
        LogLevel level, Action<IServiceCollection> configure)
    {
        var logs = new ListLoggerProvider();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders().AddProvider(logs).SetMinimumLevel(level)
            .AddFilter("Hirotaru.MinimalApiFramework", level);
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy("reader", p => p.RequireAuthenticatedUser())
            .AddPolicy("admin", p => p.RequireAuthenticatedUser());
        configure(builder.Services);
        await using var app = builder.Build();
        app.MapAllEndpoints();
        await app.StartAsync();

        var routes = app.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>().ToArray();
        await app.StopAsync();
        return (routes, logs.Entries);
    }

    private static (RouteEndpoint[] Routes, List<(LogLevel Level, string Message)> Logs) Map(
        Action<IServiceCollection> configure)
    {
        var logs = new ListLoggerProvider();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders().AddProvider(logs);
        configure(builder.Services);
        using var app = (IDisposable)builder.Build();

        var routes = ((WebApplication)app).MapAllEndpoints().DataSources
            .SelectMany(source => source.Endpoints).OfType<RouteEndpoint>().ToArray();
        return (routes, logs.Entries);
    }

    private static string MapError(Action<IServiceCollection> configure)
        => Assert.Throws<InvalidOperationException>(() => Map(configure)).Message;

    private static IEnumerable<string?> Policies(RouteEndpoint[] routes, string pattern)
        => Assert.Single(routes, r => r.RoutePattern.RawText == pattern)
            .Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy);
}

public interface IUnrelated { }

public sealed class WeatherGroup : BaseEndpointGroup, IUnrelated
{
    public override string RoutePrefix => "/api/weather";
    protected override RouteGroupBuilder ConfigureGroup(RouteGroupBuilder group)
        => group.RequireAuthorization("reader");
}

public sealed class WeatherEndpoint : IEndpoint<WeatherGroup>, IUnrelated
{
    public void Map(IEndpointRouteBuilder app) => app.MapGet("/today", () => "Sunny");
}

internal sealed class HealthEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder app) => app.MapGet("/health", () => "OK");
}

internal sealed class AdminGroup : BaseEndpointGroup, IEndpointGroup<WeatherGroup>
{
    public override string RoutePrefix => "/admin";
    protected override RouteGroupBuilder ConfigureGroup(RouteGroupBuilder group)
        => group.RequireAuthorization("admin");
}

internal sealed class StatusEndpoint : IEndpoint<AdminGroup>
{
    public void Map(IEndpointRouteBuilder app) => app.MapGet("/status", () => "OK");
}

internal sealed class ResetEndpoint : IEndpoint<AdminGroup>
{
    public void Map(IEndpointRouteBuilder app) => app.MapPost("/reset", () => "OK");
}

// Definitions below are structs so that assembly scanning, which only finds classes, skips them.
internal struct CycleA : IEndpointGroup<CycleB>
{
    public IEndpointRouteBuilder MapGroup(IEndpointRouteBuilder app) => app;
}

internal struct CycleB : IEndpointGroup<CycleA>
{
    public IEndpointRouteBuilder MapGroup(IEndpointRouteBuilder app) => app;
}

internal struct LegacyEndpoint : IEndpoint
{
    public string GroupName => "Weather";
    public void Map(IEndpointRouteBuilder app) => app.MapGet("/legacy", () => "OK");
}

internal struct MultiRouteEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/items/{id:int}", (int id) => id);
        app.MapMethods("/items/{id:int}", ["PUT", "PATCH"], (int id) => id);
        app.Map("/items/any", () => "OK");
    }
}

internal struct NoRoutesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder app) { }
}

internal struct EmptyGroup : IEndpointGroup
{
    public IEndpointRouteBuilder MapGroup(IEndpointRouteBuilder app) => app;
}

internal sealed class ListLoggerProvider : ILoggerProvider, ILogger
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public ILogger CreateLogger(string categoryName)
        => categoryName == "Hirotaru.MinimalApiFramework" ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, formatter(state, exception)));
    public void Dispose() { }
}
