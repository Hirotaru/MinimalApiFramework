using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hirotaru.MinimalApiFramework;

/// <summary>
/// Records which definition registered which routes, and logs them as a single tree.
/// </summary>
internal sealed class EndpointMap(IReadOnlyCollection<IEndpointGroup> groups)
{
    private readonly List<Tag> _tags = [];

    /// <summary>
    /// Returns a builder that marks every route mapped onto it as belonging to <paramref name="endpoint"/>.
    /// </summary>
    public IEndpointRouteBuilder Track(IEndpoint endpoint, IEndpointRouteBuilder builder)
    {
        var tag = new Tag(endpoint);
        _tags.Add(tag);
        return builder.MapGroup(string.Empty).WithMetadata(tag);
    }

    /// <summary>
    /// Logs the tree once the application has started. Routes are final by then, and reading them
    /// earlier would build them before the application has finished configuring them.
    /// </summary>
    public void LogWhenStarted(IServiceProvider services, ILogger logger)
    {
        services.GetService<IHostApplicationLifetime>()?.ApplicationStarted.Register(() =>
        {
            var routes = services.GetRequiredService<EndpointDataSource>().Endpoints;
            logger.LogDebug("Endpoint map:{EndpointMap}", Render(routes));
        });
    }

    private string Render(IReadOnlyList<Endpoint> routes)
    {
        var routesByTag = routes
            .Where(r => r.Metadata.GetMetadata<Tag>() is not null)
            .ToLookup(r => r.Metadata.GetMetadata<Tag>()!);

        var output = new StringBuilder();
        AppendChildren(parent: null, depth: 0);
        return output.ToString();

        void AppendChildren(Type? parent, int depth)
        {
            foreach (var tag in _tags.Where(t => t.Endpoint.GroupType == parent))
            {
                var name = tag.Endpoint.GetType();

                if (!routesByTag.Contains(tag))
                {
                    AppendLine(depth, $"[endpoint] {name}  (no routes)");
                }

                foreach (var route in routesByTag[tag])
                {
                    AppendLine(depth, $"[endpoint] {name}  {Describe(route)}");
                }
            }

            foreach (var group in groups.Where(g => g.ParentType == parent))
            {
                var type = group.GetType();
                var prefix = group is BaseEndpointGroup { RoutePrefix: { Length: > 0 } value } ? $"  {value}" : "";
                var unused = HasEndpoints(type) ? "" : "  (empty, not mapped)";

                AppendLine(depth, $"[group] {type}{prefix}{unused}");
                AppendChildren(type, depth + 1);
            }
        }

        void AppendLine(int depth, string text)
            => output.AppendLine().Append(' ', depth * 2).Append(text);
    }

    private bool HasEndpoints(Type group)
        => _tags.Any(t => t.Endpoint.GroupType == group)
            || groups.Any(g => g.ParentType == group && HasEndpoints(g.GetType()));

    private static string? Describe(Endpoint route)
    {
        if (route is not RouteEndpoint { RoutePattern.RawText: { } pattern })
        {
            return route.DisplayName;
        }

        var methods = route.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
        return $"{(methods is { Count: > 0 } ? string.Join(",", methods) : "ANY")} {pattern}";
    }

    // A class, so that each call to Track is distinct even for the same endpoint instance.
    private sealed class Tag(IEndpoint endpoint)
    {
        public IEndpoint Endpoint { get; } = endpoint;

        public override string ToString() => $"Defined by {Endpoint.GetType()}";
    }
}
