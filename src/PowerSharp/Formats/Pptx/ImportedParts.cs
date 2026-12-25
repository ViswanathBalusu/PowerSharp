// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Media;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx;

/// <summary>Where the state is that the readers kept for a shape beside the model (<see cref="PageShapeReaders.FindHome"/>).</summary>
/// <param name="Layout">The layout of the part that the shape was read from.</param>
/// <param name="Readers">The readers that hold the state.</param>
/// <param name="Imported">The parts that came along when the shape was imported from another presentation, or <see langword="null"/> for a shape of the source package.</param>
internal sealed record ShapeHome(PagePartLayout Layout, PageShapeReaders Readers, ImportedParts? Imported);

/// <summary>A part of another presentation, whose bytes are in the blob store of the presentation that it was imported into.</summary>
internal sealed class ImportedPart
{
    /// <summary>Gets the name that the part had, from which the save makes a new one.</summary>
    public required PartName Name { get; init; }

    /// <summary>Gets the kind of the part.</summary>
    public required PartKind Kind { get; init; }

    /// <summary>Gets the content type.</summary>
    public required string ContentType { get; init; }

    /// <summary>Gets the relationships, whose internal targets are names of other imported parts.</summary>
    public required ImmutableArray<Relationship> Relationships { get; init; }

    /// <summary>Gets the identity of the content.</summary>
    public required BlobId Id { get; init; }

    /// <summary>Gets the content.</summary>
    public required IBlobSource Content { get; init; }

    /// <summary>Gets the relationship of the page that the data part of a SmartArt names as its drawing (<c>dsp:dataModelExt/@relId</c>), or <see langword="null"/>.</summary>
    public string? DrawingRelationshipId { get; init; }

    /// <summary>Gets or sets whether <c>p14:media</c> names the part.</summary>
    public bool IsMedia { get; set; }

    /// <summary>Gets where <see cref="DrawingRelationshipId"/> stands in the bytes.</summary>
    public int DrawingOffset { get; init; }

    /// <summary>Gets the content with another relationship for the drawing.</summary>
    /// <param name="relationshipId">The relationship of the page that is written.</param>
    /// <returns>The bytes.</returns>
    public byte[] WithDrawing(string relationshipId)
    {
        using Stream content = Content.OpenRead();
        byte[] bytes = new byte[Content.Length];
        content.ReadExactly(bytes);
        return
        [
            .. bytes.AsSpan(0, DrawingOffset),
            .. Encoding.UTF8.GetBytes(relationshipId),
            .. bytes.AsSpan(DrawingOffset + Encoding.UTF8.GetByteCount(DrawingRelationshipId!)),
        ];
    }
}

/// <summary>The parts that came with the shapes of one import, by the names they had in the presentation they came from.</summary>
internal sealed class ImportedParts
{
    private readonly Dictionary<PartName, ImportedPart> _parts = [];
    private readonly HashSet<PartName> _pages = [];

    /// <summary>Gets a part.</summary>
    /// <param name="name">The name that it had.</param>
    /// <param name="part">The part.</param>
    /// <returns><see langword="true"/> when the import brought it.</returns>
    public bool TryGet(PartName name, [NotNullWhen(true)] out ImportedPart? part)
    {
        return _parts.TryGetValue(name, out part);
    }

    /// <summary>Tells whether a name was that of a page, which an import of shapes does not bring.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> for a page.</returns>
    public bool IsPage(PartName name)
    {
        return _pages.Contains(name);
    }

    /// <summary>Tells whether a part is known, as a part or as a page.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool Contains(PartName name)
    {
        return _parts.ContainsKey(name) || _pages.Contains(name);
    }

    /// <summary>Adds a part.</summary>
    /// <param name="part">The part.</param>
    public void Add(ImportedPart part)
    {
        _parts.Add(part.Name, part);
    }

    /// <summary>Records the name of a page.</summary>
    /// <param name="name">The name.</param>
    public void AddPage(PartName name)
    {
        _ = _pages.Add(name);
    }
}

/// <summary>
/// Takes along what the shapes of one part of another presentation keep beside the model (spec 09 FR-SHP-254): the relationships that their kept content names, the parts behind them with everything below, and
/// the alternate content they were read from. The result (<see cref="Complete"/>) holds nothing of the source presentation, so that it may be disposed.
/// </summary>
/// <remarks>
/// The identifiers inside the kept content stay those of the part that was read, as for a clone inside one presentation; the save gives each a relationship of the part that it writes
/// (<see cref="PageShapeWriters"/>). A relationship to a page is known but leads nowhere, because an import of shapes brings no pages.
/// </remarks>
internal sealed class ShapeHomeImport
{
    private const string Marker = "PSHimportedDrawing";

