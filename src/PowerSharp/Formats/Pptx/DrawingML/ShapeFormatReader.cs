// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Xml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// Reads the formatting content of <c>p:spPr</c> (<c>CT_ShapeProperties</c>, ECMA-376 Part 1 section 20.1.2.2.35) into the <see cref="ShapeFormat"/> of auto shapes, connectors and pictures, and <c>p:grpSpPr</c>
/// (<c>CT_GroupShapeProperties</c>, section 19.3.1.23) into the <see cref="GroupFormat"/> of groups (spec 10 sections 3.3 and 5, IR-FMT-003, FR-FMT-003, FR-FMT-004, SR-FMT-110, SR-FMT-111). It is the content reader of
/// <see cref="GeometryMapping"/> and the reader of <c>grpSpPr</c> of the shape-tree seams; <see cref="Register"/> puts both in place. <see cref="ShapeFormatWriter"/> is its counterpart.
/// </summary>
/// <remarks>
/// <para>
/// <b>Members.</b> The first fill, the first <c>a:ln</c>, the first of <c>a:effectLst</c> and <c>a:effectDag</c>, the first <c>a:scene3d</c>, the first <c>a:sp3d</c> and the first <c>a:extLst</c> are read, in whatever order the
/// file has them, through the readers of each element. An absent child leaves its member <see langword="null"/>; an empty <c>a:effectLst</c> is <see cref="EffectList.Empty"/> and an <c>a:ln</c> with <c>a:noFill</c> a line
/// with <see cref="Fill.None"/>. What the records cannot hold goes to <see cref="ShapeFormatReadDetails"/> on the formatting.
/// </para>
/// <para>
/// <b>Preserved content.</b> The extensions (the hidden formatting of <c>a14</c> among them, which <see cref="ShapeFormat.Hidden"/> shows), the children that the schema does not have and repeated children are kept on the formatting,
/// at anchors that count the children that this reader took; of a <c>p:grpSpPr</c> also <c>a:xfrm</c> counts. In <c>p:spPr</c>, an unknown child in front of the geometry and of every child that this reader takes is declined, so that
/// <see cref="GeometryMapping"/> keeps it at its place around the transform and the geometry.
/// </para>
/// <para>
/// <b>Markup compatibility inside a child.</b> Content in an ignored namespace that stands inside a child this reader takes is kept on the formatting and written back in <c>p:spPr</c> beside that child; an
/// <c>mc:AlternateContent</c> block inside such a child is read as the branch that was selected, and the block is not kept, because the records hold the content of the branch and the writer would write it twice.
/// </para>
/// <para>
/// <b>Images.</b> A picture fill, also one in a fill overlay, resolves its images through the <see cref="IBlipReadHost"/> of the part. Without one, the relationships lead nowhere (PS1003) and the identifiers are kept as read.
/// </para>
/// <para>One reader serves the part that its blip host belongs to, on one thread.</para>
/// </remarks>
internal sealed class ShapeFormatReader
{
    private const string A = PptxNames.DrawingMl;
    private const string BwMode = "bwMode";
    private const string SpPr = "spPr";
    private const string GrpSpPr = "grpSpPr";

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly object s_owner = new();

    private static readonly Func<string, string, bool> s_isKnownAttribute = static (namespaceUri, name) => namespaceUri.Length == 0 && string.Equals(name, BwMode, StringComparison.Ordinal);

    private readonly IBlipReadHost _blipHost;

    /// <summary>Initializes the reader of the formatting of the shapes of one part.</summary>
    /// <param name="blipHost">The relationships of the part, for the images of picture fills, or <see langword="null"/> when the caller has none.</param>
    public ShapeFormatReader(IBlipReadHost? blipHost = null)
    {
        _blipHost = blipHost ?? NoImagesHost.Instance;
    }

