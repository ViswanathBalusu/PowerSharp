// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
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
/// The writer writes the graphic data as it was read; <see cref="SmartArtPartTracker"/> copies the parts or writes them. A write without parts reports a changed diagram as PS1816.
/// </remarks>
internal sealed class SmartArtFrameReader
{
    private readonly DiagramPartResolver? _parts;
    private readonly KeptGraphicData<LoadedDiagram> _kept;

    // For the writer: the frames whose parts are in the save, with the relationships of the new ones.
    private readonly Dictionary<Shape, DiagramRelationshipIds?> _written = new(ReferenceEqualityComparer.Instance);
    private bool _isCanonical;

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
    /// <param name="isCanonical">Whether the write is a hash of the page, which the content of a diagram is not part of.</param>
    public void RegisterWriter(ShapeTreeWriteSeams seams, bool isCanonical)
    {
        ArgumentNullException.ThrowIfNull(seams);
        _isCanonical = isCanonical;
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
        if (target != this && _kept.TryGet(from, out PreservedPayload? payload, out LoadedDiagram? loaded))
        {
            // The copy can outlive the package that the hashes are read from.
            UInt128 contentHash = loaded.ContentHash.Value;
            ImmutableArray<UInt128> shapeHashes = loaded.ShapeHashes.Value;
            if (from is SmartArtFrame { Diagram: { } source } && to is SmartArtFrame { Diagram: { } copy })
            {
                // An import drops the links to slides from the model and from the parts alike, which is no edit of the diagram.
                ResourceLimits limits = ResourceLimits.Server;
                if (DataModelWriter.GetContentHash(source.Data, limits) == contentHash)
                {
                    contentHash = DataModelWriter.GetContentHash(copy.Data, limits);
                }

                if (GetShapeHashes(source.DrawingIfRead, limits).SequenceEqual(shapeHashes) && copy.DrawingIfRead is { } drawing)
                {
                    shapeHashes = GetShapeHashes(drawing, limits);
                }
            }

            target._kept.Set(to, payload, loaded with { ContentHash = new Lazy<UInt128>(contentHash), ShapeHashes = new Lazy<ImmutableArray<UInt128>>(shapeHashes) });
        }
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

    /// <summary>Gets what the load kept of the diagram of a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The state, or <see langword="null"/> for a frame that was not read here.</returns>
    public LoadedDiagram? GetLoaded(Shape frame)
    {
        return _kept.TryGet(frame, out _, out LoadedDiagram? loaded) ? loaded : null;
    }

    /// <summary>Tells the writer that the parts of a frame are in the save.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="ids">The relationships of the page to the parts that the save added: all four of a new diagram, or the missing definitions of one that was read; <see langword="null"/> for none.</param>
    public void SetWritten(Shape frame, DiagramRelationshipIds? ids)
    {
        _written[frame] = ids;
    }

    private bool Write(ShapeWriteServices services, Shape shape)
    {
        if (shape is not SmartArtFrame frame)
        {
            return false;
        }

        bool isWritten = _written.TryGetValue(shape, out DiagramRelationshipIds? ids);
        if (_kept.TryGet(shape, out PreservedPayload? graphicData, out LoadedDiagram? loaded))
        {
            OperationScope scope = services.Writer.Scope;
            if (!_isCanonical && !isWritten && DataModelWriter.GetContentHash(frame.Diagram.Data, scope.Limits) != loaded.ContentHash.Value)
            {
                SmartArtPartTracker.ReportNotWritten(scope, services.Writer.PartName, frame, "this write has no diagram parts");
            }

            if (ids is { } added)
            {
                WriteWithNewDefinitions(services, graphicData, added);
            }
            else
            {
                services.WritePayload(graphicData);
            }

            return true;
        }

        if (ids is null && !_isCanonical)
        {
            return false;
        }

        SmartArtFrameWriter.WriteGraphicData(services, ids);
        return true;
    }

    // The graphic data of the file with the relationships of the definitions that the save added.
    private static void WriteWithNewDefinitions(ShapeWriteServices services, PreservedPayload graphicData, DiagramRelationshipIds added)
    {
        XElement element = GraphicDataXml.Load(services, graphicData);
        XElement relationships = element.Descendants(XName.Get("relIds", DataModelReader.Dgm)).First();
        Set("lo", added.Layout);
        Set("qs", added.QuickStyle);
        Set("cs", added.Colors);
        GraphicDataXml.Write(services, element);

        void Set(string name, string? id)
        {
            if (id is not null)
            {
                relationships.SetAttributeValue(XName.Get(name, PptxNames.Relationships), id);
            }
        }
    }

    private GraphicFrame Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        return _kept.Read(services, reader, staging, uri, (context, graphicData) => TryLoad(context, graphicData, location, staging));
    }

