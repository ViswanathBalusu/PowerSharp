// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Vml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>
/// Maps <c>p:controls</c>, the control parts (<c>ax:ocx</c>, [MS-OFFMACRO]) and their binary parts to <see cref="Slide.Controls"/> and back (spec 15 section 5.3, SR-MED-040 to SR-MED-042).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The element stays in the preserved content of the page, as an element without a mapper does, and the controls are read from it once the page is complete. A control whose part is missing
/// or invalid is reported with PS1506 and has no class. A binary part is not read before <see cref="ActiveXControl.BinaryData"/> is.
/// </para>
/// <para>
/// <b>Writing.</b> Controls that did not change are written with the bytes of the file, as are their parts. A changed name, picture or frame is patched into every branch of the element of the control,
/// and changed properties into the control part. The binary parts are never written from the model.
/// </para>
/// </remarks>
internal sealed class ActiveXControlMapping
{
    /// <summary>The most properties of one control that can be edited (<c>MaxActiveXProperties</c> of spec 15 section 8).</summary>
    internal const int MaxProperties = global::PowerSharp.Media.MediaLimits.MaxActiveXProperties;

    // The members of a font that its summary lists; a font has eight.
    private const int MaxFontMembers = 32;

    private const string P = PptxNames.PresentationMl;
    private const string Ax = "http://schemas.microsoft.com/office/2006/activeX";

    /// <summary>The namespaces of the control parts, which the mapping reads.</summary>
    internal static readonly string[] Namespaces = [Ax];
    private const string ControlName = "control";
    private const string PropertyName = "ocxPr";
    private const string ValueName = "value";