    /// <summary>
    /// Registers the readers of <c>p:spPr</c> for <c>p:sp</c>, <c>p:cxnSp</c> and <c>p:pic</c>, the transform and geometry through <see cref="GeometryMapping"/> and the formatting through this reader, and the reader of
    /// the <c>p:grpSpPr</c> of groups.
    /// </summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    /// <param name="transforms">The table that receives the transforms of shapes and groups.</param>
    /// <param name="geometries">The table that receives the geometry.</param>
    /// <param name="reportMissingTransform"><see langword="true"/> to report PS0903 for a shape that has no <c>a:xfrm</c> and is not a placeholder (SR-SHP-042).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A reader is registered for one of the elements already.</exception>
    public void Register(ShapeTreeSeams seams, ShapeTransformTable transforms, ShapeGeometryTable geometries, bool reportMissingTransform = true)
    {
        ArgumentNullException.ThrowIfNull(seams);
        GeometryMapping.Register(seams, transforms, geometries, CreateChildReader(geometries), reportMissingTransform);
        _ = seams.RegisterChild(ShapeElementKind.GrpSp, GrpSpPr, CreateGroupReader(transforms));
    }

    /// <summary>Creates the content reader of <c>p:spPr</c> for <see cref="GeometryMapping.Register"/>.</summary>
    /// <param name="geometries">The table that the geometry reader fills, which tells whether the geometry was read already.</param>
    /// <returns>The reader.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="geometries"/> is <see langword="null"/>.</exception>
    public ShapePropertiesChildReader CreateChildReader(ShapeGeometryTable geometries)
    {
        ArgumentNullException.ThrowIfNull(geometries);
        return (services, reader, shape) => ReadChild(services, reader, shape, geometries);
    }

    /// <summary>Creates the reader of the <c>p:grpSpPr</c> of a group for <see cref="ShapeTreeSeams.RegisterChild"/>: <c>bwMode</c>, the transform and the formatting.</summary>
    /// <param name="transforms">The table that receives the transform of the group.</param>
    /// <returns>The reader, which takes the element of every group and declines any other shape.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="transforms"/> is <see langword="null"/>.</exception>
    public ShapeChildReader CreateGroupReader(ShapeTransformTable transforms)
    {
        ArgumentNullException.ThrowIfNull(transforms);
        return (services, reader, shape) => shape is GroupShape group && new GroupWalk(this, services, group, transforms).Read(reader);
    }

    private bool ReadChild(ShapeReadServices services, PptxPartReader reader, Shape shape, ShapeGeometryTable geometries)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(shape);
        if (!GeometryMapping.Allows(shape))
        {
            return false;
        }

        ShapeFormatReadDetails details = GetFormat(shape, create: false)?.ReadDetails ?? ShapeFormatReadDetails.Empty;
        ShapeFormatParts part = Classify(reader);
        bool known = part != ShapeFormatParts.None && !details.Has(part);

        // In front of the geometry and of everything this reader takes, the geometry mapping knows the place of an unknown child better.
        if (!known && details.Parts == ShapeFormatParts.None && !(geometries.TryGetEntry(shape, out ShapeGeometryTable.Entry? geometry) && geometry.ReadGeometry is not null))
        {
            return false;
        }

        ShapeFormat format = GetFormat(shape, create: true)!;
        int index = details.Count;
        if (!known)
        {
            KeepUnknown(services, reader, shape, format, index);
            return true;
        }

        int before = format.Preserved.Count;
        using (services.Recorder.Enter(format, _ => index))
        {
            details = part switch
            {
                ShapeFormatParts.Fill => details with { Fill = ReadFill(services, reader, shape, fill => format.Fill = fill) },
                ShapeFormatParts.Line => details with { Line = ReadLine(services, reader, format) },
                ShapeFormatParts.Effects => details with { Effects = ReadEffects(services, reader, effects => format.Effects = effects) },
                ShapeFormatParts.Scene3D => details with { Scene3D = ReadScene(services, reader, scene => format.Scene3D = scene) },
                ShapeFormatParts.Shape3D => details with { Shape3D = ReadShape3D(services, reader, format) },
                _ => details with { Extensions = ExtensionListHandler.Default.Read(services.Context, reader, services.Recorder, A, SpPr, format) },
            };
        }