    private (GraphicFrame Frame, LoadedDiagram Loaded)? TryLoad(PptxReadContext context, PptxPartReader graphicData, DiagnosticLocation location, UnknownGraphicFrame staging)
    {
        DiagramRelationshipIds ids = ReadRelationshipIds(graphicData);
        if (!_parts!.TryResolve(ids, out DiagramParts? parts, out string? failed))
        {
            ReportUnreadable(context, location, "r:" + failed + " of dgm:relIds does not lead to a part of its kind");
            return null;
        }

        var frame = new SmartArtFrame();
        SmartArtDiagram diagram = frame.Diagram;
        diagram.Limits = context.Scope.Limits;
        DiagramLimit? limit = null;
        if (!TryReadPart(context, parts.Data, frame, DataModelReader.Dgm, "dataModel", content => limit = DataModelReader.Read(content, diagram.Data)))
        {
            ReportUnreadable(context, location, parts.Data.Name.Value + " is not a readable data model");
            KeepDrawing(context, staging, diagram.Data.DrawingLink?.RelationshipId);
            return null;
        }

        if (limit is not null)
        {
            ReportLimit(context, location, limit);
            KeepDrawing(context, staging, diagram.Data.DrawingLink?.RelationshipId);
            return null;
        }

        SmartArtDefinitions? definitions = SmartArtRepair.SubstituteDefinitions(
            diagram.Data, CreateDefinitions(_parts.Late, parts), parts.Layout is null, parts.QuickStyle is null, parts.Colors is null, out string? substituted);
        if (definitions is null)
        {
            ReportUnreadable(context, location, "the " + substituted + " definition is missing and the library has none with the identifier of the document point");
            KeepDrawing(context, staging, diagram.Data.DrawingLink?.RelationshipId);
            return null;
        }

        if (substituted is not null)
        {
            _parts.MarkChanged();
            context.Scope.Diagnostics.Report(
                DiagnosticDescriptors.DefinitionPartIsMissing, location, [new KeyValuePair<string, string>("definitions", substituted)], Key(location) + ":PS1809");
        }

        // The hash is that of the file, so a repaired diagram counts as changed (FR-SMA-406).
        Lazy<UInt128> contentHash = CreateContentHash(context, parts.Data, diagram.Data);
        Repair(context, location, _parts, diagram);

        OpcPart? drawingPart = _parts.FindDrawing(context, diagram.Data.DrawingLink?.RelationshipId, out string? drawingId);
        Lazy<ImmutableArray<UInt128>> shapeHashes;
        if (drawingPart is null || drawingPart.Relationships.Count > 0)
        {
            // The images and hyperlinks of a drawing become part of the presentation, which only the load can do.
            diagram.Load(drawingPart is null ? null : ReadDrawing(context, drawingPart, frame));
            shapeHashes = new Lazy<ImmutableArray<UInt128>>(GetShapeHashes(diagram.Drawing, context.Scope.Limits));
        }
        else
        {
            LatePartReads late = _parts.Late;
            diagram.LoadLater(() => late.Run(own => ReadDrawing(own, drawingPart, frame)));
            shapeHashes = new Lazy<ImmutableArray<UInt128>>(() => late.RunSilently(own => GetShapeHashes(ReadDrawing(own, drawingPart, new SmartArtFrame()), own.Scope.Limits)));
        }

        diagram.Definitions = definitions;
        IReadOnlySet<PartName>? shared = _parts.Claim(parts, drawingPart);
        if (shared is not null)
        {
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.DiagramPartSharedBySeveralFrames, location, deduplicationKey: Key(location));
        }