    private readonly PptxSourcePackage? _package;
    private readonly ImageImporter _images;
    private readonly BlobStore _blobs;
    private readonly ImportedRelationships _relationships = new();
    private readonly ImportedParts _parts = new();
    private readonly List<AlternateContentBlock> _blocks = [];
    private readonly Dictionary<Shape, Shape> _standIns = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes the import of the shapes of one part.</summary>
    /// <param name="source">Where the state of the shapes is in the source presentation.</param>
    /// <param name="package">The package of the source presentation, or <see langword="null"/> when it has none.</param>
    /// <param name="images">The importer of the images.</param>
    /// <param name="blobs">The blob store of the target presentation.</param>
    public ShapeHomeImport(ShapeHome source, PptxSourcePackage? package, ImageImporter images, BlobStore blobs)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(blobs);
        Source = source;
        _package = package;
        _images = images;
        _blobs = blobs;
        Home = new ShapeHome(PagePartLayout.Empty, new PageShapeReaders(_relationships, HyperlinkTargets.None), _parts);
    }

    /// <summary>Gets where the state of the originals is.</summary>
    public ShapeHome Source { get; }

    /// <summary>Gets where the state of the imported shapes is. The layout is complete after <see cref="Complete"/>.</summary>
    public ShapeHome Home { get; private set; }

    /// <summary>Gets a value indicating whether kept content links to a slide or custom show, which is not imported.</summary>
    public bool DropsPageLink { get; private set; }

    /// <summary>Returns whether kept content that was carried since the last call links to a slide or custom show.</summary>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool TakeDroppedPageLink()
    {
        bool dropped = DropsPageLink;
        DropsPageLink = false;
        return dropped;
    }

    /// <summary>Takes a relationship along that kept content names.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The image it leads to, as a handle of the target presentation, or <see langword="null"/>.</returns>
    public ImageReference? Carry(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        IBlipReadHost read = Source.Readers.Blips;
        if (_relationships.GetRelationship(id) is { } known)
        {
            return _relationships.TryGetImage(known, out ImageReference taken) ? taken : null;
        }

        if (id.Length == 0 || read.GetRelationship(id) is not { } relationship)
        {
            // It led nowhere in the source, and does so in the target.
            return null;
        }

        relationship = Transitional(relationship);
        if (read.TryGetImage(relationship, out ImageReference image))
        {
            ImageReference own = _images.Map(image);
            _relationships.Add(relationship, own);
            return own;
        }

        _relationships.Add(relationship, null);
        if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target })
        {
            CarryPart(target);
            DropsPageLink |= _parts.IsPage(target);
            if (_parts.TryGet(target, out ImportedPart? part))
            {
                part.IsMedia |= string.Equals(relationship.Type, MediaWriter.MediaRelationshipType, StringComparison.Ordinal);
                if (part.DrawingRelationshipId is { } drawing)
                {
                    _ = Carry(drawing);
                }
            }
        }

        return null;
    }

    /// <summary>Takes along what the readers keep for a shape and no node names: the ink part, the alternate content that the shape was read from and that a group holds.</summary>
    /// <param name="shape">The shape of the source presentation.</param>
    /// <returns>The images that the kept XML names, with their identifiers.</returns>
    public List<(string RelationshipId, ImageReference Image)> CarryShape(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        var images = new List<(string RelationshipId, ImageReference Image)>();
        if (shape is ContentPart ink)
        {
            _ = Carry(Source.Readers.Ink.GetRelationshipId(ink));
        }

        if ((Source.Readers.SmartArt.GetKept(shape) ?? Source.Readers.Ole.GetKept(shape) ?? Source.Readers.Models.GetKept(shape) ?? Source.Readers.Charts.GetKept(shape)) is { Text: { } graphicData })
        {
            // The images of the preview are recorded for the frame already.
            CarryXml(graphicData, []);
        }

        if (Source.Readers.NonVisual.TryGetPreservation(shape, out NonVisualPreservation? nonVisual))
        {
            CarryExtensions(new RunPropertiesReadResult(nonVisual.ClickExtensions, nonVisual.HoverExtensions), images);
        }

        if (shape.AlternateContent is { } info)
        {
            // The picture for programs that do not know the chart shows what a redaction masked, and nothing writes it any more.
            CarryBlock(info.Block, images, withParts: shape is not ChartFrame { IsFallbackRedacted: true });
        }

        if (shape is GroupShape { PreservedOrNull: { } kept })
        {
            foreach (PreservedPayload payload in kept)
            {
                CarryBlock(payload, images);
            }
        }

        return images;
    }

    /// <summary>Takes along what the extensions of hyperlinks refer to.</summary>
    /// <param name="extensions">The extensions as read.</param>
    /// <param name="images">Gets the images that they name, with their identifiers.</param>
    public void CarryExtensions(RunPropertiesReadResult extensions, List<(string RelationshipId, ImageReference Image)> images)
    {
        CarryAll(extensions.ClickExtensions, images);
        CarryAll(extensions.HoverExtensions, images);
    }

    /// <summary>Makes <see cref="Home"/> complete, when everything was taken along.</summary>
    public void Complete()
    {
        if (_blocks.Count > 0)
        {
            PagePartLayout empty = PagePartLayout.Empty;
            Home = Home with { Layout = new PagePartLayout(null, new AlternateContentLayout([.. _blocks]), [], null, null, empty.ShapeExtensionLists) };
        }
    }

    private void CarryBlock(PreservedPayload payload, List<(string RelationshipId, ImageReference Image)> images, bool withParts = true)
    {
        if (!Source.Layout.AlternateContent.TryGetBlock(payload, out AlternateContentBlock? block) || _blocks.Exists(known => known.Payload.IsSameEntryAs(payload)))
        {
            return;
        }

        AlternateContentBlock copy = block!.CopyWithStandIns(StandInFor, KeptPageLinks.Drop);
        DropsPageLink |= !string.Equals(copy.Record.RawXml, block.Record.RawXml, StringComparison.Ordinal);
        _blocks.Add(copy);
        if (withParts)
        {
            CarryXml(copy.Record.RawXml, images);
        }
    }

    private void CarryAll(ImmutableArray<string> extensions, List<(string RelationshipId, ImageReference Image)> images)
    {
        if (!extensions.IsDefault)
        {
            foreach (string xml in extensions)
            {
                CarryXml(xml, images);
            }
        }
    }

    private void CarryXml(string xml, List<(string RelationshipId, ImageReference Image)> images)
    {
        _ = RawXmlRelationships.Rewrite(xml, attribute =>
        {
            if (Carry(attribute.Id) is { } image)
            {
                images.Add((attribute.Id, image));
            }

            return attribute.Id;
        });
    }

    // Stands for the shape that a block was read into, which only its hash is needed of, so that the block does not hold the source presentation.
    private Shape StandInFor(Shape read)
    {
        if (!_standIns.TryGetValue(read, out Shape? standIn))
        {
            standIn = new AutoShape();
            CanonicalNodeWriter.CopyRead(read, standIn);
            _standIns.Add(read, standIn);
        }

        return standIn;
    }

    private void CarryPart(PartName first)
    {
        var queue = new Queue<PartName>();
        queue.Enqueue(first);
        while (queue.TryDequeue(out PartName name))
        {
            if (_parts.Contains(name))
            {
                continue;
            }

            if (Source.Imported is { } imported ? imported.IsPage(name) : _package is not null && IsPage(KindOf(name)))
            {
                _parts.AddPage(name);
                continue;
            }

            if (ReadPart(name) is not { } part)
            {
                continue;
            }

            _parts.Add(part);
            foreach (Relationship relationship in part.Relationships)
            {
                if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target })
                {
                    queue.Enqueue(target);
                }
            }
        }
    }

    private ImportedPart? ReadPart(PartName name)
    {
        if (Source.Imported is { } imported)
        {
            if (!imported.TryGet(name, out ImportedPart? known))
            {
                return null;
            }

            using Stream bytes = known.Content.OpenRead();
            BlobId copied = _blobs.Add(bytes);
            return new ImportedPart
            {
                Name = name,
                Kind = known.Kind,
                ContentType = known.ContentType,
                Relationships = known.Relationships,
                Id = copied,
                Content = _blobs.Get(copied),
                DrawingRelationshipId = known.DrawingRelationshipId,
                DrawingOffset = known.DrawingOffset,
            };
        }

        if (_package?.Package.GetPart(name) is not { } part)
        {
            return null;
        }

        PartKind kind = KindOf(name);
        string contentType = part.ContentType;
        if (_package.FindReplacedPart?.Invoke(name) is { } replaced)
        {
            using Stream bytes = replaced.OpenRead();
            BlobId other = _blobs.Add(bytes);
            return new ImportedPart
            {
                Name = name,
                Kind = kind,
                ContentType = contentType,
                Relationships = [.. part.Relationships.Select(Carried)],
                Id = other,
                Content = _blobs.Get(other),
            };
        }

        using MemoryStream? translated = Translate(part, contentType);
        string? drawing = null;
        int offset = 0;
        BlobId id;
        if (kind is PartKind.DiagramData or PartKind.DiagramDrawing && RewriteDiagram(translated, part, kind, out drawing, out offset) is { } marked)
        {
            id = _blobs.Add(marked);
        }
        else
        {
            using Stream content = translated ?? part.OpenRead();
            id = _blobs.Add(content);
        }

        return new ImportedPart
        {
            Name = name,
            Kind = kind,
            ContentType = contentType,
            Relationships = [.. part.Relationships.Select(Carried)],
            Id = id,
            Content = _blobs.Get(id),
            DrawingRelationshipId = drawing,
            DrawingOffset = offset,
        };
    }

    // The writers make Transitional XML, which a save as Strict translates as a whole.
    private MemoryStream? Translate(OpcPart part, string contentType)
    {
        if (_package!.Content.Tracker?.Conformance != OoxmlConformance.Strict || !ConformanceTranslator.IsTranslated(contentType))
        {
            return null;
        }

        var output = new MemoryStream();
        using Stream content = part.OpenRead();
        new ConformanceTranslator(_package.Scope, OoxmlConformance.Transitional, static (_, _) => { }).Translate(content, output, part.Name.Value);
        output.Position = 0;
        return output;
    }

    // Drops the links to slides, and finds the place of the relationship of the drawing in the bytes: a marker takes its place in the XML, and the bytes get the identifier back where the marker is.
    private byte[]? RewriteDiagram(MemoryStream? translated, OpcPart part, PartKind kind, out string? drawing, out int offset)
    {
        drawing = null;
        offset = 0;
        try
        {
            XDocument document = Load(translated is null ? part.OpenRead() : new MemoryStream(translated.ToArray()), part);

            string text = document.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
            string dropped = KeptPageLinks.Drop(text);
            bool isChanged = !string.Equals(text, dropped, StringComparison.Ordinal);
            if (isChanged)
            {
                document = Load(new MemoryStream(Encoding.UTF8.GetBytes(dropped)), part);
                DropsPageLink = true;
            }

            XAttribute? attribute = kind != PartKind.DiagramData ? null : document.Descendants().FirstOrDefault(static element => string.Equals(element.Name.LocalName, "dataModelExt", StringComparison.Ordinal))?.Attribute("relId");
            if (attribute is not { Value.Length: > 0 })
            {
                return isChanged ? Save(document) : null;
            }

            string id = attribute.Value;
            string marker = Marker;
            while (dropped.Contains(marker, StringComparison.Ordinal))
            {
                marker += "0";
            }

            attribute.Value = marker;
            byte[] bytes = Save(document);
            byte[] place = Encoding.UTF8.GetBytes(marker);
            offset = bytes.AsSpan().IndexOf(place);
            drawing = id;
            return [.. bytes.AsSpan(0, offset), .. Encoding.UTF8.GetBytes(id), .. bytes.AsSpan(offset + place.Length)];
        }
        catch (XmlException)
        {
            // A damaged data part names no drawing.
            return null;
        }
    }

    private XDocument Load(Stream content, OpcPart part)
    {
        using (content)
        using (XmlReader reader = SafeXml.CreateReader(content, SafeXmlReaderOptions.Default, _package!.Scope, part.Name.Value))
        {
            return XDocument.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }
    }

    private static byte[] Save(XDocument document)
    {
        using var output = new MemoryStream();
        using (XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default))
        {
            document.Save(writer);
        }

        return output.ToArray();
    }

    private Relationship Carried(Relationship relationship)
    {
        return Transitional(_package?.ReplaceTarget is { } replace ? replace(relationship) : relationship);
    }

    private static Relationship Transitional(Relationship relationship)
    {
        return relationship with { Type = StrictNameTranslator.TranslateRelationshipType(relationship.Type) };
    }

    private PartKind KindOf(PartName name)
    {
        return _package!.Content.Parts is { } parts && parts.TryGetPart(name, out DispatchedPart? part) ? part.Kind : PartKind.Unknown;
    }

    private static bool IsPage(PartKind kind)
    {
        return kind is PartKind.Presentation or PartKind.Slide or PartKind.SlideLayout or PartKind.SlideMaster or PartKind.NotesSlide or PartKind.NotesMaster or PartKind.HandoutMaster;
    }

    // The relationships of the part that was read, as far as kept content names them.
    private sealed class ImportedRelationships : IBlipReadHost
    {
        private readonly Dictionary<string, (Relationship Relationship, ImageReference? Image)> _items = new(StringComparer.Ordinal);

        public void Add(Relationship relationship, ImageReference? image)
        {
            _items.Add(relationship.Id, (relationship, image));
        }

        public Relationship? GetRelationship(string id)
        {
            return _items.TryGetValue(id, out (Relationship Relationship, ImageReference? Image) item) ? item.Relationship : null;
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            image = _items.TryGetValue(relationship.Id, out (Relationship Relationship, ImageReference? Image) item) ? item.Image ?? default : default;
            return !image.IsDefault;
        }
    }
}
