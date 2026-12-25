// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>The values of an embedded or linked object as they were read.</summary>
/// <param name="ProgId">The programmatic identifier.</param>
/// <param name="ObjectName">The name.</param>
/// <param name="DisplayAsIcon">Whether it shows as an icon.</param>
/// <param name="FollowColorScheme">How it follows the color scheme.</param>
/// <param name="ImageSize">The size of its image.</param>
/// <param name="Preview">The preview.</param>
/// <param name="PreviewTitle">The title of the preview.</param>
internal sealed record OleReadState(string? ProgId, string? ObjectName, bool DisplayAsIcon, OleColorScheme FollowColorScheme, Size2D? ImageSize, PictureFill? Preview, string? PreviewTitle);

/// <summary>
/// Reads the Office 2010 form of <c>p:oleObj</c> (ECMA-376 Part 1 section 19.3.2.4, spec 15 section 5.2, SR-MED-020 to SR-MED-024) to <see cref="OleObjectFrame"/>, and writes what it read.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The object is the first <c>p:oleObj</c> of the branch that markup compatibility selects. The embedded part is found by its relationship and is neither read nor opened: its identity and
/// its kind come from its bytes when they are asked for. A linked target is kept as written. An object without a usable relationship stays an <see cref="UnknownGraphicFrame"/>.
/// </para>
/// <para>
/// <b>Writing.</b> The element is written as it was read (<see cref="KeptGraphicData{TState}"/>); changed values are patched into the <c>p:oleObj</c> of every branch, and the preview of the picture form
/// follows the frame. An object that was not read is written by <see cref="OleObjectWriter"/>, and so is another source of one that was.
/// </para>
/// </remarks>
internal sealed class OleObjectReader
{
    private const string P = PptxNames.PresentationMl;
    private const string OleObjName = "oleObj";
    private const string EmbedName = "embed";
    private const string ShowAsIconName = "showAsIcon";
    private const string FollowColorSchemeName = "followColorScheme";

    private readonly IBlipReadHost? _blips;
    private readonly ObjectReadBindings? _bindings;
    private readonly KeptGraphicData<Kept> _kept;
    private readonly ShapeTransformTable? _transforms;
    private readonly Dictionary<Shape, string> _written = new(ReferenceEqualityComparer.Instance);
    private IBlipWriteHost? _images;
    private bool _isCanonical;
    private string? _pageName;

    /// <summary>Initializes the reader of one part.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the part.</param>
    /// <param name="transforms">The transforms of the part.</param>
    /// <param name="blips">What resolves the relationships of the part.</param>
    /// <param name="bindings">The parts of the package, or <see langword="null"/> to keep every object as it is in the file.</param>
    public OleObjectReader(NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms, IBlipReadHost? blips, ObjectReadBindings? bindings)
    {
        _kept = new KeptGraphicData<Kept>(nonVisual, transforms);
        _transforms = transforms;
        _blips = blips;
        _bindings = bindings;
    }