        DropNestedBlocks(format, before);
        format.SetReadDetails(details with { Parts = details.Parts | part });
        return true;
    }

    // The formatting of a shape with p:spPr; null when it was not created yet and create is false.
    private static ShapeFormat? GetFormat(Shape shape, bool create)
    {
        return shape switch
        {
            AutoShape autoShape => create ? autoShape.Format : autoShape.FormatOrNull,
            Connector connector => create ? connector.Format : connector.FormatOrNull,
            PictureFrame picture => create ? picture.Format : picture.FormatOrNull,
            _ => throw new InvalidOperationException("The formatting of " + shape.DiagnosticName + " is not that of p:spPr."),
        };
    }

    private static ShapeFormatParts Classify(PptxPartReader reader)
    {
        if (FillReader.IsFillChoice(reader))
        {
            return ShapeFormatParts.Fill;
        }

        if (LineReader.IsLine(reader))
        {
            return ShapeFormatParts.Line;
        }

        if (EffectListReader.IsEffectList(reader) || EffectDagMapping.IsEffectDag(reader))
        {
            return ShapeFormatParts.Effects;
        }

        if (ThreeDReader.IsScene3D(reader))
        {
            return ShapeFormatParts.Scene3D;
        }

        if (ThreeDReader.IsShape3D(reader))
        {
            return ShapeFormatParts.Shape3D;
        }

        return string.Equals(reader.LocalName, PptxNames.ExtLst, StringComparison.Ordinal) && string.Equals(reader.NamespaceURI, A, StringComparison.Ordinal)
            ? ShapeFormatParts.Extensions
            : ShapeFormatParts.None;
    }

    private FillReadDetails ReadFill(ShapeReadServices services, PptxPartReader reader, Shape shape, Action<Fill?> set)
    {
        FillReadResult read = FillReader.Read(services.Context, reader, _blipHost);
        set(read.Fill);
        if (read.Details.Blip is { } blip)
        {
            // The images that only the preserved content of a:blip refers to are used by the shape (FR-IMG-047).
            foreach ((ImageReference image, string relationshipId) in blip.ListPreservedImages())
            {
                _blipHost.RecordPreservedImage(image, shape, relationshipId);
            }
        }

        return read.Details;
    }

    private static LineReadDetails ReadLine(ShapeReadServices services, PptxPartReader reader, ShapeFormat format)
    {
        (LineProperties line, LineReadDetails details) = LineReader.Read(services.Context, reader);
        format.Line = line;
        return details;
    }

    private EffectListReadDetails? ReadEffects(ShapeReadServices services, PptxPartReader reader, Action<EffectProperties> set)
    {
        if (EffectDagMapping.IsEffectDag(reader))
        {
            set(EffectDagMapping.Read(services.Context, reader, _blipHost));
            return null;
        }

        (EffectList list, EffectListReadDetails details) = EffectListReader.Read(services.Context, reader, _blipHost);
        set(list);
        return details;
    }

    private static ThreeDReadDetails ReadScene(ShapeReadServices services, PptxPartReader reader, Action<Scene3D> set)
    {
        (Scene3D scene, ThreeDReadDetails details) = ThreeDReader.ReadScene(services.Context, reader);
        set(scene);
        return details;
    }

    private static ThreeDReadDetails ReadShape3D(ShapeReadServices services, PptxPartReader reader, ShapeFormat format)
    {
        (Shape3D shape3D, ThreeDReadDetails details) = ThreeDReader.ReadShape(services.Context, reader);
        format.Shape3D = shape3D;
        return details;
    }

    // Keeps the child of p:spPr that the reader is on as it is. The frame of the recorder targets the shape, so the child is kept there, with the binding to its mc:AlternateContent block if it has one, and then
    // moved to the formatting; a frame for the formatting would keep the ignored attributes of the child a second time.
    private static void KeepUnknown(ShapeReadServices services, PptxPartReader reader, Shape shape, ShapeFormat format, int index)
    {
        int before = shape.Preserved.Count;
        services.Unhandled(new PptxUnhandledChild(PartKind.Unknown, PptxNames.PresentationMl, SpPr, reader.NamespaceURI, reader.LocalName, 0, 0), reader);
        while (shape.Preserved.Count > before)
        {
            PreservedPayload payload = shape.Preserved[before];
            shape.Preserved.RemoveAt(before);
            format.Preserved.Add(payload.Kind == PreservedKind.Element ? payload.WithAnchor(PreservedAnchor.BeforeChild(index)) : payload);
        }
    }

    // Takes off the mc:AlternateContent blocks that stood inside a child that was read: the records hold the content of the selected branch.
    private static void DropNestedBlocks(ModelNode node, int before)
    {
        for (int i = node.Preserved.Count - 1; i >= before; i--)
        {
            if (node.Preserved[i].Kind == PreservedKind.AlternateContent)
            {
                node.Preserved.RemoveAt(i);
            }
        }
    }

    // The blip host of a read that has no part: no relationship leads anywhere.
    private sealed class NoImagesHost : IBlipReadHost
    {
        public static NoImagesHost Instance { get; } = new();

        public Relationship? GetRelationship(string id)
        {
            return null;
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            image = default;
            return false;
        }
    }

    // The read of one p:grpSpPr.
    private sealed class GroupWalk
    {
        private readonly ShapeFormatReader _owner;
        private readonly ShapeReadServices _services;
        private readonly GroupShape _group;
        private readonly GroupFormat _format;
        private readonly ShapeTransformTable _transforms;
        private readonly ShapeChildTracker _tracker = new();
        private ShapeFormatReadDetails _details = ShapeFormatReadDetails.Empty;

        public GroupWalk(ShapeFormatReader owner, ShapeReadServices services, GroupShape group, ShapeTransformTable transforms)
        {
            ArgumentNullException.ThrowIfNull(services);
            _owner = owner;
            _services = services;
            _group = group;
            _format = group.Format;
            _transforms = transforms;
        }

        public bool Read(PptxPartReader reader)
        {
            ArgumentNullException.ThrowIfNull(reader);
            _ = reader.MoveToElement();
            if (reader.NodeType != XmlNodeType.Element)
            {
                throw new ArgumentException("The reader must be on the start tag of p:grpSpPr.", nameof(reader));
            }

            // The formatting is not bound to an mc:AlternateContent block: a block holds the group, not the formatting.
            using (_services.Recorder.Enter(_format, _tracker.KnownBefore))
            {
                if (reader.GetAttribute(BwMode) is { } token)
                {
                    _group.SetBlackWhiteModeFromToken(token);
                }

                _ = _services.Recorder.RecordUnknownAttributes(s_isKnownAttribute);
                _ = s_noRows.ReadChildren(_services.Context, reader, PartKind.Unknown, s_owner, OnChild);
            }

            _format.SetReadDetails(_details);
            return true;
        }

        private void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            bool isTransform = string.Equals(child.LocalName, "xfrm", StringComparison.Ordinal) && string.Equals(child.Namespace, A, StringComparison.Ordinal);
            ShapeFormatParts part = isTransform ? ShapeFormatParts.Transform : Classify(reader);

            // A group has neither a line nor a shape 3D; one that a file has is kept as any other unknown child.
            if (part is ShapeFormatParts.None or ShapeFormatParts.Line or ShapeFormatParts.Shape3D || _details.Has(part))
            {
                _services.Unhandled(in child, reader);
                _tracker.Add(known: false);
                return;
            }

            int before = _format.Preserved.Count;
            switch (part)
            {
                case ShapeFormatParts.Transform:
                    ReadTransform(reader);
                    break;
                case ShapeFormatParts.Fill:
                    _details = _details with { Fill = _owner.ReadFill(_services, reader, _group, fill => _format.Fill = fill) };
                    break;
                case ShapeFormatParts.Effects:
                    _details = _details with { Effects = _owner.ReadEffects(_services, reader, effects => _format.Effects = effects) };
                    break;
                case ShapeFormatParts.Scene3D:
                    _details = _details with { Scene3D = ReadScene(_services, reader, scene => _format.Scene3D = scene) };
                    break;
                default:
                    _details = _details with { Extensions = ExtensionListHandler.Default.Read(_services.Context, reader, _services.Recorder, PptxNames.PresentationMl, GrpSpPr, _format) };
                    break;
            }

            DropNestedBlocks(_format, before);
            _details = _details with { Parts = _details.Parts | part };
            _tracker.Add(known: true);
        }

        // The table finds the payloads of a transform on the shape, so they move from the formatting, which the recorder gives them to, to the group.
        private void ReadTransform(PptxPartReader reader)
        {
            GroupTransformRead read = TransformReader.ReadGroupTransform(_services.Context, reader, _services.Recorder);
            foreach (PreservedPayload payload in read.Preserved.IsDefault ? ImmutableArray<PreservedPayload>.Empty : read.Preserved)
            {
                if (_format.Preserved.Remove(payload))
                {
                    _group.Preserved.Add(payload);
                }
            }

            _transforms.SetRead(_group, read);
        }
    }
}
