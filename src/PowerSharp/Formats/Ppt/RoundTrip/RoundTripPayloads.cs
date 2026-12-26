// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Media;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>
/// Opens the packages and the XML that the round-trip records of one file hold (FR-PPT-289), with the readers and the limits of PPTX files.
/// </summary>
/// <remarks>
/// All of them share one operation, so that the limits for the whole package count for all payloads of the file together. What those readers report stays here, because
/// it names parts that no user of the file knows; content that cannot be read is one PS2212 at the offset of its record, and an exceeded limit ends the load.
/// </remarks>
internal sealed class RoundTripPayloads : IDisposable
{
    private readonly Presentation _presentation;
    private readonly DiagnosticsReporter _reporter;
    private readonly OperationScope _scope;

    /// <summary>Initializes the reader of the payloads of a file.</summary>
    /// <param name="presentation">The presentation that is built.</param>
    /// <param name="owner">The operation of the load.</param>
    /// <param name="temporaryDirectory">The directory for temporary files, or <see langword="null"/> for the default.</param>
    internal RoundTripPayloads(Presentation presentation, OperationScope owner, string? temporaryDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(owner);
        _presentation = presentation;
        _reporter = owner.Diagnostics;
        _scope = new OperationScope(
            owner.Limits,
            new DiagnosticsReporter(DiagnosticsSinks.Null),
            null,
            owner.TimeProvider,
            temporaryDirectory,
            cancellation: owner.Cancellation);
        Context = new PptxReadContext(_scope);
    }

    /// <summary>Gets how many of the payloads the model was made from.</summary>
    internal PptRoundTripUse Use { get; } = new();

    /// <summary>Gets the context of the XML readers.</summary>
    internal PptxReadContext Context { get; }

    /// <summary>Reads content, and reports it with PS2212 when that is not possible.</summary>
    /// <typeparam name="T">The kind of result.</typeparam>
    /// <param name="offset">The offset of the record.</param>
    /// <param name="what">What the record holds.</param>
    /// <param name="read">Reads the content; <see langword="null"/> says that it is not what it should be.</param>
    /// <returns>The result, or <see langword="null"/> after the report.</returns>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded.</exception>
    internal T? Read<T>(long offset, string what, Func<T?> read)
        where T : class
    {
        T? result = null;
        try
        {
            result = read();
        }
        catch (ResourceLimitExceededException exception)
        {
            _reporter.ThrowLimitExceeded(
                exception.LimitId, exception.ConfiguredValue, exception.ObservedValue, new DiagnosticLocation(PptStreamSet.PowerPointDocumentName, offset));
        }
        catch (Exception exception) when (exception is PowerSharpException or XmlException or InvalidDataException)
        {
            result = null;
        }

        if (result is null)
        {
            DocumentReports.Report(_reporter, DiagnosticDescriptors.RoundTripRecordContentInvalid, offset, what);
        }

        return result;
    }

    /// <summary>Opens a package.</summary>
    /// <param name="content">The bytes of the ZIP archive.</param>
    /// <param name="findSlide">Gives the slide that a part name stands for, or <see langword="null"/> for a package whose links are not read: the binary records have them.</param>
    /// <returns>The package.</returns>
    internal RoundTripPackage Open(ReadOnlyMemory<byte> content, Func<PartName, Slide?>? findSlide = null)
    {
        return new RoundTripPackage(PptReader.OpenZipPayload(content, _scope), _presentation, Context, findSlide);
    }

    /// <summary>Opens the XML text of a record, on its root element.</summary>
    /// <param name="content">The bytes.</param>
    /// <param name="read">Reads the element.</param>
    /// <typeparam name="T">The kind of result.</typeparam>
    /// <returns>The result, or <see langword="null"/> when there is no element.</returns>
    internal T? ReadXml<T>(byte[] content, Func<XmlReader, T?> read)
        where T : class
    {
        using var stream = new MemoryStream(content, writable: false);
        using XmlReader reader = Context.OpenUninterpreted(stream, PptStreamSet.PowerPointDocumentName, length: content.Length);
        return reader.MoveToContent() == XmlNodeType.Element ? read(reader) : null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _scope.Dispose();
    }
}

/// <summary>A package inside a record, whose images are images of the presentation.</summary>
internal sealed class RoundTripPackage
{
    private readonly Presentation _presentation;
    private readonly PptxReadContext _context;
    private readonly OpcPackage _package;
    private readonly PartGraph _graph;
    private readonly BinaryPartRegistrar _binaries;
    private readonly HyperlinkPartBindings _links;

    /// <summary>Initializes the package.</summary>
    /// <param name="package">The opened package.</param>
    /// <param name="presentation">The presentation that is built.</param>
    /// <param name="context">The context of the XML readers.</param>
    /// <param name="findSlide">Gives the slide that a part name stands for, or <see langword="null"/> to read no links.</param>
    internal RoundTripPackage(OpcPackage package, Presentation presentation, PptxReadContext context, Func<PartName, Slide?>? findSlide = null)
    {
        _links = findSlide is null
            ? new HyperlinkPartBindings()
            : new HyperlinkPartBindings { SlideOfPart = findSlide, CustomShowById = presentation.CustomShows.FindById, ReadAudio = ReadAudio };
        _package = package;
        _presentation = presentation;
        _context = context;
        _graph = PartGraph.Build(package, context.Scope);
        _binaries = new BinaryPartRegistrar(presentation.Blobs, context.Scope);
        foreach (RegisteredBinaryPart part in _binaries.Register(PartDispatcher.DispatchAll(_graph, context.Scope)))
        {
            // The package is gone when the load ends, so nothing of it can be read later.
            _ = _binaries.GetBlobId(part);
        }

        Images = new ImagePartReader(presentation, _binaries, context.Scope.Diagnostics);
    }

