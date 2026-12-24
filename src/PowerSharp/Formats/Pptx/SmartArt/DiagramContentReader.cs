// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Xml;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>What the readers of the data part and the drawing part share: the walk over an element, and the DrawingML content of chapters 08, 10 and 11.</summary>
internal sealed class DiagramContentReader
{
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    // What the read of an element without content records: that the file has the element.
    private static readonly SmartArtShapeReadDetails s_emptyShapeDetails = new(null, new ShapeGeometryTable.Entry(null, null, [], [], null, []));

    private readonly ShapeReadServices _services;
    private readonly IHyperlinkReadHost _hyperlinks;
    private readonly IBlipReadHost _images;
    private readonly ListStyleElementReader _listStyles;
    private readonly ShapeFormatReader _formats;
    private DiagramAttributes? _attributes;

    public DiagramContentReader(PptxReadContext context, PptxPartReader reader, ModelNode root, IBlipReadHost images, IHyperlinkReadHost hyperlinks)
    {
        Context = context;
        Reader = reader;
        Recorder = new PreservedXmlRecorder(reader, root, context.Scope);
        _services = new ShapeReadServices(context, Recorder, preserver: null);
        _hyperlinks = hyperlinks;
        _images = images;
        _listStyles = ListStyleMapper.CreateReader(hyperlinks, images);
        _formats = new ShapeFormatReader(images);
    }

    /// <summary>Reads a child element.</summary>
    /// <param name="namespaceUri">The namespace of the child.</param>
    /// <param name="localName">The local name of the child.</param>
    /// <returns>What became of it.</returns>
    public delegate ChildResult ChildReader(string namespaceUri, string localName);

    /// <summary>What became of a child element.</summary>
    public enum ChildResult
    {
        /// <summary>Nothing read it, so it is kept as it is.</summary>
        Unread,

        /// <summary>It was read, and the anchors of kept content count it.</summary>
        Read,

        /// <summary>It was read, and the anchors of kept content do not count it: an extension list, or content that is kept apart.</summary>
        Uncounted,
    }

    /// <summary>Gets the namespaces of the two parts, which the readers model.</summary>
    public static ImmutableArray<string> Namespaces { get; } = [DataModelReader.Dgm, DataModelExtensions.Dsp];

    public PptxReadContext Context { get; }

    public PptxPartReader Reader { get; }

    public PreservedXmlRecorder Recorder { get; }

    /// <summary>Gets the attributes of the element that the reader is on. The next call takes them back, so an element reads all of its attributes before its children.</summary>
    /// <returns>The attributes.</returns>
    public DiagramAttributes GetAttributes()
    {
        (_attributes ??= new DiagramAttributes(this)).Start();
        return _attributes;
    }

    /// <summary>Reads a whole part whose root element must be the expected one.</summary>
    /// <param name="namespaceUri">The namespace of the root element.</param>
    /// <param name="localName">The local name of the root element.</param>
    /// <param name="read">Reads the root element, which the reader is on.</param>
    /// <returns><see langword="false"/> when the root element is another one.</returns>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    public bool ReadRoot(string namespaceUri, string localName, Action read)
    {
        while (Reader.NodeType != XmlNodeType.Element)
        {
            if (!Reader.Read())
            {
                return false;
            }
        }

        if (!string.Equals(Reader.NamespaceURI, namespaceUri, StringComparison.Ordinal) || !string.Equals(Reader.LocalName, localName, StringComparison.Ordinal))
        {
            return false;
        }

        read();
        while (Reader.Read())
        {
            // Damage behind the content counts as well.
        }

        Recorder.Complete();
        return true;
    }

    /// <summary>Reads the children of the element that the reader is on; what nobody reads stays on the node.</summary>
    /// <param name="node">The node of the element.</param>
    /// <param name="isKnownAttribute">Tells the attributes that were read.</param>
    /// <param name="readChild">Reads a child element.</param>
    /// <param name="countBefore">Gives the number of counted items in front of a child, or <see langword="null"/> to count the children that were read.</param>
    public void ReadElement(ModelNode node, Func<string, string, bool> isKnownAttribute, ChildReader readChild, Func<int, int>? countBefore = null)
    {
        if (!IsBare(isKnownAttribute))
        {
            ReadContent(node, isKnownAttribute, readChild, countBefore);
        }
    }

    /// <summary>Tells whether the element that the reader is on has nothing to read or keep but attributes that were read. Nearly every element of a diagram is like that (NFR-SMA-001).</summary>
    /// <param name="isKnownAttribute">Tells the attributes that were read.</param>
    /// <returns><see langword="true"/> when <see cref="ReadElement"/> has nothing to do.</returns>
    public bool IsBare(Func<string, string, bool> isKnownAttribute)
    {
        return Reader.IsEmptyElement && Recorder.HasNothingToKeep(isKnownAttribute);
    }

    private void ReadContent(ModelNode node, Func<string, string, bool> isKnownAttribute, ChildReader readChild, Func<int, int>? countBefore)
    {
        var tracker = new ShapeChildTracker();
        using (Recorder.Enter(node, countBefore ?? tracker.KnownBefore))
        {
            _ = Recorder.RecordUnknownAttributes(isKnownAttribute);
            _ = s_noRows.ReadChildren(
                Context,
                Reader,
                PartKind.Unknown,
                node,
                (in child, reader) =>
                {
                    ChildResult result = readChild(child.Namespace, child.LocalName);
                    if (result == ChildResult.Unread)
                    {
                        Recorder.OnUnhandledChild(in child, reader);
                    }

                    tracker.Add(result == ChildResult.Read);
                });
        }
    }

