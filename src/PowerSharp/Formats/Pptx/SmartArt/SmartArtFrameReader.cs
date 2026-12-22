// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Reads the graphic data of a SmartArt frame: <c>dgm:relIds</c>, then the data part and the drawing part (spec 18 section 6.1). Only the data part tells whether the frame holds a
/// diagram that can be read, so it is read with the page; the drawing and the definitions are read when somebody asks for them (NFR-SMA-001). A diagram that cannot be read leaves the frame an <see cref="UnknownGraphicFrame"/> and loses nothing.
/// </summary>
/// <remarks>
/// The writer writes the graphic data as it was read, and the save copies the parts. Until T18.07.04 writes the data part of a changed diagram, a change of the model is lost and reported as PS1816.
/// </remarks>
internal sealed class SmartArtFrameReader
{
    private readonly DiagramPartResolver? _parts;
    private readonly KeptGraphicData<LoadedDiagram> _kept;

    /// <summary>Initializes the reader of one page.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the page.</param>
    /// <param name="transforms">The transforms of the page.</param>
    /// <param name="parts">The parts that the page leads to, or <see langword="null"/> to keep every diagram as it is in the file.</param>
    public SmartArtFrameReader(NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms, DiagramPartResolver? parts)
    {
        _parts = parts;
        _kept = new KeptGraphicData<LoadedDiagram>(nonVisual, transforms);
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
        if (target != this && _kept.TryGet(from, out _, out LoadedDiagram? loaded))
        {
            // The copy can outlive the package that the hash is read from.
            _ = loaded.ContentHash.Value;
        }

        _kept.Copy(from, to, target._kept);
    }

    /// <summary>Gets the graphic data that was kept for a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The element, or <see langword="null"/> for a frame that was not read here.</returns>
    public PreservedPayload? GetKept(Shape frame)
    {
        return _kept.TryGet(frame, out PreservedPayload? payload, out _) ? payload : null;
    }

    /// <summary>Gets the parts of the diagram of a frame that an earlier frame has, so that the frame needs copies of them (SR-SMA-006).</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The parts, or <see langword="null"/> when there are none.</returns>
    public IReadOnlySet<PartName>? GetSharedParts(Shape frame)
    {
        return _kept.TryGet(frame, out _, out LoadedDiagram? loaded) ? loaded.Shared : null;
    }

    private bool Write(ShapeWriteServices services, Shape shape)
    {
        if (shape is not SmartArtFrame frame || !_kept.TryGet(shape, out PreservedPayload? graphicData, out LoadedDiagram? loaded))
        {
            return false;
        }

        OperationScope scope = services.Writer.Scope;
        if (DataModelWriter.GetContentHash(frame.Diagram.Data, scope.Limits) != loaded.ContentHash.Value)
        {
            ReportNotWritten(scope, services.Writer.PartName, frame);
        }

        services.WritePayload(graphicData);
        return true;
    }

