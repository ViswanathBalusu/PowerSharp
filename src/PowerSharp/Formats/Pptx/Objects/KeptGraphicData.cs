// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>What the readers of embedded objects, controls and zooms need from the load beside the relationships of the part.</summary>
/// <param name="Presentation">The presentation that is loaded; its slides and sections exist before its pages are read.</param>
/// <param name="GetBlob">Gives what reads a binary part into the blob store, or <see langword="null"/> when the package has no such part. Nothing is read before that is called.</param>
/// <param name="GetPart">Gives a part, or <see langword="null"/> when the package has no such part.</param>
internal sealed record ObjectReadBindings(Presentation Presentation, Func<PartName, Func<BlobId>?> GetBlob, Func<PartName, OpcPart?> GetPart)
{
    /// <summary>
    /// Gets what makes the asset of a media part while the page is read, for a package that is not the file of the presentation and is gone later; <see langword="null"/> when
    /// <see cref="MediaAssetCollection.GetByPart"/> finds the part at the first use of the media.
    /// </summary>
    public Func<PartName, MediaAsset?>? GetMedia { get; init; }
}

/// <summary>
/// Keeps the <c>a:graphicData</c> of graphic frames that are read into a class of their own as it is in the file, beside the values that were read from it (spec 15 section 5): a frame whose values did not
/// change is written with the bytes of the file, and one that changed with the changes patched into them, so what the model does not hold is never lost.
/// </summary>
/// <typeparam name="TState">The values as they were read.</typeparam>
internal sealed class KeptGraphicData<TState>
    where TState : class
{
    private readonly Dictionary<Shape, (PreservedPayload Payload, TState State)> _kept = new(ReferenceEqualityComparer.Instance);
    private readonly List<(UnknownGraphicFrame Staging, GraphicFrame Frame)> _frames = [];
    private readonly NonVisualPropertiesReader? _nonVisual;
    private readonly ShapeTransformTable? _transforms;

    /// <summary>Initializes an empty table.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the part, or <see langword="null"/>.</param>
    /// <param name="transforms">The transforms of the part, or <see langword="null"/>.</param>
    public KeptGraphicData(NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms)
    {
        _nonVisual = nonVisual;
        _transforms = transforms;
    }

    /// <summary>Reads the values of a frame from a reader over the kept element.</summary>
    /// <param name="context">The context for the values.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:graphicData</c>.</param>
    /// <returns>The frame and its values, or <see langword="null"/> for content that the model cannot hold.</returns>
    public delegate (GraphicFrame Frame, TState State)? Handler(PptxReadContext context, PptxPartReader reader);

    /// <summary>Keeps the <c>a:graphicData</c> that the reader is on and reads its values.</summary>
    /// <param name="services">The services of the shape-tree read.</param>
    /// <param name="reader">The reader of the part.</param>
    /// <param name="staging">The staging frame.</param>
    /// <param name="uri">The URI as written.</param>
    /// <param name="handler">Reads the values.</param>
    /// <returns>The frame, which is <paramref name="staging"/> with the element as its content when <paramref name="handler"/> declines.</returns>
    public GraphicFrame Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri, Handler handler)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(staging);
        ArgumentNullException.ThrowIfNull(handler);
        DiagnosticLocation location = reader.CurrentLocation();
        PreservedPayload payload;
        var scratch = new GroupShape();
        using (services.Recorder.Enter(scratch))
        {
            payload = services.Recorder.RecordElement(PreservedAnchor.BeforeChild(0));
        }

        using (PptxPartReader content = GraphicDataXml.Open(services.Context, payload, reader.PartName, location))
        {
            if (handler(services.Context, content) is { } read)
            {
                TableReader.TakeOver(staging, read.Frame, _nonVisual, _transforms);
                _frames.Add((staging, read.Frame));
                _kept.Add(read.Frame, (payload, read.State));
                return read.Frame;
            }
        }

        staging.SetContent(uri, payload);
        return staging;
    }

    /// <summary>Moves to each frame what was kept on its staging frame behind <c>a:graphic</c>. A second call does nothing.</summary>
    public void CompleteFrames()
    {
        foreach ((UnknownGraphicFrame staging, GraphicFrame frame) in _frames)
        {
            TableReader.MovePreserved(staging, frame);
        }

        _frames.Clear();
    }

    /// <summary>Copies what was kept for a frame to another one.</summary>
    /// <param name="from">The frame that was read.</param>
    /// <param name="to">The same frame, or its clone; nothing changes when <paramref name="from"/> has no entry.</param>
    /// <param name="target">The table that gets the entry.</param>
    public void Copy(Shape from, Shape to, KeptGraphicData<TState> target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_kept.TryGetValue(from, out (PreservedPayload Payload, TState State) kept))
        {
            target._kept[to] = kept;
        }
    }

    /// <summary>Keeps the graphic data of a frame, in the place of what was kept before.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="payload">The element.</param>
    /// <param name="state">The values as read.</param>
    public void Set(Shape frame, PreservedPayload payload, TState state)
    {
        _kept[frame] = (payload, state);
    }

    /// <summary>Gets what was kept for a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="payload">The element.</param>
    /// <param name="state">The values as read.</param>
    /// <returns><see langword="true"/> when the frame was read.</returns>
    public bool TryGet(Shape frame, [NotNullWhen(true)] out PreservedPayload? payload, [NotNullWhen(true)] out TState? state)
    {
        bool found = _kept.TryGetValue(frame, out (PreservedPayload Payload, TState State) kept);
        payload = found ? kept.Payload : null;
        state = found ? kept.State : null;
        return found;
    }

    /// <summary>Plans the kept elements of the frames of a tree, before the root of the part is written.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="tree">The shape tree.</param>
    public void Plan(PreservedXmlEmitter emitter, ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(tree);
        foreach (Shape shape in tree.Descendants())
        {
            if (_kept.TryGetValue(shape, out (PreservedPayload Payload, TState State) kept))
            {
                _ = emitter.Plan(kept.Payload);
            }
        }
    }
}