    /// <summary>Keeps the element that the reader is on as it is, without attaching it to a node.</summary>
    /// <returns>The element.</returns>
    public PreservedPayload RecordDetached()
    {
        var holder = new Holder();
        using (Recorder.Enter(holder))
        {
            return Recorder.RecordElement(PreservedAnchor.BeforeChild(0));
        }
    }

    /// <summary>Keeps the extension list that the reader is on, on its owner, which must be the node being read.</summary>
    /// <param name="owner">The owner.</param>
    /// <param name="namespaceUri">The namespace of the element of the owner.</param>
    /// <param name="localName">The local name of the element of the owner.</param>
    public void ReadExtensions(ModelNode owner, string namespaceUri, string localName)
    {
        _ = ExtensionListHandler.Default.Read(Context, Reader, Recorder, namespaceUri, localName, owner, PptxNames.DrawingMl);
    }

    /// <summary>Reads an <c>a:CT_ShapeProperties</c> with the mapping of chapters 09 and 10, whatever its element is called.</summary>
    /// <returns>The properties.</returns>
    public SmartArtShapeProperties ReadShapeProperties()
    {
        // Nearly every point of a diagram has an empty element (NFR-SMA-001).
        if (Reader is { IsEmptyElement: true, AttributeCount: 0 } && Recorder.HasNothingToKeep(static (_, _) => false))
        {
            return new SmartArtShapeProperties { ReadDetails = s_emptyShapeDetails };
        }

        // The mapping of chapters 09 and 10 fills a shape and the tables of its part, so it fills one that only lives for this read.
        var shape = new AutoShape();
        var transforms = new ShapeTransformTable();
        var geometries = new ShapeGeometryTable();
        _ = GeometryMapping.CreatePropertiesReader(ShapeElementKind.Sp, transforms, geometries, _formats.CreateChildReader(geometries), reportMissingTransform: false)(_services, Reader, shape);
        var properties = new SmartArtShapeProperties
        {
            Transform = shape.DeclaredTransform,
            Geometry = shape.DeclaredGeometry,
            BlackWhiteModeToken = shape.BlackWhiteModeToken,
            ReadDetails = new SmartArtShapeReadDetails(
                transforms.TryGetEntry(shape, out ShapeTransformTable.Entry? transform) ? transform : null,
                geometries.TryGetEntry(shape, out ShapeGeometryTable.Entry? geometry) ? geometry : null),
        };
        if (shape.FormatOrNull is { } format)
        {
            properties.Format.CopyStateFrom(format);
        }

        ShapeFormat.CopyPreserved(shape, properties);
        return properties;
    }

    /// <summary>Reads a transform of its own element (<c>dsp:txXfrm</c>).</summary>
    /// <returns>Properties that only have the transform, with what the element keeps beside it.</returns>
    public SmartArtShapeProperties ReadTransform()
    {
        var holder = new AutoShape();
        var transforms = new ShapeTransformTable();
        using (Recorder.Enter(holder))
        {
            transforms.SetRead(holder, TransformReader.ReadTransform(Context, Reader, Recorder));
        }

        _ = transforms.TryGetEntry(holder, out ShapeTransformTable.Entry? entry);
        var properties = new SmartArtShapeProperties { Transform = entry?.ReadTransform, ReadDetails = new SmartArtShapeReadDetails(entry, null) };
        ShapeFormat.CopyPreserved(holder, properties);
        return properties;
    }

    /// <summary>Reads an <c>a:CT_ShapeStyle</c>.</summary>
    /// <returns>The style.</returns>
    public ShapeStyleReference ReadStyle()
    {
        return ShapeStyleMapper.ReadStyle(Context, Reader, Recorder);
    }

    /// <summary>Reads an <c>a:CT_TextBody</c>.</summary>
    /// <param name="details">What the read kept beside the body.</param>
    /// <returns>The body.</returns>
    public TextBody ReadText(out TextBodyReadResult details)
    {
        return TextBodyReader.Read(Context, Reader, _hyperlinks, out details, Recorder, _listStyles, _images);
    }

    /// <summary>Reads a hyperlink element.</summary>
    /// <returns>The link.</returns>
    public Hyperlink ReadHyperlink()
    {
        return HyperlinkMapper.Read(Context, Reader, new PptxValueReader(Context, Reader), _hyperlinks).Link;
    }

    /// <summary>Opens a kept element again. What is kept of it this time goes to a node that nobody sees.</summary>
    /// <param name="element">The element.</param>
    /// <param name="location">Where it is in the part.</param>
    /// <param name="read">Reads the element, which the reader is on.</param>
    public void ReadAgain(PreservedPayload element, DiagnosticLocation location, Action<DiagramContentReader> read)
    {
        using PptxPartReader reader = GraphicDataXml.Open(Context, element, Reader.PartName, location);
        read(new DiagramContentReader(Context, reader, new Holder(), _images, _hyperlinks));
    }

    /// <summary>A node that holds kept content until the node that owns it exists.</summary>
    internal sealed class Holder : ModelNode;
}
