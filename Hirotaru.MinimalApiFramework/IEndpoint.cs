using System.ComponentModel;
using Microsoft.AspNetCore.Routing;

namespace Hirotaru.MinimalApiFramework;

/// <summary>
/// An endpoint mapped at the root level. Implement <see cref="IEndpoint{TGroup}"/> to map it inside a group.
/// </summary>
public interface IEndpoint
{
    /// <summary>
    /// Type of the group this endpoint belongs to, or null for the root level.
    /// Set by implementing <see cref="IEndpoint{TGroup}"/>.
    /// </summary>
    Type? GroupType => null;

    /// <summary>
    /// Not supported since 2.0. Kept only so that 1.x endpoints still using it fail at startup
    /// instead of being mapped at the root without their group's policies.
    /// </summary>
    [Obsolete("Implement IEndpoint<TGroup> instead.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    string? GroupName => null;

    /// <summary>
    /// Maps this endpoint onto the specified <see cref="IEndpointRouteBuilder"/>.
    /// </summary>
    void Map(IEndpointRouteBuilder app);
}

/// <summary>
/// An endpoint mapped inside <typeparamref name="TGroup"/>.
/// </summary>
public interface IEndpoint<TGroup> : IEndpoint
    where TGroup : IEndpointGroup
{
    Type? IEndpoint.GroupType => typeof(TGroup);
}
