// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Records;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Gives the shapes of a file their identifiers and writes the <c>OfficeArtFDGGBlock</c> that says which drawing has which ones.
/// </summary>
/// <remarks>
/// Identifiers come in clusters of 1024, and a cluster belongs to one drawing. A drawing starts a cluster with its group shape and keeps the second identifier for the background; the
/// cluster <c>n</c> has the identifiers from <c>1024 n</c> (measured). A drawing with more shapes takes the next free cluster.
/// </remarks>
internal sealed class ShapeIdAllocator
{
    private const int ClusterSize = 1024;

    private readonly List<(int Drawing, int Used)> _clusters = [];
    private int _drawings;
    private int _shapes;

    /// <summary>Starts a drawing and gives the identifier of its group shape; the next one belongs to the background.</summary>
    /// <param name="drawing">The number of the drawing, from 1.</param>
    /// <returns>The identifier.</returns>
    internal uint BeginDrawing(int drawing)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(drawing, 1);
        _clusters.Add((drawing, 2));
        _drawings++;
        _shapes++;
        return (uint)_clusters.Count * ClusterSize;
    }

    /// <summary>Gives the identifier of the next shape of the drawing that was started last.</summary>
    /// <returns>The identifier.</returns>
    internal uint Next()
    {
        if (_clusters.Count == 0)
        {
            throw new InvalidOperationException("No drawing was started.");
        }

        (int drawing, int used) = _clusters[^1];
        if (used == ClusterSize)
        {
            _clusters.Add((drawing, 0));
            used = 0;
        }

        _clusters[^1] = (drawing, used + 1);
        _shapes++;
        return (uint)((_clusters.Count * ClusterSize) + used);
    }

    /// <summary>Writes the <c>OfficeArtFDGGBlock</c>.</summary>
    /// <param name="writer">The writer, in the <c>OfficeArtDggContainer</c>.</param>
    internal void Write(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.BeginAtom((ushort)RecordType.OfficeArtFDGGBlock);
        writer.WriteUInt32(_clusters.Count == 0 ? 0 : (uint)((_clusters.Count * ClusterSize) + _clusters[^1].Used));
        writer.WriteUInt32((uint)_clusters.Count + 1);
        writer.WriteUInt32((uint)_shapes);
        writer.WriteUInt32((uint)_drawings);
        foreach ((int drawing, int used) in _clusters)
        {
            writer.WriteUInt32((uint)drawing);
            writer.WriteUInt32((uint)used);
        }

        writer.EndAtom();
    }
}
