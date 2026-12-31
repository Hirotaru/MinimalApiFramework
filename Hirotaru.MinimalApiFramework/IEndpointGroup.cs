using Microsoft.AspNetCore.Routing;

namespace Hirotaru.MinimalApiFramework;

/// <summary>
/// A top-level endpoint group. Implement <see cref="IEndpointGroup{TParent}"/> to nest it in another group.
/// </summary>
public interface IEndpointGroup
{
    /// <summary>
    /// Type of the parent group, or null for a top-level group.
    /// Set by implementing <see cref="IEndpointGroup{TParent}"/>.
    /// </summary>
    Type? ParentType => null;

    /// <summary>
    /// Creates this group on <paramref name="app"/>, which is the parent group's builder for nested groups.
    /// Endpoints and child groups are mapped onto the returned builder.
    /// Only called for groups that contain endpoints, directly or through child groups.
    /// </summary>
    IEndpointRouteBuilder MapGroup(IEndpointRouteBuilder app);
}

/// <summary>
/// An endpoint group nested inside <typeparamref name="TParent"/>, inheriting its prefix and conventions.
/// </summary>
public interface IEndpointGroup<TParent> : IEndpointGroup
    where TParent : IEndpointGroup
{
    Type? IEndpointGroup.ParentType => typeof(TParent);
}
