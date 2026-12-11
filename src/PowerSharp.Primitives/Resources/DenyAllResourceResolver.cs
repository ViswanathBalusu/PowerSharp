// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// The resolver that denies every request and touches nothing (FR-DIA-230): the default of
/// <see cref="ResourceResolutionOptions.Resolver"/>. <c>ResourceResolvers.DenyAll</c> (T05.04.02) returns <see cref="Instance"/>.
/// </summary>
internal sealed class DenyAllResourceResolver : IResourceResolver
{
    private static readonly ValueTask<ResourceResolution> s_denied = new(new ResourceResolution.Denied("No resource resolver is configured."));

    private DenyAllResourceResolver()
    {
    }

    /// <summary>Gets the one instance; the resolver has no state and is thread-safe.</summary>
    public static DenyAllResourceResolver Instance { get; } = new();

    /// <inheritdoc />
    public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
    {
        return s_denied;
    }
}
