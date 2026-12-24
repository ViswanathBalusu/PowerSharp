// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>A file that was made in memory.</summary>
/// <param name="content">The bytes, which must not change any more.</param>
internal sealed class OdfMemoryBlob(byte[] content) : IBlobSource
{
    /// <inheritdoc/>
    public long Length => content.Length;

    /// <inheritdoc/>
    public Stream OpenRead()
    {
        return new MemoryStream(content, writable: false);
    }

    /// <inheritdoc/>
    public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
    {
        memory = content;
        return true;
    }
}
