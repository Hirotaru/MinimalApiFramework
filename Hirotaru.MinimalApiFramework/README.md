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

public sealed class WeatherGroup : BaseEndpointGroup
{
    public const string GroupName = "Weather";
    public override string Name => GroupName;
    public override string RoutePrefix => "/api/weather";

    protected override RouteGroupBuilder ConfigureGroup(RouteGroupBuilder group)
        => group.WithTags(GroupName);
}

public sealed class GetWeatherEndpoint : IEndpoint
{
    public string GroupName => WeatherGroup.GroupName;

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/today", () => Results.Ok(new { Temperature = 21 }));
    }
}
```

Set an endpoint's `GroupName` to `null` to map it at the root. Group names are
case-sensitive. Duplicate names and references to missing groups cause
`MapAllEndpoints()` to throw during startup. Call it once after building the app.

## Discovery and lifetimes

Scanning finds public definitions by default. To include non-public types
in the marker's assembly, use the following overload before building the app.

```csharp
builder.Services.AddEndpointsFromAssemblyContaining<WeatherGroup>(includeNonPublic: true);
```

This includes non-public groups and endpoints throughout the assembly.
Type visibility does not restrict HTTP access. Apply authorization policies
to routes or groups as appropriate.

Repeated scans keep one registration per framework contract and implementation.
Only `IEndpoint` and `IEndpointGroup` are registered. If you previously relied
on other interfaces being registered by the scan, register those explicitly.

Endpoint and group definitions are singletons used at startup. Keep them
stateless and inject scoped dependencies such as a DbContext into the request
handler. For example, with a registered `IWeatherService`:

```csharp
app.MapGet("/today", (IWeatherService weather) => weather.GetToday());
```
