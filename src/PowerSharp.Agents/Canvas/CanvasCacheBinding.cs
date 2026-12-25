// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Caching;

namespace PowerSharp.Agents;

/// <summary>
/// The render cache of the host as the canvas uses it (FR-AGT-162): a store that fails, for example a distributed one that cannot be reached, counts as one that has nothing,
/// so that the slide is drawn and nothing of the failure reaches a client.
/// </summary>
/// <param name="store">The store of <see cref="AgentHostOptions.RenderCache"/>.</param>
internal sealed class CanvasCacheBinding(IRenderCacheStore store) : IRenderCacheStore
{
    /// <summary>Gets the store for the canvas, or <see langword="null"/> when the host has none.</summary>
    internal static IRenderCacheStore? Of(AgentHostOptions options)
    {
        return options.RenderCache is { } store ? new CanvasCacheBinding(store) : null;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The store belongs to the application, and an image does not depend on it.")]
    public async ValueTask<ReadOnlyMemory<byte>?> GetAsync(RenderCacheKey key, CancellationToken cancellationToken)
    {
        try
        {
            return await store.GetAsync(key, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The store belongs to the application, and an image does not depend on it.")]
    public async ValueTask SetAsync(RenderCacheKey key, ReadOnlyMemory<byte> value, CancellationToken cancellationToken)
    {
        try
        {
            await store.SetAsync(key, value, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The image is drawn again the next time.
        }
    }
}
