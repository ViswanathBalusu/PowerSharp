// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Rendering.Caching;

/// <summary>
/// Keeps rendered pictures by their keys (FR-ENH-341), in memory (<see cref="MemoryRenderCacheStore"/>) or in a store of the caller.
/// A store must be safe to use from several threads at a time and may forget any entry at any time.
/// </summary>
/// <remarks>
/// The rendering methods wait for the returned tasks on the calling thread, so an implementation must not need that thread to complete them.
/// An exception of a store reaches the caller of the rendering method; a store that should not fail a rendering catches its own exceptions
/// and reports a miss. A value that the store returns for another key than the one it was stored with, or a damaged one, counts as a miss.
/// </remarks>
public interface IRenderCacheStore
{
    /// <summary>Gets the value that was stored for a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">A token that cancels the lookup.</param>
    /// <returns>The bytes, or <see langword="null"/> when the store has none for the key.</returns>
    ValueTask<ReadOnlyMemory<byte>?> GetAsync(RenderCacheKey key, CancellationToken cancellationToken);

    /// <summary>Stores a value.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The bytes. The store may keep the memory: it is not changed afterwards.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A task that ends when the value is stored or dropped.</returns>
    ValueTask SetAsync(RenderCacheKey key, ReadOnlyMemory<byte> value, CancellationToken cancellationToken);
}