/// <summary>Opens, patches and writes kept elements of a page part.</summary>
internal static class GraphicDataXml
{
    private const string Wrapper = "kept";
    private const string MceUri = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private static readonly XmlReaderSettings s_settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false };

    // The children of CT_ShapeProperties in schema order; the names of one choice share a rank.
    private static readonly Dictionary<string, int> s_propertyRanks = new(StringComparer.Ordinal)
    {
        ["xfrm"] = 0,
        ["custGeom"] = 1,
        ["prstGeom"] = 1,
        ["noFill"] = 2,
        ["solidFill"] = 2,
        ["gradFill"] = 2,
        ["blipFill"] = 2,
        ["pattFill"] = 2,
        ["grpFill"] = 2,
        ["ln"] = 3,
        ["effectLst"] = 4,
        ["effectDag"] = 4,
        ["scene3d"] = 5,
        ["sp3d"] = 6,
        ["extLst"] = 7,
    };

    /// <summary>Opens the element of a payload on its own.</summary>
    /// <param name="context">The read context of the part.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="partName">The part that diagnostics name.</param>
    /// <param name="location">Where the element is in the part.</param>
    /// <returns>A reader on the start tag of the element, which the caller disposes.</returns>
    public static PptxPartReader Open(PptxReadContext context, PreservedPayload payload, string? partName, DiagnosticLocation location)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(payload);
        PptxPartReader content = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(Wrap(payload.Text!, payload, context))), partName ?? string.Empty, ownsStream: true);
        content.SetOrigin(location, 2);
        _ = content.MoveToContent();
        int depth = content.Depth;
        _ = FillReader.NextChild(content, depth);
        return content;
    }

    /// <summary>Loads the element of a payload to change it, with the names of the Transitional class.</summary>
    /// <param name="services">The services of the write, whose relationship map applies.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The element.</returns>
    public static XElement Load(ShapeWriteServices services, PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(services);
        return Load(payload, services.Current?.MapRelationship is null ? null : services.MapRelationship);
    }

    /// <summary>Loads the element of a payload to change it, with the names of the Transitional class.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="mapRelationship">Gives the relationship that is written for one that the element names, or <see langword="null"/> to keep them.</param>
    /// <returns>The element.</returns>
    public static XElement Load(PreservedPayload payload, Func<string, string?>? mapRelationship)
    {
        ArgumentNullException.ThrowIfNull(payload);
        string text = Wrap(payload.Text!, payload, context: null);
        if (mapRelationship is not null)
        {
            text = RawXmlRelationships.Rewrite(text, attribute => mapRelationship(attribute.Id));
        }

        using var reader = XmlReader.Create(new StringReader(text), s_settings);
        var wrapper = XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        XElement element = wrapper.Elements().First();
        foreach (XAttribute declaration in wrapper.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration))
        {
            if (element.Attribute(declaration.Name) is null)
            {
                element.Add(new XAttribute(declaration.Name, declaration.Value));
            }
        }

        element.Remove();
        foreach (XElement item in element.DescendantsAndSelf())
        {
            item.Name = XName.Get(item.Name.LocalName, OoxmlNamespaces.ToTransitional(item.Name.NamespaceName));
            XAttribute[] attributes = [.. item.Attributes()];
            if (attributes.Any(static attribute => IsStrict(attribute.IsNamespaceDeclaration ? attribute.Value : attribute.Name.NamespaceName)))
            {
                item.ReplaceAttributes(attributes.Select(static attribute => attribute.IsNamespaceDeclaration
                    ? new XAttribute(attribute.Name, OoxmlNamespaces.ToTransitional(attribute.Value))
                    : new XAttribute(XName.Get(attribute.Name.LocalName, OoxmlNamespaces.ToTransitional(attribute.Name.NamespaceName)), attribute.Value)));
            }
        }

        return element;
    }

    /// <summary>Writes elements with the writers of the part and gives them as nodes.</summary>
    /// <param name="part">The writer of the part.</param>
    /// <param name="register">Registers the namespaces that the elements use.</param>
    /// <param name="write">Writes the elements.</param>
    /// <returns>The elements, detached.</returns>
    public static XElement[] Render(PptxXmlWriter part, Action<NamespaceOrder> register, Action<PptxXmlWriter> write)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(register);
        ArgumentNullException.ThrowIfNull(write);
        using var output = new MemoryStream();
        var namespaces = new NamespaceOrder("p", PptxNames.PresentationMl);
        _ = namespaces.UseKnown("a");
        _ = namespaces.UseKnown("r");
        register(namespaces);
        using (var writer = new PptxXmlWriter(output, part.Scope, part.PartName))
        {
            writer.StartRoot(Wrapper, namespaces);
            write(writer);
            writer.EndElement();
            writer.Complete();
        }

        output.Position = 0;
        using var reader = XmlReader.Create(output, s_settings);
        XElement[] elements = [.. XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace).Elements()];
        foreach (XElement element in elements)
        {
            element.Remove();
        }

        return elements;
    }

    /// <summary>Replaces the picture fill of an element, whatever namespace its <c>blipFill</c> is in, and keeps the name of that element.</summary>
    /// <param name="part">The writer of the part.</param>
    /// <param name="target">The <c>blipFill</c> element, whose attributes and content are replaced.</param>
    /// <param name="fill">The fill, or <see langword="null"/> for an empty one that stretches.</param>
    /// <param name="host">The images of the part.</param>
    /// <param name="details">What the read kept beside the fill, or <see langword="null"/>.</param>
    public static void SetPictureFill(PptxXmlWriter part, XElement target, PowerSharp.Formatting.PictureFill? fill, IBlipWriteHost host, FillReadDetails? details)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (fill is null)
        {
            target.ReplaceAll(new XElement(XName.Get("blip", PptxNames.DrawingMl)), new XElement(XName.Get("stretch", PptxNames.DrawingMl), new XElement(XName.Get("fillRect", PptxNames.DrawingMl))));
            return;
        }

        XElement written = Render(
            part,
            namespaces => BlipWriter.RegisterNamespaces(namespaces, fill, details),
            writer => BlipWriter.WriteBlipFill(writer, fill, host, details, "p"))[0];
        XAttribute[] attributes = [.. target.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration), .. written.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration)];
        target.ReplaceAll(attributes, written.Nodes());
    }

    /// <summary>Replaces the child of a shape-properties element that holds one of its members.</summary>
    /// <param name="properties">The element (<c>CT_ShapeProperties</c>).</param>
    /// <param name="name">The local name of any child of the member, such as <c>ln</c>.</param>
    /// <param name="replacement">The new children, or none to remove the member.</param>
    public static void ReplaceProperty(XElement properties, string name, params XElement[] replacement)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(replacement);
        int rank = s_propertyRanks[name];
        foreach (XElement child in properties.Elements().Where(child => RankOf(child) == rank).ToArray())
        {
            child.Remove();
        }

        if (properties.Elements().FirstOrDefault(child => RankOf(child) > rank) is { } next)
        {
            next.AddBeforeSelf(replacement);
        }
        else
        {
            properties.Add(replacement);
        }
    }

    /// <summary>Writes an element where the writer is.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="element">The element.</param>
    public static void Write(ShapeWriteServices services, XElement element)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(element);
        element.WriteTo(services.Writer.Writer);
    }

    private static int RankOf(XElement child)
    {
        return child.Name.NamespaceName == PptxNames.DrawingMl && s_propertyRanks.TryGetValue(child.Name.LocalName, out int rank) ? rank : -1;
    }

    private static bool IsStrict(string namespaceUri)
    {
        return namespaceUri.Length > 0 && !string.Equals(OoxmlNamespaces.ToTransitional(namespaceUri), namespaceUri, StringComparison.Ordinal);
    }

    // The text of a payload inside an element that declares what it needs from outside. For a read, the namespaces that nobody understands are ignorable: the element is kept whole whatever they are.
    private static string Wrap(string text, PreservedPayload payload, PptxReadContext? context)
    {
        var declarations = new XElement(Wrapper);
        List<string> ignorable = [];
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            if (declaration.NamespaceUri.Length == 0 || declaration.Prefix is "xml" or "xmlns")
            {
                continue;
            }

            if (declaration.Prefix.Length == 0)
            {
                // XElement has no name for a wrapper outside the default namespace that it declares.
                declarations.Name = XName.Get(Wrapper, declaration.NamespaceUri);
            }

            declarations.SetAttributeValue(declaration.Prefix.Length == 0 ? "xmlns" : XNamespace.Xmlns + declaration.Prefix, declaration.NamespaceUri);
            if (context is not null
                && declaration.Prefix.Length > 0
                && declaration.NamespaceUri != MceUri
                && !context.Mce.Understood.IsUnderstood(OoxmlNamespaces.ToTransitional(declaration.NamespaceUri)))
            {
                ignorable.Add(declaration.Prefix);
            }
        }

        if (ignorable.Count > 0)
        {
            string prefix = payload.Namespaces.FirstOrDefault(static declaration => declaration.NamespaceUri == MceUri && declaration.Prefix.Length > 0).Prefix ?? "mcKept";
            declarations.SetAttributeValue(XNamespace.Xmlns + prefix, MceUri);
            declarations.SetAttributeValue(XName.Get("Ignorable", MceUri), string.Join(' ', ignorable));
        }

        string empty = declarations.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        int end = empty.LastIndexOf('/');
        string start = empty[..end].TrimEnd();
        return string.Concat(start, ">", text, "</" + Wrapper + ">");
    }
}
