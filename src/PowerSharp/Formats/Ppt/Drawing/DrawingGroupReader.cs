// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Media;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>A cluster of shape identifiers (<c>OfficeArtIDCL</c>, [MS-ODRAW] 2.2.46).</summary>
/// <param name="DrawingId">The drawing that owns the cluster (<c>dgid</c>).</param>
/// <param name="ShapeCount">The number of identifiers of the cluster in use (<c>cspidCur</c>).</param>
internal readonly record struct ShapeIdCluster(uint DrawingId, uint ShapeCount);

/// <summary>
/// What all drawings of a document share (<c>OfficeArtDggContainer</c>, T22.08.01): the BLIP store and the clusters of
/// identifiers. <see cref="DrawingReader"/> reads the drawing of each page with it.
/// </summary>
internal sealed class DrawingGroup
{
    private DrawingGroup(BlipSources sources, BlipStoreReader blips, uint maxShapeId, IReadOnlyList<ShapeIdCluster> clusters)
    {
        Sources = sources;
        Blips = blips;
        MaxShapeId = maxShapeId;
        Clusters = clusters;
    }

    /// <summary>The BLIP store; also reads pictures outside the store, such as those of bullets.</summary>
    internal BlipStoreReader Blips { get; }

    /// <summary>The greatest shape identifier that the file states (<c>spidMax</c>).</summary>
    internal uint MaxShapeId { get; }

    /// <summary>The clusters of shape identifiers, from cluster 1.</summary>
    internal IReadOnlyList<ShapeIdCluster> Clusters { get; }

    /// <summary>
    /// Makes the frames of the OLE shapes from the external objects. Without it every OLE shape becomes a frame with its preview and without data.
    /// </summary>
    internal OleObjectMapper? OleObjects { get; set; }

    /// <summary>
    /// Finds the controls. A shape of type <c>msosptHostControl</c> becomes a control only when its class is known, otherwise an
    /// OLE frame with the storage.
    /// </summary>
    internal ControlMapper? Controls { get; set; }

    /// <summary>Makes the frames of the shapes that play a sound or a movie. Without it they are pictures.</summary>
    internal MediaFrameMapper? Media { get; set; }

    /// <summary>Where the pictures come from and what receives the reports.</summary>
    internal BlipSources Sources { get; }

    /// <summary>Reads the drawing group of a document.</summary>
    /// <param name="ppt">The open file.</param>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="container">The <c>DrawingGroupContainer</c> or the <c>OfficeArtDggContainer</c> in it, or <see langword="null"/>.</param>
    /// <param name="presentation">The presentation that receives the images and the preserved records.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="report">Receives the features that the model has no place for, or <see langword="null"/>.</param>
    /// <returns>The drawing group.</returns>
    /// <exception cref="ResourceLimitExceededException">The BLIP store has more entries than <c>MaxBlipEntries</c>.</exception>
    internal static DrawingGroup Read(PptReader ppt, RecordReader reader, RecordEntry? container, Presentation presentation, DiagnosticsReporter reporter, PptLoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(ppt);
        Func<Stream?> openPictures = ppt.Streams.Pictures is null ? static () => null : ppt.Streams.OpenPictures;
        return Read(reader, container, new BlipSources(presentation, reporter, ppt.Limits, openPictures, report));
    }

    /// <summary>Reads the drawing group of a document.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="container">The <c>DrawingGroupContainer</c> or the <c>OfficeArtDggContainer</c> in it, or <see langword="null"/>.</param>
    /// <param name="sources">Where the pictures come from and what receives the reports.</param>
    /// <returns>The drawing group; an empty one when the document has none.</returns>
    internal static DrawingGroup Read(RecordReader reader, RecordEntry? container, BlipSources sources)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(sources);
        if (container is { } outer && outer.Header.Type == (ushort)RecordType.DrawingGroup)
        {
            container = DrawingReader.Find(reader, outer, RecordType.OfficeArtDggContainer);
        }

        if (container is not RecordEntry group)
        {
            return new DrawingGroup(sources, BlipStoreReader.Read(null, null, sources), 0, []);
        }

        RecordEntry? block = null;
        RecordEntry? store = null;
        foreach (RecordEntry record in reader.Children(group))
        {
            switch ((RecordType)record.Header.Type)
            {
                case RecordType.OfficeArtFDGGBlock:
                    block ??= record;
                    break;
                case RecordType.OfficeArtBStoreContainer:
                    store ??= record;
                    break;
                default:
                    // The recently used colors, the colors of the split menus and the property tables with the format of the next shape that is
                    // drawn go back to a .ppt file unchanged. PowerPoint does not use those tables for the shapes of the file.
                    PreservedRecords.Add(sources.Presentation.Settings, reader, record);
                    break;
            }
        }

        uint maxShapeId = 0;
        IReadOnlyList<ShapeIdCluster> clusters = block is RecordEntry fdgg ? ReadClusters(reader, fdgg, sources.Reporter, out maxShapeId) : [];
        return new DrawingGroup(
            sources,
            BlipStoreReader.Read(reader, store, sources),
            maxShapeId,
            clusters);
    }

    // The head has 16 bytes, spidMax, cidcl, cspSaved and cdgSaved; cidcl is one more than the number of clusters of 8 bytes that follow.
    private static List<ShapeIdCluster> ReadClusters(RecordReader reader, in RecordEntry block, DiagnosticsReporter reporter, out uint maxShapeId)
    {
        const int HeadSize = 16;
        const int ClusterSize = 8;
        maxShapeId = 0;
        if (!reader.TryGetBody(block, HeadSize, out ReadOnlySequence<byte> body))
        {
            return [];
        }

        maxShapeId = DocumentReports.ReadUInt32(body, 0);
        long stated = DocumentReports.ReadUInt32(body, 4) - 1L;
        long available = (body.Length - HeadSize) / ClusterSize;
        if (stated > available)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, block.Offset, "cidcl");
        }

        int count = (int)Math.Clamp(stated, 0, available);
        var clusters = new List<ShapeIdCluster>(count);
        for (int i = 0; i < count; i++)
        {
            int offset = HeadSize + (i * ClusterSize);
            clusters.Add(new ShapeIdCluster(DocumentReports.ReadUInt32(body, offset), DocumentReports.ReadUInt32(body, offset + 4)));
        }

        return clusters;
    }
}
