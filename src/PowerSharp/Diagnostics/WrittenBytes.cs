// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.IO;

namespace PowerSharp.Diagnostics;

/// <summary>
/// Tells how many bytes a save wrote to the stream of the caller: from the position of a stream that can seek, which the writer gets as it is, and by
/// counting the writes to one that cannot.
/// </summary>
internal sealed class WrittenBytes
{
    // The position before the save, or -1 when the writes are counted.
    private readonly long _start = -1;

    internal WrittenBytes(Stream stream)
    {
        if (stream.CanSeek)
        {
            _start = stream.Position;
            Stream = stream;
        }
        else
        {
            Stream = new CountingStream(stream, leaveOpen: true);
        }
    }

    /// <summary>Gets the stream that the writer writes to.</summary>
    internal Stream Stream { get; }

    /// <summary>Gets the number of bytes that were written; valid when the save is complete.</summary>
    internal long Count => _start < 0 ? ((CountingStream)Stream).BytesWritten : Math.Max(0, Stream.Position - _start);
}