        return (frame, new LoadedDiagram(parts, ids, drawingId, contentHash, shapeHashes, shared));
    }

    // A diagram without a data model can still be shown (RR-SMA-016). Its frame stays unknown, so that nobody edits it and the save writes what the file has.
    private void KeepDrawing(PptxReadContext context, UnknownGraphicFrame staging, string? drawingId)
    {
        if (_parts!.FindDrawing(context, drawingId, out _) is { } part)
        {
            var frame = new SmartArtFrame();
            if (ReadDrawing(context, part, frame) is { } drawing)
            {
                frame.Diagram.Load(drawing);
                staging.ReadOnlyDiagram = frame.Diagram;
            }
        }
    }

    // Spec 18 section 8.2. Each diagram counts from the seed of the presentation on its own, so that its new IDs do not depend on the other diagrams.
    private static void Repair(PptxReadContext context, DiagnosticLocation location, DiagramPartResolver parts, SmartArtDiagram diagram)
    {
        SmartArtDataModel data = diagram.Data;
        var ids = new DeterministicIds(parts.IdSeed);
        Report(DiagnosticDescriptors.DuplicateModelIDRenumbered, SmartArtRepair.RepairIds(data, ids));
        Report(DiagnosticDescriptors.DataModelStructureRepaired, SmartArtRepair.RepairTree(data, ids));
        Report(DiagnosticDescriptors.DanglingConnectionOrTransitionReferenceRemoved, SmartArtRepair.RepairReferences(data, ids, out bool isPresentationBroken));
        if (isPresentationBroken)
        {
            diagram.LoadBrokenPresentation();
        }

        // One diagnostic per kind of repair and diagram, with the first of the affected IDs.
        void Report(DiagnosticDescriptor descriptor, IReadOnlyList<string> affected)
        {
            if (affected.Count > 0)
            {
                parts.MarkChanged();
                context.Scope.Diagnostics.Report(
                    descriptor,
                    location,
                    [new KeyValuePair<string, string>("points", string.Join(' ', affected.Take(20)))],
                    Key(location) + ":" + descriptor.Code.ToString());
            }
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

    private static ImmutableArray<UInt128> GetShapeHashes(SmartArtDrawing? drawing, ResourceLimits limits)
    {
        return drawing is null ? [] : DrawingPartWriter.GetShapeHashes(drawing, limits);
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
    private static SmartArtDefinitions CreateDefinitions(LatePartReads late, DiagramParts parts)
    {
        return new SmartArtDefinitions(
            () => ReadDefinition<LayoutDefinition>(late, parts.Layout, "layout", static (context, part) => (LayoutDefinitionReader.Read(context, part, out DiagramLimit? limit), limit)),
            () => ReadDefinition<QuickStyleDefinition>(late, parts.QuickStyle, "quick-style", static (context, part) => (QuickStyleDefinitionReader.Read(context, part), null)),
            () => ReadDefinition<ColorsDefinition>(late, parts.Colors, "colors", static (context, part) => (ColorsDefinitionReader.Read(context, part), null)));
    }

    private static T? ReadDefinition<T>(LatePartReads late, OpcPart? part, string kind, Func<PptxReadContext, OpcPart, (T? Definition, DiagramLimit? Limit)> read)
        where T : class
    {
        if (part is null)
        {
            return null;
        }

        return late.Run(context =>
        {
            T? definition = null;
            DiagramLimit? limit = null;
            try
            {
                (definition, limit) = read(context, part);
            }
            catch (XmlException)
            {
                // Reported below.
            }

            if (limit is not null)
            {
                ReportLimit(context, new DiagnosticLocation(PartName: part.Name.Value), limit);
            }
            else if (definition is null)
            {
                ReportUnreadable(context, new DiagnosticLocation(PartName: part.Name.Value), part.Name.Value + " is not a readable " + kind + " definition");
            }

            return definition;
        });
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

    // Each frame is reported on its own.
    private static string Key(DiagnosticLocation location)
    {
        return string.Create(CultureInfo.InvariantCulture, $"diagram:{location.PartName}:{location.Line}:{location.Column}");
    }
}

/// <summary>What the load keeps of a diagram beside its model.</summary>
/// <param name="Parts">Its parts.</param>
/// <param name="Ids">The relationships of the page to them.</param>
/// <param name="DrawingId">The relationship of the page to the drawing, or <see langword="null"/>.</param>
/// <param name="ContentHash">The hash of the data model as it was read (<see cref="DataModelWriter.GetContentHash"/>), which tells whether it was changed since.</param>
/// <param name="ShapeHashes">The hashes of the shapes of the drawing as they were read (<see cref="DrawingPartWriter.GetShapeHashes"/>), or none without a readable drawing.</param>
/// <param name="Shared">The parts that an earlier frame has as well, or <see langword="null"/>.</param>
internal sealed record LoadedDiagram(
    DiagramParts Parts, DiagramRelationshipIds Ids, string? DrawingId, Lazy<UInt128> ContentHash, Lazy<ImmutableArray<UInt128>> ShapeHashes, IReadOnlySet<PartName>? Shared);
