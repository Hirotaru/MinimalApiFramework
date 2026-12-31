using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Hirotaru.MinimalApiFramework;

/// <summary>
/// Base class for endpoint groups. Also implement <see cref="IEndpointGroup{TParent}"/> to nest the group.
/// </summary>
public abstract class BaseEndpointGroup : IEndpointGroup
{
    /// <summary>
    /// Route prefix for this group, relative to its parent. Return null or empty for no prefix.
    /// </summary>
    public abstract string? RoutePrefix { get; }

    public IEndpointRouteBuilder MapGroup(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return ConfigureGroup(app.MapGroup(RoutePrefix ?? string.Empty));
    }

    /// <summary>
    /// Override to customize filters, metadata, policies, etc. Does nothing by default.
    /// </summary>
    protected virtual RouteGroupBuilder ConfigureGroup(RouteGroupBuilder group) => group;
}
