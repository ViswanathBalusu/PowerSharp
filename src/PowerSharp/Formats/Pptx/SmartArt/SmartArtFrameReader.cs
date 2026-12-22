// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Reads the graphic data of a SmartArt frame: <c>dgm:relIds</c>, then the data part and the drawing part (spec 18 section 6.1). Only the parts tell whether the frame holds a
/// diagram that can be read, so they are read with the page. A diagram that cannot be read leaves the frame an <see cref="UnknownGraphicFrame"/> and loses nothing.
/// </summary>
/// <remarks>
/// The writer writes the graphic data as it was read, and the save copies the parts. It does not see changes of the model: story S18.07 adds the writer of the data part.
/// </remarks>
internal sealed class SmartArtFrameReader
{
    private readonly DiagramPartResolver? _parts;
    private readonly KeptGraphicData<DiagramParts> _kept;

    /// <summary>Initializes the reader of one page.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the page.</param>
    /// <param name="transforms">The transforms of the page.</param>
    /// <param name="parts">The parts that the page leads to, or <see langword="null"/> to keep every diagram as it is in the file.</param>
    public SmartArtFrameReader(NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms, DiagramPartResolver? parts)
    {
        _parts = parts;
        _kept = new KeptGraphicData<DiagramParts>(nonVisual, transforms);
    }

    /// <summary>Registers this reader as the handler of the diagram URI.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (_parts is not null)
        {
            _ = seams.GraphicData.Register(GraphicDataKind.SmartArt, Read);
        }
    }

    /// <summary>Registers the writer.</summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    public void RegisterWriter(ShapeTreeWriteSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        ShapeChildWriter? previous = seams.GraphicData;
        seams.GraphicData = previous is null ? Write : (services, shape) => previous(services, shape) || Write(services, shape);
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
    public void CopyPreservation(Shape from, Shape to, SmartArtFrameReader target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _kept.Copy(from, to, target._kept);
    }

    /// <summary>Gets the graphic data that was kept for a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The element, or <see langword="null"/> for a frame that was not read here.</returns>
    public PreservedPayload? GetKept(Shape frame)
    {
        return _kept.TryGet(frame, out PreservedPayload? payload, out _) ? payload : null;
    }

    private bool Write(ShapeWriteServices services, Shape shape)
    {
        if (shape is not SmartArtFrame || !_kept.TryGet(shape, out PreservedPayload? graphicData, out _))
        {
            return false;
        }

        services.WritePayload(graphicData);
        return true;
    }

    private GraphicFrame Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        return _kept.Read(services, reader, staging, uri, (context, graphicData) => TryLoad(context, graphicData, location));
    }

    private (GraphicFrame Frame, DiagramParts Parts)? TryLoad(PptxReadContext context, PptxPartReader graphicData, DiagnosticLocation location)
    {
        if (!_parts!.TryResolve(ReadRelationshipIds(graphicData), out DiagramParts? parts, out string? failed))
        {
            ReportUnreadable(context, location, "r:" + failed + " of dgm:relIds does not lead to a part of its kind");
            return null;
        }

        var frame = new SmartArtFrame();
        SmartArtDiagram diagram = frame.Diagram;
        DiagramLimit? limit = null;
        if (!TryReadPart(context, parts.Data, frame, DataModelReader.Dgm, "dataModel", content => limit = DataModelReader.Read(content, diagram.Data)))
        {
            ReportUnreadable(context, location, parts.Data.Name.Value + " is not a readable data model");
            return null;
        }

        SmartArtDrawing? drawing = null;
        if (limit is null
            && _parts.FindDrawing(context, diagram.Data.DrawingLink?.RelationshipId) is { } drawingPart
            && !TryReadPart(context, drawingPart, frame, DataModelExtensions.Dsp, "drawing", content => drawing = DrawingPartReader.Read(content, out limit)))
        {
            ReportUnreadable(context, location, drawingPart.Name.Value + " is not a readable drawing");
            return null;
        }

        if (limit is not null)
        {
            context.Scope.Diagnostics.Report(
                DiagnosticDescriptors.SmartArtLimitWasExceeded,
                location,
                [new KeyValuePair<string, string>("limit", limit.Name), new KeyValuePair<string, string>("value", limit.Value.ToString(CultureInfo.InvariantCulture))],
                Key(location));
            return null;
        }

        diagram.Load(drawing);
        return (frame, parts);
    }

    // The attributes of the first dgm:relIds. The reader gives Strict names as Transitional ones.
    private static DiagramRelationshipIds ReadRelationshipIds(PptxPartReader reader)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "relIds" && reader.NamespaceURI == DataModelReader.Dgm)
            {
                return new DiagramRelationshipIds(Get("dm"), Get("lo"), Get("qs"), Get("cs"));
            }
        }

        return default;

        string? Get(string name)
        {
            return reader.GetAttribute(name, PptxNames.Relationships);
        }
    }

    private bool TryReadPart(PptxReadContext context, OpcPart part, SmartArtFrame frame, string namespaceUri, string root, Action<DiagramContentReader> read)
    {
        try
        {
            using PptxPartReader reader = context.OpenPart(part);
            DataPartRelationships hosts = _parts!.Hosts;
            var content = new DiagramContentReader(context, reader, new DiagramContentReader.Holder(), hosts.CreateImageHost(part, frame), hosts.CreateHyperlinkHost(part));
            return content.ReadRoot(namespaceUri, root, () => read(content));
        }
        catch (XmlException)
        {
            return false;
        }
    }

    private static void ReportUnreadable(PptxReadContext context, DiagnosticLocation location, string reason)
    {
        context.Scope.Diagnostics.Report(DiagnosticDescriptors.DiagramPartIsMissingUnreadable, location, [new KeyValuePair<string, string>("reason", reason)], Key(location));
    }

    // Each frame is reported on its own.
    private static string Key(DiagnosticLocation location)
    {
        return string.Create(CultureInfo.InvariantCulture, $"diagram:{location.Line}:{location.Column}");
    }
}
