// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Timing;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// Reads the private tag <c>___PowerSharp_OOXML</c> of a slide, which <see cref="DowngradedOoxmlTagWriter"/> describes, and puts the elements in it in the place of what the binary format made
/// of them (T22.23.02, FR-PPT-370).
/// </summary>
/// <remarks>
/// <para>
/// The tag counts while the slide has the hash that is in front of the package. A slide that a program has changed since is reported with PS2211 and read from its records alone, and so is one
/// whose package cannot be read (PS2212). <see cref="PptLoadOptions.UseRoundTripRecords"/> switches the tag off with the other records that newer programs keep beside the binary content.
/// </para>
/// <para>
/// A shape takes the place of the binary shape with its ID. One that the binary format has nothing for goes where the package says that it was. What leads to other slides and to custom shows
/// is taken from the binary shape where that has it, because it names them by their identifiers; the package has the positions of the slides at the time of the save. Tags and the place in the
/// layout come from the binary shape too.
/// </para>
/// </remarks>
internal sealed class DowngradedOoxmlTagReader
{
    private const int HashLength = 32;
    private const string PresentationMl = PptxNames.PresentationMl;
    private const string SlidePartPrefix = "/ppt/slides/slide";
    private const string PartSuffix = ".xml";
    private static readonly XNamespace s_presentation = PresentationMl;
    private static readonly XNamespace s_compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private readonly PptLoadContext _context;
    private readonly RoundTripPayloads _payloads;
    private readonly long _offset;
    private readonly List<(Shape Shape, DowngradedShapePlace? Place)> _shapes = [];
    private readonly Dictionary<Shape, Shape> _replaced = new(ReferenceEqualityComparer.Instance);
    private RoundTripPackage? _package;
    private PartGraphNode? _slidePart;

    private DowngradedOoxmlTagReader(PptLoadContext context, RoundTripPayloads payloads, long offset)
    {
        _context = context;
        _payloads = payloads;
        _offset = offset;
    }

    /// <summary>Opens the tag of a slide and reads its shapes, which are in no tree yet.</summary>
    /// <param name="context">The load.</param>
    /// <param name="reader">The reader of the slide.</param>
    /// <param name="container">The <c>SlideContainer</c>.</param>
    /// <returns>The tag, or <see langword="null"/> when the slide has none that counts.</returns>
    /// <exception cref="ResourceLimitExceededException">The package exceeds a limit.</exception>
    internal static DowngradedOoxmlTagReader? Open(PptLoadContext context, RecordReader reader, in RecordEntry container)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        if (context.RoundTrip is not { } payloads || FindData(reader, container) is not { } data)
        {
            return null;
        }

        byte[] content = reader.Body(data).ToArray();
        byte[] slide = reader.Tail(container.Offset).Slice(0, RecordHeader.Size + container.BodyLength).ToArray();
        if (content.Length <= HashLength || DowngradedOoxmlTagWriter.ComputeHash(slide) is not { } hash || !hash.AsSpan().SequenceEqual(content.AsSpan(0, HashLength)))
        {
            DocumentReports.Report(context.Reporter, DiagnosticDescriptors.RoundTripRecordOrMetroBlobChecksum, data.Offset, DowngradedOoxmlTagWriter.TagName);
            return null;
        }

