using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hirotaru.MinimalApiFramework;

public static class EndpointExtensions
{
    /// <summary>
    /// Maps all registered <see cref="IEndpoint"/> instances inside their groups, or at the root if they have none.
    /// </summary>
    /// <exception cref="InvalidOperationException">The registered endpoints and groups are inconsistent.</exception>
    public static IEndpointRouteBuilder MapAllEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var sp = app.ServiceProvider;
        var logger = sp.GetService<ILoggerFactory>()?.CreateLogger("Hirotaru.MinimalApiFramework")
            ?? NullLogger.Instance;

        var endpoints = sp.GetServices<IEndpoint>().ToList();
        var groups = IndexGroups(sp.GetServices<IEndpointGroup>());

        Validate(endpoints, groups);

        // Groups are created on first use, so each one is mapped once and unused ones not at all.
        var builders = new Dictionary<Type, IEndpointRouteBuilder>();

        var map = logger.IsEnabled(LogLevel.Debug) ? new EndpointMap(groups.Values) : null;

        foreach (var endpoint in endpoints)
        {
            var builder = GetBuilder(endpoint.GroupType);
            endpoint.Map(map?.Track(endpoint, builder) ?? builder);
        }

        map?.LogWhenStarted(sp, logger);

        if (endpoints.Count == 0)
        {
            logger.LogWarning(
                "No endpoints were mapped. Is a call to {Method} missing?",
                nameof(AddEndpointsFromAssemblyContaining));
        }
        else
        {
            logger.LogInformation(
                "Mapped {EndpointCount} endpoint(s) in {GroupCount} group(s)", endpoints.Count, builders.Count);
        }

        foreach (var unused in groups.Keys.Where(type => !builders.ContainsKey(type)))
        {
            logger.LogWarning("Endpoint group {Group} has no endpoints and was not mapped", unused);
        }

        return app;

        IEndpointRouteBuilder GetBuilder(Type? groupType)
        {
            if (groupType is null)
            {
                return app;
            }

            if (!builders.TryGetValue(groupType, out var builder))
            {
                var group = groups[groupType];
                builder = group.MapGroup(GetBuilder(group.ParentType));
                builders.Add(groupType, builder);
            }

            return builder;
        }
    }

    /// <summary>
    /// Scans the assembly containing <typeparamref name="TMarker"/> for implementations of
    /// <see cref="IEndpoint"/> and <see cref="IEndpointGroup"/> and registers them as singletons.
    /// Inject scoped dependencies into request handlers, not definition constructors.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="includeNonPublic">Whether to include non-public types. Defaults to true.</param>
    public static IServiceCollection AddEndpointsFromAssemblyContaining<TMarker>(
        this IServiceCollection services, bool includeNonPublic = true)
    {
        ArgumentNullException.ThrowIfNull(services);

        var definitions = new ServiceCollection();
        definitions.Scan(scan => scan
            .FromAssemblyOf<TMarker>()
            .AddClasses(c => c.AssignableTo<IEndpoint>(), publicOnly: !includeNonPublic)
                .As<IEndpoint>()
                .WithSingletonLifetime()
            .AddClasses(c => c.AssignableTo<IEndpointGroup>(), publicOnly: !includeNonPublic)
                .As<IEndpointGroup>()
                .WithSingletonLifetime());

        // Multiple markers may point to the same assembly. Keep each implementation once.
        services.TryAddEnumerable(definitions);
        return services;
    }

    private static Dictionary<Type, IEndpointGroup> IndexGroups(IEnumerable<IEndpointGroup> groups)
    {
        var index = new Dictionary<Type, IEndpointGroup>();

        foreach (var group in groups)
        {
            if (!index.TryAdd(group.GetType(), group))
            {
                throw new InvalidOperationException(
                    $"Endpoint group {group.GetType()} is registered more than once.");
            }
        }

        return index;
    }

    private static void Validate(List<IEndpoint> endpoints, Dictionary<Type, IEndpointGroup> groups)
    {
        var errors = new List<string>();

        foreach (var endpoint in endpoints)
        {
            if (endpoint.GroupType is { } groupType)
            {
                if (!groups.ContainsKey(groupType))
                {
                    errors.Add($"Endpoint {endpoint.GetType()} refers to group {groupType}, which is not registered.");
                }

                continue;
            }

#pragma warning disable CS0618 // Reading the 1.x property is how leftovers are detected.
            if (endpoint.GroupName is { } groupName)
#pragma warning restore CS0618
            {
                errors.Add($"Endpoint {endpoint.GetType()} sets GroupName to \"{groupName}\", which is no longer " +
                    "supported. Implement IEndpoint<TGroup> instead.");
            }
        }

        foreach (var (type, group) in groups)
        {
            if (group.ParentType is { } parentType && !groups.ContainsKey(parentType))
            {
                errors.Add($"Endpoint group {type} refers to parent group {parentType}, which is not registered.");
            }

            if (IsInCycle(type, groups))
            {
                errors.Add($"Endpoint group {type} is nested inside itself.");
            }
        }

        if (errors.Count != 0)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
        }
    }

    private static bool IsInCycle(Type start, Dictionary<Type, IEndpointGroup> groups)
    {
        var visited = new HashSet<Type>();
        var current = groups[start].ParentType;

        while (current is not null && visited.Add(current))
        {
            if (current == start)
            {
                return true;
            }

            current = groups.GetValueOrDefault(current)?.ParentType;
        }

        return false;
    }
}
