# Hirotaru.MinimalApiFramework

Discover and group ASP.NET Core Minimal API endpoints on .NET 9 and .NET 10.

```sh
dotnet add package Hirotaru.MinimalApiFramework
```

## Map a group and an endpoint

In an ASP.NET Core web project, put the following in `Program.cs`. The group
prefix and endpoint path combine to expose `GET /api/weather/today`.

```csharp
using Hirotaru.MinimalApiFramework;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddEndpointsFromAssemblyContaining<WeatherGroup>();

var app = builder.Build();
app.MapAllEndpoints();
app.Run();

internal sealed class WeatherGroup : BaseEndpointGroup
{
    public override string RoutePrefix => "/api/weather";
}

internal sealed class GetWeatherEndpoint : IEndpoint<WeatherGroup>
{
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/today", () => Results.Ok(new { Temperature = 21 }));
    }
}
```

Implement the non-generic `IEndpoint` to map an endpoint at the root.

Override `ConfigureGroup` to apply policies, filters or metadata to every
endpoint in a group:

```csharp
protected override RouteGroupBuilder ConfigureGroup(RouteGroupBuilder group)
    => group.WithTags("Weather").RequireAuthorization();
```

## Nest groups

Implement `IEndpointGroup<TParent>` to place a group inside another. It inherits
the parent's prefix and conventions. Endpoints in `OrdersGroup` are served under
`/api/v1/orders`:

```csharp
internal sealed class ApiV1Group : BaseEndpointGroup
{
    public override string RoutePrefix => "/api/v1";
}

internal sealed class OrdersGroup : BaseEndpointGroup, IEndpointGroup<ApiV1Group>
{
    public override string RoutePrefix => "/orders";
}
```

## Startup checks

Call `MapAllEndpoints()` once after building the app. It throws if an endpoint or
group refers to a group that is not registered, if a group is registered twice,
or if groups are nested in a cycle. It logs how many endpoints were mapped, and
warns when there are none or when a group is empty.

## See what was mapped

Set the log level to `Debug` to log every group and endpoint found, with the
final routes, as a single message once the app has started:

```json
{
  "Logging": {
    "LogLevel": {
      "Hirotaru.MinimalApiFramework": "Debug"
    }
  }
}
```

```text
Endpoint map:
[endpoint] MyApp.HealthEndpoint  GET /health
[group] MyApp.ApiV1Group  /api/v1
  [group] MyApp.OrdersGroup  /orders
    [endpoint] MyApp.ListOrders  GET /api/v1/orders/
    [endpoint] MyApp.CreateOrder  POST /api/v1/orders/
[group] MyApp.ReportsGroup  /reports  (empty, not mapped)
```

Groups show their own prefix, and endpoints show the complete route.
At this level each endpoint's `Map` receives a route group, including at the
root, so do not cast its argument to `WebApplication`.

## Discovery and lifetimes

Scanning finds public and non-public definitions in the marker's assembly. To
register only public types:

```csharp
builder.Services.AddEndpointsFromAssemblyContaining<WeatherGroup>(includeNonPublic: false);
```

Type visibility does not restrict HTTP access. Apply authorization policies
to routes or groups as appropriate.

Repeated scans keep one registration per framework contract and implementation.
Only `IEndpoint` and `IEndpointGroup` are registered.

Endpoint and group definitions are singletons used at startup. Keep them
stateless and inject scoped dependencies such as a DbContext into the request
handler. For example, with a registered `IWeatherService`:

```csharp
app.MapGet("/today", (IWeatherService weather) => weather.GetToday());
```

## Upgrade from 1.x

- Replace `IEndpoint` plus `GroupName => "Weather"` with `IEndpoint<WeatherGroup>`.
  Endpoints that still return a `GroupName` cause `MapAllEndpoints()` to throw.
- Remove `Name` from groups.
- `RoutePrefix` no longer defaults to `"api"`. Every group must specify it.
- **Non-public endpoints are now mapped by default.** Check for internal endpoints
  that were not exposed before, or pass `includeNonPublic: false`.
- If you implement `IEndpointGroup` directly, `MapGroup` now takes only the route
  builder and returns the group's builder. The framework maps the endpoints.