        var tag = new DowngradedOoxmlTagReader(context, payloads, data.Offset);
        return payloads.Read(data.Offset, DowngradedOoxmlTagWriter.TagName, () => tag.Read(content.AsMemory(HashLength)));
    }

    /// <summary>Puts the shapes of the tag in the place of the binary ones.</summary>
    /// <param name="slide">The slide, whose drawing has been read.</param>
    internal void RestoreShapes(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ShapeTree tree = slide.Shapes;
        foreach ((Shape shape, DowngradedShapePlace? place) in _shapes)
        {
            uint id = place?.ShapeId ?? shape.Id;
            if (tree.FindById(id) is { ParentCollection: { } shapes } binary)
            {
                Replace(slide, shapes, binary, shape);
            }
            else if (place is { } known)
            {
                ShapeCollection target = known.GroupId != 0 && tree.FindById(known.GroupId) is GroupShape group ? group.Shapes : tree.Shapes;
                Attach(tree, shape, id, [], () => target.Insert(Math.Min(known.Index, target.Count), shape));
            }
        }
    }

    /// <summary>Reads the transition, the timing and the comments of the slide, when it lost one of them.</summary>
    /// <param name="slide">The slide, with the shapes of <see cref="RestoreShapes"/>.</param>
    /// <returns><see langword="true"/> when the slide has them now; otherwise its records say what it has.</returns>
    /// <exception cref="ResourceLimitExceededException">The package exceeds a limit.</exception>
    internal bool RestoreSlide(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (_slidePart is not { } part)
        {
            return false;
        }

        bool isRead = _payloads.Read(_offset, DowngradedOoxmlTagWriter.TagName, () =>
        {
            ReadAnimation(slide, part);
            ReadAuthors(part);
            ReadComments(slide, part);
            return this;
        }) is not null;
        if (!isRead)
        {
            Clear(slide);
        }

        return isRead;
    }

    /// <summary>Gives the shapes of the drawing by their identifiers, with the restored ones in the place of those that they replaced.</summary>
    /// <param name="shapes">The shapes as the drawing was read.</param>
    /// <returns>The shapes that are on the slide.</returns>
    internal IReadOnlyDictionary<uint, Shape>? Follow(IReadOnlyDictionary<uint, Shape>? shapes)
    {
        return shapes?.ToDictionary(static pair => pair.Key, pair => _replaced.GetValueOrDefault(pair.Value, pair.Value));
    }

    /// <summary>Gives the shapes with animation settings, with the restored ones in the place of those that they replaced.</summary>
    /// <param name="shapes">The shapes as the drawing was read.</param>
    /// <returns>The shapes that are on the slide.</returns>
    internal IReadOnlyList<AnimatedShape> Follow(IReadOnlyList<AnimatedShape> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        return [.. shapes.Select(item => _replaced.TryGetValue(item.Shape, out Shape? shape) ? item with { Shape = shape } : item)];
    }

    private static RecordEntry? FindData(RecordReader reader, in RecordEntry container)
    {
        foreach (RecordEntry tags in reader.Children(container))
        {
            if (tags.Header.Type != (ushort)RecordType.ProgTags || !tags.Header.IsContainer)
            {
                continue;
            }

            foreach (RecordEntry tag in reader.Children(tags))
            {
                if (tag.Header.Type != (ushort)RecordType.ProgBinaryTag || !tag.Header.IsContainer)
                {
                    continue;
                }

                bool isNamed = false;
                foreach (RecordEntry child in reader.Children(tag))
                {
                    if (child.Header.Type == (ushort)RecordType.CString)
                    {
                        isNamed = CStringAtom.Read(reader, child, out _) == DowngradedOoxmlTagWriter.TagName;
                    }
                    else if (isNamed && child.Header.Type == (ushort)RecordType.BinaryTagDataBlob)
                    {
                        return child;
                    }
                }
            }
        }

        return null;
    }

    // ---- the package --------------------------------------------------------------------------------------------------------------------------------------------------------

    private DowngradedOoxmlTagReader? Read(ReadOnlyMemory<byte> content)
    {
        _package = _payloads.Open(content, FindSlide);
        foreach (PartGraphEdge edge in _package.PackageEdges)
        {
            bool isSlide = edge.Relationship.Type == DowngradedOoxmlTagWriter.SlideRelationship;
            if (!isSlide && edge.Relationship.Type != DowngradedOoxmlTagWriter.ShapeRelationship)
            {
                continue;
            }

            if (edge.Target is not { } part)
            {
                return null;
            }

            if (isSlide)
            {
                _slidePart = part;
            }
            else
            {
                if (ReadShape(part) is not { } shape)
                {
                    return null;
                }

                _shapes.Add((shape, DowngradedShapePlace.TryParse(edge.Relationship.Id)));
            }
        }

        // The writer makes no empty package: the repair of a damaged one can leave nothing.
        return _shapes.Count > 0 || _slidePart is not null ? this : null;
    }

    private Slide? FindSlide(PartName part)
    {
        SlideCollection slides = _context.Presentation.Slides;
        string name = part.Value;
        return name.StartsWith(SlidePartPrefix, StringComparison.Ordinal)
            && name.EndsWith(PartSuffix, StringComparison.Ordinal)
            && int.TryParse(name.AsSpan(SlidePartPrefix.Length, name.Length - SlidePartPrefix.Length - PartSuffix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && number > 0
            && number <= slides.Count
                ? slides[number - 1]
                : null;
    }

    private Shape? ReadShape(PartGraphNode part)
    {
        if (_package!.ReadXml(part) is not { } element)
        {
            return null;
        }

        using MemoryStream page = WritePage(element);
        Shape? shape = null;
        _package.ReadPart(part, (options, shapes) =>
        {
            var layout = new SlideLayout(_context.Presentation);
            using PptxPartReader reader = _payloads.Context.OpenStream(page, part.Name.Value);
            _ = CommonSlideDataMapper.Read(_payloads.Context, reader, layout, PageSchema.Layout, static _ => { }, options);
            shapes.Complete(layout);
            if (layout.Shapes.Shapes.Count > 0)
            {
                shape = layout.Shapes.Shapes[0];
                MetroBlobReader.ReadLateParts(layout.Shapes.Shapes);
                _ = layout.Shapes.Shapes.Remove(shape);
            }
        });
        return shape;
    }

    // The readers of shapes read pages, so the element goes into the shape tree of one. The namespaces and the list of those that a reader may ignore go to its root. The tags of a shape are in
    // the binary shape, and the parts that hold them in a PPTX file are not read here.
    private static MemoryStream WritePage(XElement element)
    {
        XElement[] tags = [.. element.Descendants(s_presentation + "custDataLst")];
        foreach (XElement list in tags)
        {
            list.Remove();
        }

        XAttribute? ignorable = element.Attribute(s_compatibility + "Ignorable");
        var page = new XElement(
            s_presentation + "sldLayout",
            element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration),
            ignorable,
            new XElement(
                s_presentation + "cSld",
                new XElement(
                    s_presentation + "spTree",
                    new XElement(
                        s_presentation + "nvGrpSpPr",
                        new XElement(s_presentation + "cNvPr", new XAttribute("id", "1"), new XAttribute("name", string.Empty)),
                        new XElement(s_presentation + "cNvGrpSpPr"),
                        new XElement(s_presentation + "nvPr")),
                    new XElement(s_presentation + "grpSpPr"),
                    element)));
        page.Descendants().Attributes(s_compatibility + "Ignorable").Remove();
        var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { CloseOutput = false, CheckCharacters = false }))
        {
            page.Save(writer);
        }

        output.Position = 0;
        return output;
    }

    // ---- shapes -------------------------------------------------------------------------------------------------------------------------------------------------------------

    private void Replace(Slide slide, ShapeCollection shapes, Shape binary, Shape shape)
    {
        var before = new Dictionary<uint, Shape>();
        foreach (Shape item in ShapeCollection.ListSubtrees([binary]))
        {
            _ = before.TryAdd(item.Id, item);
        }

        shape.Placeholder = ChoosePlaceholder(slide, shape, binary);
        Attach(slide.Shapes, shape, binary.Id, before, () => _ = shapes.ReplaceAt(shapes.IndexOf(binary), shape));
        _replaced[binary] = shape;
        foreach (Shape item in ShapeCollection.ListSubtrees([shape]))
        {
            if (before.TryGetValue(item.Id, out Shape? old))
            {
                _replaced[old] = item;
                TakeOver(old, item);
            }
        }
    }

    // The identifiers of the shapes that go are taken in the tree already, so the shapes that come have them without asking. A connector that is glued to one stays so.
    private static void Attach(ShapeTree tree, Shape shape, uint id, Dictionary<uint, Shape> before, Action attach)
    {
        shape.SetIdFromFile(id);
        bool isDeferred = tree.IsIdAssignmentDeferred;
        tree.IsIdAssignmentDeferred = true;
        try
        {
            attach();
        }
        finally
        {
            tree.IsIdAssignmentDeferred = isDeferred;
        }

        foreach (Shape item in ShapeCollection.ListSubtrees([shape]))
        {
            if (before.ContainsKey(item.Id))
            {
                item.IssueId(item.Id, tree, null);
            }
            else if (!tree.TryAdoptReadId(item))
            {
                tree.AssignNewId(item);
            }
        }
    }

    // Without the layouts of the presentation that was saved, those of the file can have other indexes.
    private Placeholder? ChoosePlaceholder(Slide slide, Shape shape, Shape binary)
    {
        return shape.Placeholder is { } own && slide.Layout is { } layout
            && (_context.IsRoundTripLayout(layout)
                || layout.Shapes.Descendants().Any(item => item.Placeholder is { } role && role.Type == own.Type && role.EffectiveIndex == own.EffectiveIndex))
                ? own
                : binary.Placeholder ?? shape.Placeholder;
    }

    private static void TakeOver(Shape binary, Shape shape)
    {
        if (binary.ClickAction is { TargetSlide: not null } or { TargetCustomShow: not null })
        {
            shape.ClickAction = binary.ClickAction;
        }

        if (binary.HoverAction is { TargetSlide: not null } or { TargetCustomShow: not null })
        {
            shape.HoverAction = binary.HoverAction;
        }

        if (binary.ExistingCustomData is { } data)
        {
            foreach (Tag tag in data.Tags)
            {
                _ = shape.CustomData.Tags.AddLoaded(tag.Name, tag.Value, null);
            }
        }
    }

    // ---- the slide ----------------------------------------------------------------------------------------------------------------------------------------------------------

    // The readers of a page keep the markup of what they read, which leads to parts of the package. The slide gets copies, which are written from the model.
    private void ReadAnimation(Slide slide, PartGraphNode part)
    {
        _package!.ReadPart(part, (options, readers) =>
        {
            using Stream content = part.Part.OpenRead();
            using PptxPartReader reader = _payloads.Context.OpenStream(content, part.Name.Value);
            _ = CommonSlideDataMapper.Read(_payloads.Context, reader, slide, PageSchema.Slide, static _ => { }, options);
        });
        PageAnimationMapper.CopyTransition(slide, slide);
        if (_context.LegacyAnimation == LegacyAnimationMode.Ignore)
        {
            ClearTiming(slide);
        }
        else
        {
            PageAnimationMapper.CopyTiming(slide, slide);
        }
    }

    private void Clear(Slide slide)
    {
        var empty = new Slide(_context.Presentation);
        PageAnimationMapper.CopyTransition(empty, slide);
        PageAnimationMapper.CopyTiming(empty, slide);
        slide.CommentsOrNull?.DetachAll();
    }

    private void ClearTiming(Slide slide)
    {
        PageAnimationMapper.CopyTiming(new Slide(_context.Presentation), slide);
    }

    // Each slide with a loss has all authors. Those that the records of other slides named have no identifiers yet.
    private void ReadAuthors(PartGraphNode part)
    {
        CommentAuthorCollection authors = _context.Presentation.CommentAuthors;
        foreach (XElement list in ReadLists(part, static type => type.EndsWith("/commentAuthors", StringComparison.Ordinal) || type.EndsWith("/authors", StringComparison.Ordinal)))
        {
            bool isLegacy = list.Name.Namespace == s_presentation;
            foreach (XElement element in list.Elements().Where(static element => element.Name.LocalName is "cmAuthor" or "author"))
            {
                string? id = element.Attribute("id")?.Value;
                uint? legacyId = isLegacy && uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out uint number) ? number : null;
                Guid? modernId = !isLegacy && Guid.TryParse(id, out Guid guid) ? guid : null;
                if ((legacyId is null && modernId is null)
                    || (legacyId is { } legacy && authors.FindByLegacyId(legacy) is not null)
                    || (modernId is { } modern && authors.FindByModernId(modern) is not null))
                {
                    continue;
                }

                string name = element.Attribute("name")?.Value ?? string.Empty;
                string initials = element.Attribute("initials")?.Value ?? string.Empty;
                XElement presence = element.Descendants().FirstOrDefault(static child => child.Name.LocalName == "presenceInfo") ?? element;
                CommentAuthor? author = authors.FindByNameAndInitials(name, initials);
                if (author is null || !authors.TryTakeIds(author, legacyId, modernId))
                {
                    author = authors.AddLoaded(
                        name,
                        initials,
                        legacyId is { } free && !authors.IsLegacyIdUsed(free) ? legacyId : null,
                        modernId is { } unused && !authors.IsModernIdUsed(unused) ? modernId : null,
                        null,
                        null,
                        authors.Count);
                }

                author.UserId ??= presence.Attribute("userId")?.Value;
                author.ProviderId ??= presence.Attribute("providerId")?.Value;
                if (isLegacy && int.TryParse(element.Attribute("clrIdx")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int color))
                {
                    author.SetColorIndex(color);
                }
            }
        }
    }

    private void ReadComments(Slide slide, PartGraphNode part)
    {
        foreach (PartGraphEdge edge in part.Outgoing)
        {
            if (edge.Target is not { } comments || !edge.Relationship.Type.EndsWith("/comments", StringComparison.Ordinal) || _package!.ReadXml(comments) is not { } root)
            {
                continue;
            }

            using PptxPartReader reader = _payloads.Context.OpenPart(comments.Part);
            var recorder = new PreservedXmlRecorder(reader, new SourcePartNode(comments.Name), _payloads.Context.Scope);
            _ = root.Name.Namespace == s_presentation
                ? LegacyCommentsMapper.Read(_payloads.Context, reader, slide, recorder)
                : ModernCommentsMapper.Read(_payloads.Context, reader, slide, recorder);
            while (reader.Read())
            {
                // The recorder receives what follows the content that the mapper read.
            }

            recorder.Complete();
        }
    }

    private IEnumerable<XElement> ReadLists(PartGraphNode part, Func<string, bool> isWanted)
    {
        foreach (PartGraphEdge edge in part.Outgoing)
        {
            if (edge.Target is { } target && isWanted(edge.Relationship.Type) && _package!.ReadXml(target) is { } root)
            {
                yield return root;
            }
        }
    }
}