    private GraphicFrame Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        return _kept.Read(services, reader, staging, uri, (context, graphicData) => TryLoad(context, graphicData, location));
    }

    private (GraphicFrame Frame, LoadedDiagram Loaded)? TryLoad(PptxReadContext context, PptxPartReader graphicData, DiagnosticLocation location)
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

        if (limit is not null)
        {
            ReportLimit(context, location, limit);
            return null;
        }

        // The hash is that of the file, so a repaired diagram counts as changed (FR-SMA-406).
        Lazy<UInt128> contentHash = CreateContentHash(context, parts.Data, diagram.Data);
        Repair(context, location, _parts.IdSeed, diagram.Data);

        OpcPart? drawingPart = _parts.FindDrawing(context, diagram.Data.DrawingLink?.RelationshipId);
        if (drawingPart is null || drawingPart.Relationships.Count > 0)
        {
            // The images and hyperlinks of a drawing become part of the presentation, which only the load can do.
            diagram.Load(drawingPart is null ? null : ReadDrawing(context, drawingPart, frame));
        }
        else
        {
            LatePartReads late = _parts.Late;
            diagram.LoadLater(() => late.Run(own => ReadDrawing(own, drawingPart, frame)));
        }

        diagram.Definitions = CreateDefinitions(_parts.Late, parts.Layout);
        IReadOnlySet<PartName>? shared = _parts.Claim(parts, drawingPart);
        if (shared is not null)
        {
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.DiagramPartSharedBySeveralFrames, location, deduplicationKey: Key(location));
        }

        return (frame, new LoadedDiagram(parts, contentHash, shared));
    }

    // Spec 18 section 8.2. Each diagram counts from the seed of the presentation on its own, so that its new IDs do not depend on the other diagrams.
    private static void Repair(PptxReadContext context, DiagnosticLocation location, Guid seed, SmartArtDataModel data)
    {
        var ids = new DeterministicIds(seed);
        IReadOnlyList<string> points = SmartArtRepair.RepairTree(data, ids);
        if (points.Count > 0)
        {
            context.Scope.Diagnostics.Report(
                DiagnosticDescriptors.DataModelStructureRepaired,
                location,
                [new KeyValuePair<string, string>("points", string.Join(' ', points.Take(20)))],
                Key(location));
        }
    }

    // Only the save asks for the hash, and it costs as much as the read (NFR-SMA-001), so the save reads the part again. The model of a part with relationships is hashed now,
    // because its images and hyperlinks belong to the read of the page.
    private Lazy<UInt128> CreateContentHash(PptxReadContext context, OpcPart part, SmartArtDataModel read)
    {
        ResourceLimits limits = context.Scope.Limits;
        if (part.Relationships.Count > 0)
        {
            return new Lazy<UInt128>(DataModelWriter.GetContentHash(read, limits));
        }

        LatePartReads late = _parts!.Late;
        return new Lazy<UInt128>(() => late.RunSilently(own =>
        {
            var frame = new SmartArtFrame();
            _ = TryReadPart(own, part, frame, DataModelReader.Dgm, "dataModel", content => _ = DataModelReader.Read(content, frame.Diagram.Data));
            return DataModelWriter.GetContentHash(frame.Diagram.Data, limits);
        }));
    }

    // The drawing is a cache, so a diagram whose drawing cannot be read is one without a drawing. The save keeps the part.
    private SmartArtDrawing? ReadDrawing(PptxReadContext context, OpcPart part, SmartArtFrame frame)
    {
        var location = new DiagnosticLocation(PartName: part.Name.Value);
        SmartArtDrawing? drawing = null;
        DiagramLimit? limit = null;
        if (!TryReadPart(context, part, frame, DataModelExtensions.Dsp, "drawing", content => drawing = DrawingPartReader.Read(content, out limit)))
        {
            ReportUnreadable(context, location, part.Name.Value + " is not a readable drawing");
            return null;
        }

        if (limit is not null)
        {
            ReportLimit(context, location, limit);
            return null;
        }

        if (frame.Presentation is { } presentation)
        {
            PageShapeReaders.RegisterHolders(presentation, drawing!);
        }

        return drawing;
    }

    // The definitions are parsed when somebody asks for them, so that a deck that is only read or copied does not pay for them (NFR-SMA-001).
    private static SmartArtDefinitions CreateDefinitions(LatePartReads late, OpcPart layout)
    {
        return new SmartArtDefinitions(() => late.Run(context =>
        {
            LayoutDefinition? definition;
            try
            {
                definition = LayoutDefinitionReader.Read(context, layout);
            }
            catch (XmlException)
            {
                definition = null;
            }

            if (definition is null)
            {
                ReportUnreadable(context, new DiagnosticLocation(PartName: layout.Name.Value), layout.Name.Value + " is not a readable layout definition");
            }

            return definition;
        }));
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

    private static void ReportLimit(PptxReadContext context, DiagnosticLocation location, DiagramLimit limit)
    {
        context.Scope.Diagnostics.Report(
            DiagnosticDescriptors.SmartArtLimitWasExceeded,
            location,
            [new KeyValuePair<string, string>("limit", limit.Name), new KeyValuePair<string, string>("value", limit.Value.ToString(CultureInfo.InvariantCulture))],
            Key(location));
    }

    private static void ReportNotWritten(OperationScope scope, string partName, SmartArtFrame frame)
    {
        // A frame of a part that is no page of the deck has no ref.
        string? reference = ElementRef.TryOf(frame, out ElementRef? found) ? found.ToString() : null;
        string name = reference ?? string.Create(CultureInfo.InvariantCulture, $"{partName}#{frame.Id}");
        scope.Diagnostics.Report(
            DiagnosticDescriptors.DiagramEditNotWritten,
            new DiagnosticLocation(PartName: partName),
            [new KeyValuePair<string, string>("frame", name)],
            "PS1816:" + name,
            reference);
    }

    // Each frame is reported on its own.
    private static string Key(DiagnosticLocation location)
    {
        return string.Create(CultureInfo.InvariantCulture, $"diagram:{location.PartName}:{location.Line}:{location.Column}");
    }
}

/// <summary>What the load keeps of a diagram beside its model.</summary>
/// <param name="Parts">Its parts.</param>
/// <param name="ContentHash">The hash of the data model as it was read (<see cref="DataModelWriter.GetContentHash"/>), which tells whether it was changed since.</param>
/// <param name="Shared">The parts that an earlier frame has as well, or <see langword="null"/>.</param>
internal sealed record LoadedDiagram(DiagramParts Parts, Lazy<UInt128> ContentHash, IReadOnlySet<PartName>? Shared);
