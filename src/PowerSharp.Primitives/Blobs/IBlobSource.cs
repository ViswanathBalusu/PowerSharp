// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// A readable source of the bytes of one blob (spec 01 section 6.5, FR-ARC-040). A blob store backing (a range of the source
/// package, memory or a temporary file) is seen through this interface, so that content is read on demand and is only
/// materialized in memory when an operation needs its bytes.
/// </summary>
/// <remarks>
/// <para>
/// Implementations are immutable views: <see cref="Length"/> and the content never change, and members are safe to call from
/// several threads at once. Each <see cref="OpenRead"/> call returns an independent stream, so concurrent readers do not share a
/// position.
/// </para>
/// <para>
/// A source does not own the content it exposes beyond its own lifetime; whoever created it (normally the blob store) decides
/// when it is released, and using a source after that fails with <see cref="ObjectDisposedException"/>.
/// </para>
/// </remarks>
public interface IBlobSource
{
    /// <summary>Gets the length of the content in bytes. It is not negative and does not change.</summary>
    long Length { get; }

    /// <summary>Opens a new stream over the content.</summary>
    /// <returns>
    /// A readable, seekable stream positioned at the start, with the same length as <see cref="Length"/>, that is not writable.
    /// The caller disposes it; disposing it does not affect the source or other streams.
    /// </returns>
    /// <exception cref="ObjectDisposedException">The source was released.</exception>
    Stream OpenRead();

    /// <summary>Gets the content as memory when it is already resident, without reading or copying it.</summary>
    /// <param name="memory">
    /// The whole content when the method returns <see langword="true"/>, valid while the source is not released; empty otherwise.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the content is held in memory. The default implementation returns <see langword="false"/>, which
    /// is correct for sources that read from a file or a package; callers then use <see cref="OpenRead"/>.
    /// </returns>
    bool TryGetMemory(out ReadOnlyMemory<byte> memory)
    {
        memory = default;
        return false;
    }
}