/// <summary>Where a shape of the private tag was, which is the ID of the relationship that leads to it: <c>shape</c><i>ID</i><c>_</c><i>ID of the group, or 0</i><c>_</c><i>index</i>.</summary>
/// <param name="ShapeId">The ID of the shape.</param>
/// <param name="GroupId">The ID of the group that it is in, or 0 when it is in none.</param>
/// <param name="Index">Its place among the shapes there, from 0.</param>
internal readonly record struct DowngradedShapePlace(uint ShapeId, uint GroupId, int Index)
{
    private const string Prefix = "shape";

    /// <summary>Gets the place of a shape.</summary>
    /// <param name="shape">The shape, which is on a page.</param>
    /// <returns>The place.</returns>
    internal static DowngradedShapePlace Of(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return new DowngradedShapePlace(shape.Id, shape.ParentGroup?.Id ?? 0, shape.ParentCollection!.IndexOf(shape));
    }

    /// <summary>Reads the ID of a relationship.</summary>
    /// <param name="id">The ID.</param>
    /// <returns>The place, or <see langword="null"/> when the ID says none.</returns>
    internal static DowngradedShapePlace? TryParse(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        string[] parts = id.StartsWith(Prefix, StringComparison.Ordinal) ? id[Prefix.Length..].Split('_') : [];
        return parts.Length == 3
            && uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint shape)
            && uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint group)
            && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                ? new DowngradedShapePlace(shape, group, index)
                : null;
    }

    /// <summary>Gives the ID of the relationship.</summary>
    /// <returns>The ID.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Prefix}{ShapeId}_{GroupId}_{Index}");
    }
}