    /// <summary>Gets the reader of the images.</summary>
    internal ImagePartReader Images { get; }

    /// <summary>Gets the relationships of the package, in their order.</summary>
    internal IReadOnlyList<PartGraphEdge> PackageEdges => _graph.PackageEdges;

    /// <summary>Finds the part that the package names with a relationship.</summary>
    /// <param name="type">The end of the relationship type, behind the last slash.</param>
    /// <returns>The part, or <see langword="null"/>.</returns>
    internal PartGraphNode? Find(string type)
    {
        foreach (PartGraphEdge edge in _graph.PackageEdges)
        {
            if (Is(edge, type))
            {
                return edge.Target;
            }
        }

        return null;
    }

    /// <summary>Finds the part that another part names with a relationship.</summary>
    /// <param name="source">The part.</param>
    /// <param name="type">The end of the relationship type, behind the last slash.</param>
    /// <returns>The part, or <see langword="null"/>.</returns>
    internal static PartGraphNode? Find(PartGraphNode source, string type)
    {
        foreach (PartGraphEdge edge in source.Outgoing)
        {
            if (Is(edge, type))
            {
                return edge.Target;
            }
        }

        return null;
    }

    /// <summary>Reads a part as an element.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The root element, or <see langword="null"/> for a part without content.</returns>
    internal XElement? ReadXml(PartGraphNode part)
    {
        if (_package.GetPart(part.Name) is not { } content)
        {
            return null;
        }

        using Stream stream = content.OpenRead();
        using XmlReader reader = _context.OpenUninterpreted(stream, part.Name.Value);
        return reader.MoveToContent() == XmlNodeType.Element ? (XElement)XNode.ReadFrom(reader) : null;
    }

    /// <summary>Finds a media part that a part names.</summary>
    /// <param name="part">The part.</param>
    /// <param name="relationshipId">The relationship.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    internal BlobId? FindBinary(PartGraphNode part, string relationshipId)
    {
        return part.Part.Relationships.GetById(relationshipId) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } name }
            && _binaries.TryGet(name, out RegisteredBinaryPart? binary)
                ? _binaries.GetBlobId(binary!)
                : null;
    }

    /// <summary>Reads a part as the PPTX reader reads a page.</summary>
    /// <param name="part">The part whose relationships the content names.</param>
    /// <param name="read">Reads the part with the readers of shapes, which it completes when it has read a page.</param>
    internal void ReadPart(PartGraphNode part, Action<PageReadOptions, PageShapeReaders> read)
    {
        RelationshipCollection relationships = part.Part.Relationships;
        IHyperlinkReadHost links = CreateLinks(relationships);
        var late = new LatePartReads(_context.Scope, _context.Conformance);
        var shapes = new PageShapeReaders(
            Images.CreateHost(relationships),
            links,
            id => FindContentPart(relationships, id),
            target => _package.GetPart(PartName.Parse(target.PartName))?.OpenRead(),
            new ObjectReadBindings(
                _presentation,
                name => _binaries.TryGet(name, out RegisteredBinaryPart? binary) ? () => _binaries.GetBlobId(binary!) : null,
                _package.GetPart)
            {
                GetMedia = FindMedia,
            },
            new DiagramPartResolver(
                relationships, _package.GetPart, new DataPartRelationships(Images.CreateHost, CreateLinks), late, new DiagramPartClaims(static _ => { }), part.Name)
            {
                IdSeed = _presentation.Ids.Seed,
            },
            new ChartPartResolver(relationships, _package.GetPart, Images.CreateHost, CreateLinks, late));
        using var canonical = CanonicalNodeWriter.ForRead(shapes, _context.Scope);
        read(new PageReadOptions { ShapeSeams = shapes.Seams, BlipHost = shapes.Blips, HyperlinkHost = links, Canonical = canonical.Write, FindSound = id => FindBinary(part, id) }, shapes);
    }

    private static bool Is(PartGraphEdge edge, string type)
    {
        string name = edge.Relationship.Type;
        return name.Length > type.Length && name[^(type.Length + 1)] == '/' && name.EndsWith(type, StringComparison.Ordinal);
    }

    // The sound of a link, which the model holds in memory.
    private ReadOnlyMemory<byte>? ReadAudio(PartName name)
    {
        if (!_binaries.TryGet(name, out RegisteredBinaryPart? binary))
        {
            return null;
        }

        using Stream content = _presentation.Blobs.Get(_binaries.GetBlobId(binary!)).OpenRead();
        _context.Scope.Budget.Charge(LimitIds.MemoryBudgetBytes, content.Length);
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    // The media of a frame, which stays in the presentation.
    private MediaAsset? FindMedia(PartName name)
    {
        if (!_binaries.TryGet(name, out RegisteredBinaryPart? binary) || _package.GetPart(name) is not { } part)
        {
            return null;
        }

        int dot = name.Value.LastIndexOf('.');
        return _presentation.Media.RegisterLoaded(_binaries.GetBlobId(binary!), part.ContentType, dot > name.Value.LastIndexOf('/') ? name.Value[(dot + 1)..] : null);
    }

    private RelationshipHyperlinkHost CreateLinks(RelationshipCollection relationships)
    {
        return new RelationshipHyperlinkHost(relationships, _links);
    }

    private PartReference? FindContentPart(RelationshipCollection relationships, string id)
    {
        return relationships.GetById(id) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } name } relationship
            && _package.GetPart(name) is { ContentType.Length: > 0 } target
            ? new PartReference(id, relationship.Type, name.Value, target.ContentType)
            : null;
    }
}