    /// <summary>Registers the reader.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (_bindings is not null && _blips is not null)
        {
            _ = seams.GraphicData.Register(GraphicDataKind.Ole, Read);
        }
    }

    /// <summary>Registers the writer of the objects that were read.</summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    /// <param name="images">What creates the image relationships of the part.</param>
    /// <param name="isCanonical">Whether the output is hashed, so that the frame, which the preview repeats, is not repeated in it.</param>
    public void RegisterWriter(ShapeTreeWriteSeams seams, IBlipWriteHost images, bool isCanonical)
    {
        ArgumentNullException.ThrowIfNull(seams);
        ArgumentNullException.ThrowIfNull(images);
        _images = images;
        _isCanonical = isCanonical;
        ShapeChildWriter? data = seams.GraphicData;
        seams.GraphicData = data is null ? Write : (services, shape) => data(services, shape) || Write(services, shape);
    }

    /// <summary>Completes the objects of a page after its part was read.</summary>
    public void CompleteFrames()
    {
        _kept.CompleteFrames();
    }

    /// <summary>Plans what was kept for the objects of a tree.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="tree">The shape tree.</param>
    public void Plan(PreservedXmlEmitter emitter, ShapeTree tree)
    {
        _kept.Plan(emitter, tree);
    }

    /// <summary>Moves the VML shapes of the objects of a page whose frame changed (<see cref="OleVmlForm"/>). A clone names the shape of its original, which stays.</summary>
    /// <param name="scope">The operation.</param>
    /// <param name="tree">The shape tree.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <param name="isClone">Tells whether a shape is a clone of one that was read.</param>
    public void PlanVmlForms(OperationScope scope, ShapeTree tree, ClonedParts parts, Func<Shape, bool> isClone)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(isClone);
        if (_pageName is null || _transforms is null || !PartName.TryParse(_pageName, out PartName name, out _) || _bindings?.GetPart(name) is not { } page)
        {
            return;
        }

        var moved = new List<(OleObjectFrame Frame, string ShapeId)>();
        foreach (Shape shape in tree.Descendants())
        {
            if (shape is OleObjectFrame { DeclaredTransform: { } transform } frame
                && !isClone(shape)
                && _kept.TryGet(shape, out PreservedPayload? payload, out _)
                && payload.Text!.Contains("spid=", StringComparison.Ordinal)
                && _transforms.TryGetEntry(shape, out ShapeTransformTable.Entry? entry)
                && entry.ReadTransform != transform
                && OleVmlForm.GetShapeId(GraphicDataXml.Load(payload, mapRelationship: null)) is { } id)
            {
                moved.Add((frame, id));
            }
        }

        new OleVmlForm(page, _bindings.GetPart).MoveShapes(scope, moved, parts);
    }

    /// <summary>Copies what was kept for an object.</summary>
    /// <param name="from">The object that was read.</param>
    /// <param name="to">The same object, or its clone.</param>
    /// <param name="target">The reader that gets the entry.</param>
    public void CopyPreservation(Shape from, Shape to, OleObjectReader target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _kept.Copy(from, to, target._kept);
    }

    /// <summary>Gets the graphic data that was kept for an object.</summary>
    /// <param name="frame">The object.</param>
    /// <returns>The element, or <see langword="null"/> for an object that was not read here.</returns>
    public PreservedPayload? GetKept(Shape frame)
    {
        return _kept.TryGet(frame, out PreservedPayload? payload, out _) ? payload : null;
    }

    /// <summary>Gets the relationship that the object was read with.</summary>
    /// <param name="frame">The object.</param>
    /// <returns>The identifier, or <see langword="null"/> for an object that was not read here.</returns>
    public string? GetRelationshipId(Shape frame)
    {
        return _kept.TryGet(frame, out _, out Kept? kept) ? kept.RelationshipId : null;
    }

    /// <summary>Sets the relationship of an object whose source is written anew.</summary>
    /// <param name="frame">The object.</param>
    /// <param name="relationshipId">The identifier in the part that is written.</param>
    public void SetWrittenPart(OleObjectFrame frame, string relationshipId)
    {
        _written[frame] = relationshipId;
    }

    /// <summary>Gets what the first bytes of an embedded part say it is.</summary>
    /// <param name="content">The part.</param>
    /// <returns>The kind.</returns>
    internal static OleDataKind DetectKind(Stream content)
    {
        ArgumentNullException.ThrowIfNull(content);
        Span<byte> start = stackalloc byte[8];
        ReadOnlySpan<byte> read = start[..content.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)];
        return read.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]) ? OleDataKind.CompoundFile
            : read.StartsWith("PK\u0003\u0004"u8) ? OleDataKind.OoxmlPackage
            : OleDataKind.Unknown;
    }

    // ---- reading ----

    private GraphicFrame? Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri)
    {
        _pageName ??= reader.PartName;
        var images = new KeptImageReadHost(_blips!);
        GraphicFrame frame = _kept.Read(services, reader, staging, uri, (context, content) => ReadObject(context, content, images));
        images.RecordFor(frame);
        return frame;
    }

    private (GraphicFrame Frame, Kept State)? ReadObject(PptxReadContext context, PptxPartReader reader, KeptImageReadHost images)
    {
        (GraphicFrame, Kept)? result = null;
        PreviewPicture.ForEachChild(reader, name =>
        {
            if (name != OleObjName || result is not null)
            {
                return false;
            }

            result = ReadElement(context, reader, images);
            return true;
        });
        return result;
    }

    private (GraphicFrame Frame, Kept State)? ReadElement(PptxReadContext context, PptxPartReader reader, KeptImageReadHost images)
    {
        var values = new PptxValueReader(context, reader);
        string? relationshipId = reader.GetAttribute("id", PptxNames.Relationships);
        string? progId = Decode(reader.GetAttribute("progId"));
        string? name = Decode(reader.GetAttribute("name"));
        bool isIcon = values.TryReadBoolean(ShowAsIconName, out bool icon) && icon;
        Size2D? size = values.TryReadCoordinate("imgW", CoordinateType.PositiveCoordinate32, out Length width) && values.TryReadCoordinate("imgH", CoordinateType.PositiveCoordinate32, out Length height)
            ? new Size2D(width, height)
            : null;
        bool hasVml = reader.GetAttribute("spid") is { Length: > 0 };
        OleColorScheme colors = OleColorScheme.None;
        bool isLink = false;
        bool updates = false;
        PreviewPicture? preview = null;
        PreviewPicture.ForEachChild(reader, child =>
        {
            switch (child)
            {
                case EmbedName:
                    colors = reader.GetAttribute(FollowColorSchemeName) switch
                    {
                        "full" => OleColorScheme.Full,
                        "textAndBackground" => OleColorScheme.TextAndBackground,
                        _ => OleColorScheme.None,
                    };
                    return false;
                case "link":
                    isLink = true;
                    updates = values.TryReadBoolean("updateAutomatic", out bool automatic) && automatic;
                    return false;
                case "pic" when preview is null:
                    preview = PreviewPicture.Read(context, reader, images);
                    return true;
                default:
                    return false;
            }
        });
        if (GetSource(relationshipId, isLink, updates, progId, name) is not { } source)
        {
            return null;
        }

        if (preview?.Fill is null && !hasVml)
        {
            reader.Report(DiagnosticDescriptors.OLEPreviewMissing);
        }

        var frame = new OleObjectFrame(source)
        {
            ProgId = progId,
            ObjectName = name,
            DisplayAsIcon = isIcon,
            FollowColorScheme = colors,
            ImageSize = size,
            Preview = preview?.Fill,
            PreviewTitle = preview?.Title,
        };
        return (frame, new Kept(Capture(frame), preview?.Details, relationshipId));
    }

    private OleObjectSource? GetSource(string? relationshipId, bool isLink, bool updates, string? progId, string? objectName)
    {
        if (relationshipId is null || _blips!.GetRelationship(relationshipId) is not { } relationship)
        {
            return null;
        }

        if (relationship.TargetMode == TargetMode.External)
        {
            return Uri.TryCreate(relationship.Target, UriKind.RelativeOrAbsolute, out Uri? target) ? new LinkedOle(target, updates) : null;
        }

        if (isLink || relationship.ResolvedTarget is not { } name || _bindings!.GetBlob(name) is not { } getBlob || _bindings.GetPart(name) is not { } part)
        {
            return null;
        }

        return new EmbeddedOle(new OleEmbeddedData(getBlob, () =>
        {
            using Stream content = part.OpenRead();
            return DetectKind(content);
        })
        {
            ContentType = part.ContentType,
            ProgId = progId,
            ObjectName = objectName,
            Home = _bindings.Presentation,
            Part = part,
            Extension = Path.GetExtension(name.Value).TrimStart('.') is { Length: > 0 } extension ? extension : null,
        });
    }

    private static string? Decode(string? text)
    {
        return text is null ? null : OoxmlValues.DecodeXstring(text).Value;
    }

    // ---- writing ----

    private static OleReadState Capture(OleObjectFrame frame)
    {
        return new OleReadState(frame.ProgId, frame.ObjectName, frame.DisplayAsIcon, frame.FollowColorScheme, frame.ImageSize, frame.Preview, frame.PreviewTitle);
    }

    private bool Write(ShapeWriteServices services, Shape shape)
    {
        if (shape is not OleObjectFrame frame)
        {
            return false;
        }

        OleReadState values = Capture(frame);
        if (!_kept.TryGet(shape, out PreservedPayload? payload, out Kept? kept))
        {
            WriteNew(services, frame, values);
            return true;
        }

        DeclaredTransform? transform = _isCanonical ? null : frame.DeclaredTransform;
        bool isMoved = transform is not null && services.State.Transforms is { } transforms && transforms.TryGetEntry(shape, out ShapeTransformTable.Entry? entry) && entry.ReadTransform != transform;
        if (values == kept.Values && !isMoved && !frame.IsSourceReplaced)
        {
            return services.Emitter.WritePayload(services.Writer.Writer, payload);
        }

        XElement data = GraphicDataXml.Load(services, payload);
        foreach (XElement element in data.Descendants(XName.Get(OleObjName, P)).ToArray())
        {
            if (frame.IsSourceReplaced)
            {
                OleObjectWriter.SetSource(element, frame.Source, GetWrittenId(frame));
            }

            Patch(services, element, frame, values, frame.IsSourceReplaced ? kept with { Values = kept.Values with { FollowColorScheme = OleColorScheme.None } } : kept);
            if (isMoved && element.Element(XName.Get("pic", P)) is { } picture)
            {
                PreviewPicture.SetTransform(picture, transform!);
            }
        }

        GraphicDataXml.Write(services, data);
        return true;
    }

    private void WriteNew(ShapeWriteServices services, OleObjectFrame frame, OleReadState values)
    {
        XElement data = OleObjectWriter.Create();
        XElement element = data.Elements().Single();
        OleObjectWriter.SetSource(element, frame.Source, GetWrittenId(frame));
        Patch(services, element, frame, values, new Kept(new OleReadState(null, null, false, OleColorScheme.None, null, null, null), null, null));

        // The schema requires the picture, also when there is nothing to show.
        if (values.Preview is null)
        {
            XElement picture = PreviewPicture.GetOrAdd(element);
            GraphicDataXml.SetPictureFill(services.Writer, picture.Element(XName.Get("blipFill", P))!, fill: null, _images!, details: null);
            PreviewPicture.SetTitle(picture, values.PreviewTitle);
            if (!_isCanonical && frame.DeclaredTransform is { } transform)
            {
                PreviewPicture.SetTransform(picture, transform);
            }
        }

        GraphicDataXml.Write(services, data);
    }

    // Without a save, for a hash, data is named by its content and a link by its target.
    private string GetWrittenId(OleObjectFrame frame)
    {
        return _written.GetValueOrDefault(frame)
            ?? (frame.Source is EmbeddedOle { Data: { } data } ? data.Data.ToString() : _images!.CarryRelationship(OleObjectWriter.LinkTo((LinkedOle)frame.Source)) ?? string.Empty);
    }

    private void Patch(ShapeWriteServices services, XElement element, OleObjectFrame frame, OleReadState values, Kept kept)
    {
        OleReadState before = kept.Values;
        if (before.ProgId != values.ProgId)
        {
            element.SetAttributeValue("progId", Encode(values.ProgId));
        }

        if (before.ObjectName != values.ObjectName)
        {
            element.SetAttributeValue("name", Encode(values.ObjectName));
        }

        if (before.DisplayAsIcon != values.DisplayAsIcon)
        {
            element.SetAttributeValue(ShowAsIconName, values.DisplayAsIcon ? "1" : null);
        }

        if (before.ImageSize != values.ImageSize)
        {
            element.SetAttributeValue("imgW", values.ImageSize?.Width.Emu.ToString(CultureInfo.InvariantCulture));
            element.SetAttributeValue("imgH", values.ImageSize?.Height.Emu.ToString(CultureInfo.InvariantCulture));
        }

        if (before.FollowColorScheme != values.FollowColorScheme)
        {
            element.Element(XName.Get(EmbedName, P))?.SetAttributeValue(FollowColorSchemeName, values.FollowColorScheme switch
            {
                OleColorScheme.Full => "full",
                OleColorScheme.TextAndBackground => "textAndBackground",
                _ => null,
            });
        }

        // The branch for VML consumers shows the picture of the drawing part and has none of its own.
        if (IsVmlBranch(element) || (Equals(before.Preview, values.Preview) && before.PreviewTitle == values.PreviewTitle))
        {
            return;
        }

        if (values.Preview is null)
        {
            element.Element(XName.Get("pic", P))?.Remove();
            return;
        }

        bool isNew = element.Element(XName.Get("pic", P)) is null;
        XElement picture = PreviewPicture.GetOrAdd(element);
        if (isNew && !_isCanonical && frame.DeclaredTransform is { } transform)
        {
            PreviewPicture.SetTransform(picture, transform);
        }

        if (isNew || !Equals(before.Preview, values.Preview))
        {
            PreviewPicture.SetFill(picture, services.Writer, values.Preview, KeptImageWriteHost.For(_images!, frame), kept.Details);
        }

        PreviewPicture.SetTitle(picture, values.PreviewTitle);
    }

    /// <summary>Returns whether an element is in a choice of <c>mc:AlternateContent</c> that has a fallback, which is the one with the picture.</summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> for the form with a VML shape.</returns>
    internal static bool IsVmlBranch(XElement element)
    {
        XNamespace mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        return element.Parent is { } branch && branch.Name == mc + "Choice" && branch.Parent?.Element(mc + "Fallback") is not null;
    }

    private static string? Encode(string? text)
    {
        return text is null ? null : OoxmlValues.EncodeXstring(text);
    }

    private sealed record Kept(OleReadState Values, FillReadDetails? Details, string? RelationshipId);
}
