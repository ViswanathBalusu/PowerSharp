// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Per-thread scratch buffers for the path algorithms that flatten a path before they work on it (the dasher and hit testing),
/// so that calls allocate nothing after warm-up (NFR-DLS-003). A buffer is taken out of its slot while a call uses it, so
/// reentrant or nested use gets a fresh buffer instead of sharing one.
/// </summary>
internal static class PathScratch
{
    // A buffer that grew past this many elements is dropped instead of being kept for the next call.
    private const int MaxRetainedCapacity = 1 << 20;

    [ThreadStatic]
    private static ArrayBufferWriter<Vector2>? s_points;

    [ThreadStatic]
    private static ArrayBufferWriter<FlatSubpath>? s_subpaths;

    [ThreadStatic]
    private static ArrayBufferWriter<Vector2>? s_head;

    [ThreadStatic]
    private static ArrayBufferWriter<Vector2>? s_dash;

    internal static ArrayBufferWriter<Vector2> RentPoints()
    {
        return Take(ref s_points);
    }

    internal static void ReturnPoints(ArrayBufferWriter<Vector2> writer)
    {
        Give(ref s_points, writer);
    }

    internal static ArrayBufferWriter<FlatSubpath> RentSubpaths()
    {
        return Take(ref s_subpaths);
    }

    internal static void ReturnSubpaths(ArrayBufferWriter<FlatSubpath> writer)
    {
        Give(ref s_subpaths, writer);
    }

    internal static ArrayBufferWriter<Vector2> RentHead()
    {
        return Take(ref s_head);
    }

    internal static void ReturnHead(ArrayBufferWriter<Vector2> writer)
    {
        Give(ref s_head, writer);
    }

    /// <summary>Takes the buffer for the points of the dash that is built under a clip.</summary>
    /// <returns>An empty buffer.</returns>
    internal static ArrayBufferWriter<Vector2> RentDash()
    {
        return Take(ref s_dash);
    }

    /// <summary>Gives the buffer of <see cref="RentDash"/> back.</summary>
    /// <param name="writer">The buffer.</param>
    internal static void ReturnDash(ArrayBufferWriter<Vector2> writer)
    {
        Give(ref s_dash, writer);
    }

    private static ArrayBufferWriter<T> Take<T>(ref ArrayBufferWriter<T>? slot)
    {
        ArrayBufferWriter<T>? writer = slot;
        if (writer is null)
        {
            return new ArrayBufferWriter<T>();
        }

        slot = null;
        return writer;
    }

    private static void Give<T>(ref ArrayBufferWriter<T>? slot, ArrayBufferWriter<T> writer)
    {
        if (writer.Capacity > MaxRetainedCapacity)
        {
            return;
        }

        writer.ResetWrittenCount();
        slot = writer;
    }
}
