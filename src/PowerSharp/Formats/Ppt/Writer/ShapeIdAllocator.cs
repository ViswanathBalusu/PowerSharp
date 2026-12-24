// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Records;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>The identifiers of a drawing.</summary>
/// <param name="Group">The group shape around the shapes.</param>
/// <param name="Background">The background.</param>
/// <param name="Shapes">The shapes, in the order in which they were asked for.</param>
/// <param name="Last">The greatest identifier that is used.</param>
internal sealed record DrawingShapeIds(uint Group, uint Background, uint[] Shapes, uint Last);

/// <summary>
/// Gives the shapes of a file their identifiers and writes the <c>OfficeArtFDGGBlock</c> that says which drawing has which ones.
/// </summary>
/// <remarks>
/// Identifiers come in clusters of 1024, and a cluster belongs to one drawing. A drawing starts a cluster with its group shape and keeps the second identifier for the background; the
/// cluster <c>n</c> has the identifiers from <c>1024 n</c> (measured). A drawing with more shapes gets the clusters after it. A shape keeps the identifier of the model when that lies in
/// the clusters of its drawing (FR-PPT-322).
/// </remarks>
internal sealed class ShapeIdAllocator
{
    private const int ClusterSize = 1024;
    private const int Reserved = 2;

    private readonly List<(int Drawing, int Used)> _clusters = [];
    private int _drawings;
    private long _shapes;

    /// <summary>Gives the shapes of a drawing their identifiers.</summary>
    /// <param name="drawing">The number of the drawing, from 1.</param>
    /// <param name="wanted">The identifier that each shape has in the model, or 0; group shapes count too, the one around the drawing and the background do not.</param>
    /// <returns>The identifiers.</returns>
    internal DrawingShapeIds Allocate(int drawing, ReadOnlySpan<uint> wanted)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(drawing, 1);
        long first = ((long)_clusters.Count + 1) * ClusterSize;
        int clusters = (int)(((long)wanted.Length + Reserved + ClusterSize - 1) / ClusterSize);
        long end = first + ((long)clusters * ClusterSize);
        if (end > int.MaxValue)
        {
            throw new InvalidOperationException("The presentation has more shapes than a file has identifiers.");
        }

        var taken = new BitArray(clusters * ClusterSize);
        taken[0] = true;
        taken[1] = true;
        uint[] ids = new uint[wanted.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            long place = wanted[i] - first;
            if (place >= Reserved && wanted[i] < end && !taken[(int)place])
            {
                taken[(int)place] = true;
                ids[i] = wanted[i];
            }
        }

        int next = Reserved;
        for (int i = 0; i < ids.Length; i++)
        {
            if (ids[i] == 0)
            {
                while (taken[next])
                {
                    next++;
                }

                taken[next] = true;
                ids[i] = (uint)(first + next);
            }
        }

        int last = 1;
        for (int cluster = 0; cluster < clusters; cluster++)
        {
            int used = 0;
            for (int i = 0; i < ClusterSize; i++)
            {
                used = taken[(cluster * ClusterSize) + i] ? i + 1 : used;
            }

            last = used == 0 ? last : (cluster * ClusterSize) + used - 1;
            _clusters.Add((drawing, used));
        }

        _drawings++;
        _shapes += ids.Length + 1L;
        return new DrawingShapeIds((uint)first, (uint)first + 1, ids, (uint)(first + last));
    }

    /// <summary>Writes the <c>OfficeArtFDGGBlock</c>.</summary>
    /// <param name="writer">The writer, in the <c>OfficeArtDggContainer</c>.</param>
    internal void Write(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.BeginAtom((ushort)RecordType.OfficeArtFDGGBlock);
        writer.WriteUInt32(_clusters.Count == 0 ? 0 : (uint)((_clusters.Count * ClusterSize) + _clusters[^1].Used));
        writer.WriteUInt32((uint)_clusters.Count + 1);
        writer.WriteUInt32((uint)Math.Min(_shapes, uint.MaxValue));
        writer.WriteUInt32((uint)_drawings);
        foreach ((int drawing, int used) in _clusters)
        {
            writer.WriteUInt32((uint)drawing);
            writer.WriteUInt32((uint)used);
        }

        writer.EndAtom();
    }
}