    private static readonly XmlReaderSettings s_settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false, CloseInput = true };

    private readonly IBlipReadHost? _blips;
    private readonly ObjectReadBindings? _bindings;
    private readonly Dictionary<ActiveXControl, ReadControl> _read = new(ReferenceEqualityComparer.Instance);
    private PreservedPayload? _payload;

    // The slide that was read; only its collection says which controls were removed.
    private SlideBase? _page;
    private OpcPart? _pagePart;

    /// <summary>Initializes the mapping of one part.</summary>
    /// <param name="blips">What resolves the relationships of the part.</param>
    /// <param name="bindings">The parts of the package, or <see langword="null"/> to read no controls.</param>
    public ActiveXControlMapping(IBlipReadHost? blips, ObjectReadBindings? bindings)
    {
        _blips = blips;
        _bindings = bindings;
    }

    // ---- reading ----

    /// <summary>Reads the controls of a slide from its preserved content.</summary>
    /// <param name="context">The context of the read.</param>
    /// <param name="page">The page, complete.</param>
    /// <param name="partName">The part of the page.</param>
    public void Read(PptxReadContext context, SlideBase page, string partName)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(page);
        if (_blips is null || _bindings is null || page is not Slide slide || !page.HasPreserved)
        {
            return;
        }

        _payload = page.Preserved.FirstOrDefault(static payload => payload is { Kind: PreservedKind.Element, LocalName: PptxNames.Controls, Text: not null });
        if (_payload is null)
        {
            return;
        }

        _page = page;
        _pagePart = _bindings.GetPart(PartName.Parse(partName));
        XElement element = GraphicDataXml.Load(_payload, mapRelationship: null);
        var images = new KeptImageReadHost(_blips);
        using (PptxPartReader reader = GraphicDataXml.Open(context, _payload, partName, new DiagnosticLocation(PartName: partName)))
        {
            PreviewPicture.ForEachChild(reader, name =>
            {
                if (name != ControlName)
                {
                    return false;
                }

                (ActiveXControl control, ReadControl state) = ReadElement(context, reader, images, element);
                slide.Controls.Add(control);
                _read.Add(control, state);
                return true;
            });
        }

        images.RecordFor(page);
    }

    private (ActiveXControl Control, ReadControl State) ReadElement(PptxReadContext context, PptxPartReader reader, KeptImageReadHost images, XElement controls)
    {
        string? writtenName = reader.GetAttribute("name");
        string? relationshipId = reader.GetAttribute("id", PptxNames.Relationships);
        PartName? target = relationshipId is null ? null : _blips!.GetRelationship(relationshipId)?.ResolvedTarget;
        ControlPart? part = target is { } partName && _bindings!.GetPart(partName) is { } found ? ReadPart(context, found) : null;
        if (part is null)
        {
            reader.Report(DiagnosticDescriptors.ActiveXControlPartMissingOrInvalid, default, relationshipId);
        }

        PreviewPicture? picture = null;
        PreviewPicture.ForEachChild(reader, child =>
        {
            if (child != "pic" || picture is not null)
            {
                return false;
            }

            picture = PreviewPicture.Read(context, reader, images);
            return true;
        });
        string name = writtenName is null ? string.Empty : OoxmlValues.DecodeXstring(writtenName).Value ?? string.Empty;
        DeclaredTransform? transform = picture?.Transform;

        // The reader is in one branch of the element; the VML shape is named in whichever has a spid.
        string? shapeId = controls.Descendants(XName.Get(ControlName, P))
            .Where(element => element.Attribute(XName.Get("id", PptxNames.Relationships))?.Value == relationshipId)
            .Select(static element => element.Attribute("spid")?.Value)
            .FirstOrDefault(static id => id is { Length: > 0 });
        var frame = new ShapeFrame(
            transform?.Offset?.X ?? default,
            transform?.Offset?.Y ?? default,
            transform?.Extent?.Width ?? default,
            transform?.Extent?.Height ?? default,
            transform?.Rotation ?? default,
            transform?.FlipHorizontal ?? false,
            transform?.FlipVertical ?? false);
        if (picture?.Transform?.Offset is null && shapeId is not null && FindVmlFrame(context.Scope, shapeId) is { } shape)
        {
            frame = new ShapeFrame(shape.X, shape.Y, shape.Width, shape.Height, default, false, false);
        }

        var control = new ActiveXControl(name, part?.ClassId ?? Guid.Empty, part?.Persistence ?? ActiveXPersistence.Unknown, frame, part?.Properties, part?.Binary, id => _bindings!.Presentation.Blobs.Get(id).OpenRead()) { Fallback = picture?.Fill };
        return (control, new ReadControl(writtenName, relationshipId, target, name, frame, picture?.Fill, picture?.Details, control.WrittenProperties, shapeId));
    }

    private ControlPart? ReadPart(PptxReadContext context, OpcPart part)
    {
        try
        {
            using PptxPartReader reader = context.OpenStream(part.OpenRead(), part.Name.Value, ownsStream: true);
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "ocx" || reader.NamespaceURI != Ax || !Guid.TryParse(reader.GetAttribute("classid", Ax), out Guid classId))
            {
                return null;
            }

            ActiveXPersistence persistence = reader.GetAttribute("persistence", Ax) switch
            {
                "persistPropertyBag" => ActiveXPersistence.PropertyBag,
                "persistStream" => ActiveXPersistence.Stream,
                "persistStreamInit" => ActiveXPersistence.StreamInit,
                "persistStorage" => ActiveXPersistence.Storage,
                _ => ActiveXPersistence.Unknown,
            };
            Func<BlobId>? binary = reader.GetAttribute("id", PptxNames.Relationships) is { } id && part.Relationships.GetById(id)?.ResolvedTarget is { } target ? _bindings!.GetBlob(target) : null;
            return new ControlPart(classId, persistence, ReadProperties(reader, part), binary);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static List<ActiveXProperty> ReadProperties(PptxPartReader reader, OpcPart part)
    {
        var properties = new List<ActiveXProperty>();
        if (reader.IsEmptyElement)
        {
            return properties;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (reader.LocalName == PropertyName && reader.NamespaceURI == Ax && reader.GetAttribute("name", Ax) is { } name)
            {
                if (properties.Count == MaxProperties)
                {
                    // Over the limit, the properties that are listed cannot be edited, and the part stays as it is.
                    return properties.ConvertAll(static property => property with { IsReadOnly = true });
                }

                string? value = reader.GetAttribute(ValueName, Ax);
                bool isReadOnly = value is null || !reader.IsEmptyElement;
                (ActiveXPropertyKind kind, string? summary) = isReadOnly ? ReadContent(reader, part) : default;
                properties.Add(new ActiveXProperty(name, value, isReadOnly) { Kind = kind, Summary = summary });
                if (isReadOnly && !reader.IsEmptyElement)
                {
                    continue;
                }
            }

            _ = reader.ReadRawElement(out _);
        }

        return properties;
    }

    // The font or the picture of a property, whose element the reader is on.
    private static (ActiveXPropertyKind Kind, string? Summary) ReadContent(PptxPartReader reader, OpcPart part)
    {
        (ActiveXPropertyKind Kind, string? Summary) content = default;
        if (reader.IsEmptyElement)
        {
            return content;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (reader.NamespaceURI == Ax && reader.LocalName == "picture" && content.Kind == ActiveXPropertyKind.Text)
            {
                string? id = reader.GetAttribute("id", PptxNames.Relationships);
                content = (ActiveXPropertyKind.Picture, id is null ? null : part.Relationships.GetById(id)?.ResolvedTarget?.Value);
            }
            else if (reader.NamespaceURI == Ax && reader.LocalName == "font" && content.Kind == ActiveXPropertyKind.Text)
            {
                content = (ActiveXPropertyKind.Font, ReadFont(reader));
                if (!reader.IsEmptyElement)
                {
                    continue;
                }
            }

            _ = reader.ReadRawElement(out _);
        }

        return content;
    }

    private static string? ReadFont(PptxPartReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return null;
        }

        List<string> members = [];
        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (reader.NamespaceURI == Ax && reader.LocalName == PropertyName && members.Count < MaxFontMembers && reader.GetAttribute(ValueName, Ax) is { } value)
            {
                members.Add(reader.GetAttribute("name", Ax) + "=" + value);
            }

            _ = reader.ReadRawElement(out _);
        }

        return string.Join(';', members);
    }

    // ---- writing ----

    /// <summary>Plans what changed in the controls of a page, before the root of its part is written.</summary>
    /// <param name="session">The session of the write.</param>
    /// <param name="page">The page.</param>
    /// <param name="images">What creates the image relationships of the part.</param>
    /// <param name="parts">The parts of the save, or <see langword="null"/> when only the page is written.</param>
    public void Plan(PageWriteSession session, SlideBase page, IBlipWriteHost images, ClonedParts? parts)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(images);
        if (_payload is null || page is not Slide { ControlsOrNull: { } controls })
        {
            return;
        }

        XElement? element = null;
        var shapes = new List<(string Id, ShapeFrame? Frame)>();
        foreach (ActiveXControl control in controls)
        {
            if (!_read.TryGetValue(control, out ReadControl? read))
            {
                continue;
            }

            if (control.Name != read.Name || control.Frame != read.Frame || !Equals(control.Fallback, read.Fallback))
            {
                element ??= GraphicDataXml.Load(_payload, mapRelationship: null);
                Patch(element, control, read, session, page, images);
            }

            if (control.Frame != read.Frame && read.VmlShapeId is { } moved)
            {
                shapes.Add((moved, control.Frame));
            }

            if (parts is not null && read.Part is { } part && !control.WrittenProperties.SequenceEqual(read.Properties) && _bindings?.GetPart(part) is { } source)
            {
                _ = parts.SetContent(part, WriteProperties(source, read.Properties, control.WrittenProperties));
            }
        }

        if (ReferenceEquals(page, _page))
        {
            foreach ((ActiveXControl control, ReadControl read) in _read)
            {
                if (controls.Contains(control))
                {
                    continue;
                }

                element ??= GraphicDataXml.Load(_payload, mapRelationship: null);
                Delete(element, read);
                if (read.VmlShapeId is { } removed)
                {
                    shapes.Add((removed, null));
                }
            }
        }

        if (parts is not null)
        {
            ActiveXControl[] added = [.. controls.Where(control => !_read.ContainsKey(control))];
            if (added.Length > 0)
            {
                element ??= GraphicDataXml.Load(_payload, mapRelationship: null);
                element.Add(ActiveXControlWriter.CreateElements(session, page, added, images, parts));
            }

            EditVmlShapes(session.Writer.Scope, shapes, parts);
        }

        if (element is not null)
        {
            session.Emitter.Replace(_payload, _payload.WithText(element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting), []));
        }
    }

    /// <summary>Gets whether the controls of a page are written into an element that was read, so that new ones go there too.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when the page keeps such an element.</returns>
    public bool HasElement(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _payload is not null && page.HasPreserved && page.Preserved.Any(static payload => payload is { Kind: PreservedKind.Element, LocalName: PptxNames.Controls });
    }

    // The whole block of a control goes, so that no branch keeps it.
    private static void Delete(XElement controls, ReadControl read)
    {
        var id = XName.Get("id", PptxNames.Relationships);
        foreach (XElement element in controls.Descendants(XName.Get(ControlName, P)).Where(element => element.Attribute(id)?.Value == read.RelationshipId && element.Attribute("name")?.Value == read.WrittenName).ToArray())
        {
            XElement target = element.Parent is { Name.NamespaceName: ActiveXControlWriter.Mce, Parent: { } block } ? block : element;
            if (target.Parent is not null)
            {
                target.Remove();
            }
        }
    }

    private void EditVmlShapes(OperationScope scope, List<(string Id, ShapeFrame? Frame)> shapes, ClonedParts parts)
    {
        if (shapes.Count == 0 || _pagePart is null)
        {
            return;
        }

        foreach ((PartName name, byte[] content) in OleVmlForm.ReadDrawings(_pagePart, _bindings!.GetPart))
        {
            var drawing = new VmlDrawingPart(scope, name.Value, parts.GetWritten(name) ?? content);
            foreach ((string shapeId, ShapeFrame? frame) in shapes)
            {
                _ = frame is { } moved
                    ? drawing.TrySetFrame(shapeId, new Rect2D(new Point2D(moved.X, moved.Y), new Size2D(moved.Width, moved.Height)))
                    : drawing.TryRemoveShape(shapeId);
            }

            if (drawing.IsChanged)
            {
                _ = parts.SetContent(name, drawing.ToArray());
            }
        }
    }
    private static void Patch(XElement controls, ActiveXControl control, ReadControl read, PageWriteSession session, SlideBase page, IBlipWriteHost images)
    {
        var id = XName.Get("id", PptxNames.Relationships);
        foreach (XElement element in controls.Descendants(XName.Get(ControlName, P)).Where(element => element.Attribute(id)?.Value == read.RelationshipId && element.Attribute("name")?.Value == read.WrittenName).ToArray())
        {
            if (control.Name != read.Name)
            {
                element.SetAttributeValue("name", OoxmlValues.EncodeXstring(control.Name));
            }

            // The branch for VML consumers has no picture of its own.
            if (OleObjectReader.IsVmlBranch(element) || (control.Frame == read.Frame && Equals(control.Fallback, read.Fallback)))
            {
                continue;
            }

            if (control.Fallback is null && read.Fallback is not null)
            {
                element.Element(XName.Get("pic", P))?.Remove();
                continue;
            }

            bool isNew = element.Element(XName.Get("pic", P)) is null;
            if (isNew && control.Fallback is null)
            {
                continue;
            }

            XElement picture = PreviewPicture.GetOrAdd(element);
            if (isNew || control.Frame != read.Frame)
            {
                ShapeFrame frame = control.Frame;
                PreviewPicture.SetTransform(picture, new DeclaredTransform(frame.Offset, frame.Extent, frame.Rotation, frame.FlipHorizontal, frame.FlipVertical));
            }

            if (control.Fallback is { } fill && !Equals(fill, read.Fallback))
            {
                PreviewPicture.SetFill(picture, session.Writer, fill, KeptImageWriteHost.For(images, page), read.Details);
            }
        }
    }

    // The part with the changed property bag. The elements of properties that stayed are kept, with everything in them.
    private static byte[] WriteProperties(OpcPart part, IReadOnlyList<ActiveXProperty> before, IReadOnlyList<ActiveXProperty> now)
    {
        XDocument document;
        using (var reader = XmlReader.Create(part.OpenRead(), s_settings))
        {
            document = XDocument.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }

        XNamespace ax = Ax;
        XElement[] elements = [.. document.Root!.Elements(ax + PropertyName).Where(element => element.Attribute(ax + "name") is not null)];
        int next = 0;
        for (int i = 0; i < before.Count; i++)
        {
            if (next < now.Count && now[next].Name == before[i].Name)
            {
                if (now[next].Value != before[i].Value)
                {
                    elements[i].SetAttributeValue(ax + ValueName, now[next].Value);
                }

                next++;
            }
            else
            {
                elements[i].Remove();
            }
        }

        document.Root.Add(now.Skip(next).Select(property => new XElement(ax + PropertyName, new XAttribute(ax + "name", property.Name), new XAttribute(ax + ValueName, property.Value ?? string.Empty))));
        using var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CheckCharacters = false }))
        {
            document.Save(writer);
        }

        return output.ToArray();
    }

    private sealed record ControlPart(Guid ClassId, ActiveXPersistence Persistence, List<ActiveXProperty> Properties, Func<BlobId>? Binary);

    private sealed record ReadControl(
        string? WrittenName,
        string? RelationshipId,
        PartName? Part,
        string Name,
        ShapeFrame Frame,
        PictureFill? Fallback,
        FillReadDetails? Details,
        IReadOnlyList<ActiveXProperty> Properties,
        string? VmlShapeId);

    private Rect2D? FindVmlFrame(OperationScope scope, string shapeId)
    {
        if (_pagePart is null)
        {
            return null;
        }

        foreach ((PartName name, byte[] content) in OleVmlForm.ReadDrawings(_pagePart, _bindings!.GetPart))
        {
            if (new VmlDrawingPart(scope, name.Value, content).TryGetFrame(shapeId, out Rect2D frame))
            {
                return frame;
            }
        }

        return null;
    }
}
