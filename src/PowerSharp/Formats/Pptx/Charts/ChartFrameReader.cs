// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Reads the graphic data of a chart frame, classic or extended (spec 16 sections 5.1 and 5.2). Only the relationship and the content type of the chart part are looked at; the part is read when somebody asks for the
/// chart. A frame without a chart part stays an <see cref="UnknownGraphicFrame"/> and loses nothing.
/// </summary>
internal sealed class ChartFrameReader
{
    private readonly ChartPartResolver? _parts;
    private readonly ShapeTransformTable? _transforms;
    private readonly KeptGraphicData<ChartPartSet> _kept;

    /// <summary>Initializes the reader of one page.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the page.</param>
    /// <param name="transforms">The transforms of the page.</param>
    /// <param name="parts">The parts that the page leads to, or <see langword="null"/> to keep every chart as it is in the file.</param>
    public ChartFrameReader(NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms, ChartPartResolver? parts)
    {
        _parts = parts;
        _transforms = transforms;
        _kept = new KeptGraphicData<ChartPartSet>(nonVisual, transforms);
    }

    /// <summary>Gets the writer of the frames and of their fallbacks, which uses what this reader kept.</summary>
    public ChartFrameWriter? Writer { get; private set; }

    /// <summary>Registers this reader as the handler of the two chart URIs.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (_parts is not null)
        {
            _ = seams.GraphicData.Register(GraphicDataKind.Chart, (services, reader, staging, uri) => Read(services, reader, staging, uri, ChartKind.Classic));
            _ = seams.GraphicData.Register(GraphicDataKind.ChartEx, (services, reader, staging, uri) => Read(services, reader, staging, uri, ChartKind.Extended));
        }
    }

    /// <summary>Registers the writer.</summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    /// <param name="isCanonical">Whether the write is a hash of the page, which the content of a chart part is not part of.</param>
    public void RegisterWriter(ShapeTreeWriteSeams seams, bool isCanonical)
    {
        Writer = new ChartFrameWriter(_kept, isCanonical);
        Writer.Register(seams);
    }

    /// <summary>Completes the frames after the page was read.</summary>
    public void CompleteFrames()
    {
        _kept.CompleteFrames();
    }

    /// <summary>Plans the kept graphic data of the frames of a tree.</summary>
    /// <param name="emitter">The emitter of the page.</param>
    /// <param name="tree">The shape tree.</param>
    public void Plan(PreservedXmlEmitter emitter, ShapeTree tree)
    {
        _kept.Plan(emitter, tree);
    }

    /// <summary>Copies what was kept for a frame.</summary>
    /// <param name="from">The frame that was read.</param>
    /// <param name="to">The same frame, or its clone.</param>
    /// <param name="target">The reader that gets the entry.</param>
    public void CopyPreservation(Shape from, Shape to, ChartFrameReader target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _kept.Copy(from, to, target._kept);
    }

    /// <summary>Gets a value indicating whether the frame, or the original of a clone, was read from a file, so that the save has a chart part for it.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    public bool HasPart(Shape frame)
    {
        return _kept.TryGet(frame, out _, out _);
    }

    /// <summary>Gets the parts of the chart of a frame as they were read.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The parts, or <see langword="null"/> for a frame that was not read here.</returns>
    public ChartPartSet? GetParts(Shape frame)
    {
        return _kept.TryGet(frame, out _, out ChartPartSet? parts) ? parts : null;
    }

    /// <summary>Gets the size that a frame had in the file.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The size, or <see langword="null"/> when the file gives the frame none, or it was not read here.</returns>
    public Size2D? GetReadSize(Shape frame)
    {
        return HasPart(frame) && _transforms?.TryGetEntry(frame, out ShapeTransformTable.Entry? entry) == true ? entry!.ReadTransform?.Extent : null;
    }

    /// <summary>Gets the graphic data that was kept for a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The element, or <see langword="null"/> for a frame that was not read here.</returns>
    public PreservedPayload? GetKept(Shape frame)
    {
        return _kept.TryGet(frame, out PreservedPayload? payload, out _) ? payload : null;
    }

    private GraphicFrame Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri, ChartKind kind)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        return _kept.Read(services, reader, staging, uri, (context, graphicData) =>
        {
            string? id = ReadRelationshipId(graphicData, kind);
            if (_parts!.Find(id, kind) is not { } parts)
            {
                context.Scope.Diagnostics.Report(DiagnosticDescriptors.ChartPartMissing, location, deduplicationKey: "chart:" + id);
                return null;
            }

            var frame = new ChartFrame(uri, kind, Load);
            if (ChartPartResolver.MustReadNow(parts))
            {
                frame = new ChartFrame(uri, ChartPartReader.Read(context, parts, _parts, frame));
            }

            return (frame, parts);

            Chart Load(ChartFrame target)
            {
                return _parts.Late.Run(own =>
                {
                    Chart chart = ChartPartReader.Read(own, parts, _parts, target);
                    if (target.Presentation is { } presentation)
                    {
                        RegisterHolders(presentation, chart);
                    }

                    return chart;
                });
            }
        });
    }

    /// <summary>Adds the nodes of a chart with preserved content to the inventory of the presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="chart">The chart as it was read.</param>
    public static void RegisterHolders(Presentation presentation, Chart chart)
    {
        foreach (ModelNode node in chart.PreservedHolders)
        {
            presentation.RegisterPreservedHolder(node);
        }
    }

    // The r:id of the first c:chart or cx:chart. The reader gives Strict names as Transitional ones.
    private static string? ReadRelationshipId(PptxPartReader reader, ChartKind kind)
    {
        string namespaceUri = kind == ChartKind.Classic ? ChartExNamespaces.C : ChartExNamespaces.Cx;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "chart" && reader.NamespaceURI == namespaceUri)
            {
                return reader.GetAttribute("id", PptxNames.Relationships);
            }
        }

        return null;
    }
}
