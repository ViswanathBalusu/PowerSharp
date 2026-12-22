// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Objects;
using PowerSharp.Objects.Vml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>
/// Maps compatibility graphic frames (<c>com:legacyDrawing@spid</c>) whose VML shape is a diagram to <see cref="LegacyDiagramFrame"/> (spec 15 section 5.4, SR-MED-050). A diagram is a <c>v:group</c>
/// with <c>editas</c> other than <c>canvas</c>, or with an <c>o:diagram</c> element. The element is written back with the bytes of the file; anything else stays an <see cref="UnknownGraphicFrame"/>.
/// </summary>
internal sealed class LegacyDiagramMapping
{
    private const string Compatibility = GraphicDataUriTable.LegacyDiagramUri;

    private readonly ObjectReadBindings? _bindings;
    private readonly KeptGraphicData<object> _kept;
    private PartName? _partName;

    /// <summary>Initializes the mapping of one part.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the part.</param>
    /// <param name="transforms">The transforms of the part.</param>
    /// <param name="bindings">The parts of the package, or <see langword="null"/> to keep every diagram as it is in the file.</param>
    public LegacyDiagramMapping(NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms, ObjectReadBindings? bindings)
    {
        _kept = new KeptGraphicData<object>(nonVisual, transforms);
        _bindings = bindings;
    }

    /// <summary>Registers the reader.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (_bindings is not null)
        {
            _ = seams.GraphicData.Register(GraphicDataKind.LegacyDiagram, Read);
        }
    }

    /// <summary>Registers the writer.</summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    public void RegisterWriter(ShapeTreeWriteSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        ShapeChildWriter? data = seams.GraphicData;
        seams.GraphicData = data is null ? Write : (services, shape) => data(services, shape) || Write(services, shape);
    }

    /// <summary>Completes the frames of a page after its part was read.</summary>
    public void CompleteFrames()
    {
        _kept.CompleteFrames();
    }

    /// <summary>Plans what was kept for the diagrams of a tree.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="tree">The shape tree.</param>
    public void Plan(PreservedXmlEmitter emitter, ShapeTree tree)
    {
        _kept.Plan(emitter, tree);
    }

    /// <summary>Copies what was kept for a diagram.</summary>
    /// <param name="from">The frame that was read.</param>
    /// <param name="to">The same frame, or its clone.</param>
    /// <param name="target">The mapping that gets the entry.</param>
    public void CopyPreservation(Shape from, Shape to, LegacyDiagramMapping target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _kept.Copy(from, to, target._kept);
    }

    private GraphicFrame? Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri)
    {
        _partName = reader.PartName is { } name ? PartName.Parse(name) : null;
        return _kept.Read(services, reader, staging, uri, ReadFrame);
    }

    private (GraphicFrame Frame, object State)? ReadFrame(PptxReadContext context, PptxPartReader reader)
    {
        if (_partName is not { } partName || _bindings!.GetPart(partName) is not { } page || reader.IsEmptyElement)
        {
            return null;
        }

        string? shapeId = null;
        int depth = reader.Depth;
        while (PowerSharp.Formats.Pptx.DrawingML.FillReader.NextChild(reader, depth))
        {
            if (shapeId is null && reader.NamespaceURI == Compatibility && reader.LocalName == "legacyDrawing")
            {
                shapeId = reader.GetAttribute("spid");
            }

            _ = reader.ReadRawElement(out _);
        }

        if (string.IsNullOrEmpty(shapeId))
        {
            return null;
        }

        foreach ((PartName name, byte[] content) in OleVmlForm.ReadDrawings(page, _bindings.GetPart))
        {
            if (VmlElement.Find(context.Scope, name.Value, content, shapeId) is { } found && Recognize(found.Shape) is { } kind)
            {
                var frame = new LegacyDiagramFrame(found.Shape, found.ShapeTypes, kind);
                return (frame, frame);
            }
        }

        return null;
    }

    private static LegacyDiagramKind? Recognize(VmlElement shape)
    {
        if (shape is not { Name: "group", IsOffice: false } || string.Equals(shape.Get("editas"), "canvas", StringComparison.Ordinal))
        {
            return null;
        }

        return shape.Get("editas") switch
        {
            "orgchart" => LegacyDiagramKind.OrganizationChart,
            "cycle" => LegacyDiagramKind.Cycle,
            "radial" => LegacyDiagramKind.Radial,
            "stacked" => LegacyDiagramKind.Pyramid,
            "venn" => LegacyDiagramKind.Venn,
            "bullseye" => LegacyDiagramKind.Target,
            _ => shape.Children.Any(static child => child is { Name: "diagram", IsOffice: true }) ? LegacyDiagramKind.Unknown : null,
        };
    }

    private bool Write(ShapeWriteServices services, Shape shape)
    {
        return shape is LegacyDiagramFrame
            && _kept.TryGet(shape, out PreservedPayload? payload, out _)
            && services.Emitter.WritePayload(services.Writer.Writer, payload);
    }
}
