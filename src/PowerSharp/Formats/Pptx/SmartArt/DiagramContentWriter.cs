// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Hashing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>What the writers of the data part and the drawing part share: the DrawingML content of chapters 08, 10 and 11, and what the reader kept. The counterpart of <see cref="DiagramContentReader"/>.</summary>
internal sealed class DiagramContentWriter
{
    private const string A = "a";

    private static readonly PptxAttributeOrder s_formatOrder = new("bwMode");

    private readonly PptxXmlWriter _writer;
    private readonly string _prefix;
    private readonly string _namespaceUri;
    private readonly ShapeFormatWriter _formats;
    private readonly ListStyleElementWriter _listStyles;
    private readonly IBlipWriteHost _images;
    private readonly IHyperlinkWriteHost _hyperlinks;

    // The mapping of chapters 09 and 10 writes a shape and the tables of its part, so each formatting is on a shape that only lives for this write.
    private readonly ShapeTransformTable _transforms = new();
    private readonly ShapeGeometryTable _geometries = new();
    private readonly Dictionary<ModelNode, AutoShape> _shapes = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes the writer of one part.</summary>
    /// <param name="writer">The writer of the part, before its root.</param>
    /// <param name="images">Makes the image relationships of the part.</param>
    /// <param name="hyperlinks">Makes the hyperlink relationships of the part.</param>
    /// <param name="prefix">The prefix of the namespace of the part.</param>
    /// <param name="namespaceUri">The namespace of the part.</param>
    public DiagramContentWriter(PptxXmlWriter writer, IBlipWriteHost images, IHyperlinkWriteHost hyperlinks, string prefix, string namespaceUri)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _writer = writer;
        _prefix = prefix;
        _namespaceUri = namespaceUri;
        _images = images;
        _hyperlinks = hyperlinks;
        _formats = new ShapeFormatWriter(images);
        _listStyles = ListStyleMapper.CreateWriter(hyperlinks, images);
        Emitter = new PreservedXmlEmitter(writer.Scope, readContext: null, writer.PartName);
        Services = DiagramWriteServices.Create(writer, Emitter, new ShapeReadState { Transforms = _transforms, Geometries = _geometries });
    }

    public PreservedXmlEmitter Emitter { get; }

    public ShapeWriteServices Services { get; }

    /// <summary>Writes a child element that the anchors of kept content count.</summary>
    /// <param name="children">The writer of the kept children.</param>
    /// <param name="write">Writes the child.</param>
    public static void WriteChild(PreservedChildWriter children, Action write)
    {
        children.Before(0, counting: true);
        write();
        children.After(counting: true);
    }

    /// <summary>Plans what a node keeps, before the root is written.</summary>
    /// <param name="node">The node.</param>
    public void Plan(ModelNode? node)
    {
        if (node is { HasPreserved: true })
        {
            _ = Emitter.Plan(node);
        }
    }

    /// <summary>Plans a formatting.</summary>
    /// <param name="namespaces">The namespaces of the root.</param>
    /// <param name="key">The node that <see cref="WriteShapeProperties"/> is called with.</param>
    /// <param name="format">The formatting.</param>
    /// <returns>The shape that carries it for this write.</returns>
    public AutoShape PrepareFormat(NamespaceOrder namespaces, ModelNode key, ShapeFormat format)
    {
        var shape = new AutoShape();
        shape.Format.CopyStateFrom(format);
        Plan(shape.Format);
        ShapeFormatWriter.RegisterNamespaces(namespaces, shape);
        _shapes.Add(key, shape);
        return shape;
    }

    /// <summary>Plans shape properties.</summary>
    /// <param name="namespaces">The namespaces of the root.</param>
    /// <param name="key">The node that <see cref="WriteShapeProperties"/> or <see cref="WriteTransform"/> is called with.</param>
    /// <param name="properties">The properties.</param>
    public void PrepareShape(NamespaceOrder namespaces, ModelNode key, SmartArtShapeProperties properties)
    {
        AutoShape shape = PrepareFormat(namespaces, key, properties.Format);
        ShapeFormat.CopyPreserved(properties, shape);
        Plan(shape);
        if (properties.ReadDetails is { Transform: { ReadTransform: { } readTransform } transform })
        {
            _transforms.SetRead(shape, new TransformRead(readTransform, transform.Preserved));
        }

        if (properties.ReadDetails?.Geometry is { } geometry)
        {
            if (geometry.CustomRead is { } custom)
            {
                _geometries.SetRead(shape, custom);
            }
            else if (geometry.ReadGeometry is PresetGeometry preset)
            {
                _geometries.SetRead(shape, new PresetGeometryRead(preset, geometry.Preserved, geometry.AdjustmentListPreserved));
            }

            if (!geometry.PropertiesPreserved.IsDefault)
            {
                _geometries.SetPropertiesRead(shape, geometry.PropertiesPreserved);
            }
        }

        // The tables set what was read; the model has the last word.
        shape.DeclaredTransform = properties.Transform;
        shape.DeclaredGeometry = properties.Geometry;
        if (properties.BlackWhiteModeToken is { } token)
        {
            shape.SetBlackWhiteModeFromToken(token);
        }
    }

    /// <summary>Plans a text.</summary>
    /// <param name="namespaces">The namespaces of the root.</param>
    /// <param name="text">The text.</param>
    public void PrepareText(NamespaceOrder namespaces, TextBody text)
    {
        TextBodyWriter.Plan(Emitter, text);
        TextBodyWriter.RegisterNamespaces(namespaces, text);
    }

    /// <summary>Writes shape properties that were planned, also <c>dgm:bg</c> and <c>dgm:whole</c>, whose children are some of those of <c>a:CT_ShapeProperties</c>.</summary>
    /// <param name="name">The local name of the element.</param>
    /// <param name="key">The node they were planned with.</param>
    public void WriteShapeProperties(string name, ModelNode key)
    {
        AutoShape shape = _shapes[key];
        int colon = name.IndexOf(':', StringComparison.Ordinal);
        _writer.StartElement(colon < 0 ? _prefix : name[..colon], name[(colon + 1)..], s_formatOrder);
        if (shape.BlackWhiteModeToken is { } mode)
        {
            _writer.WriteAttribute("bwMode", mode);
        }

        GeometryMapping.WriteAttributes(Services, shape);
        ShapeFormatWriter.WriteAttributes(Services, shape);
        if (shape.DeclaredTransform is { } transform)
        {
            TransformWriter.Write(Services, A, "xfrm", shape, transform);
        }

        _ = GeometryMapping.WriteContent(Services, shape, _formats.WriteContent, addDefault: false);
        _writer.EndElement();
    }

    /// <summary>Writes a transform of its own element (<c>dsp:txXfrm</c>) that was planned as shape properties.</summary>
    /// <param name="name">The local name of the element.</param>
    /// <param name="key">The node it was planned with.</param>
    public void WriteTransform(string name, ModelNode key)
    {
        AutoShape shape = _shapes[key];
        TransformWriter.Write(Services, _prefix, name, shape, shape.DeclaredTransform!);
    }

    /// <summary>Writes a style reference.</summary>
    /// <param name="style">The style.</param>
    public void WriteStyle(ShapeStyleReference style)
    {
        ShapeStyleMapper.WriteStyle(Services, _prefix, style);
    }

    /// <summary>Writes a text that was planned.</summary>
    /// <param name="name">The local name of the element.</param>
    /// <param name="text">The text.</param>
    /// <param name="details">What its read kept, or <see langword="null"/>.</param>
    public void WriteText(string name, TextBody text, TextBodyReadResult? details)
    {
        TextBodyWriter.Write(_writer, _writer.Scope, _writer.PartName, _prefix, text, _hyperlinks, Emitter, details, _listStyles, elementName: name, imageHost: _images);
    }

    /// <summary>Writes the extension list that a node keeps.</summary>
    /// <param name="parent">The local name of the element of the node.</param>
    /// <param name="owner">The node.</param>
    /// <param name="own">Everything that the node keeps.</param>
    public void WriteExtensions(string parent, ModelNode owner, List<PreservedPayload> own)
    {
        _ = ExtensionListHandler.Default.Write(_writer, _prefix, _namespaceUri, parent, owner, own, layout: null, WritePayload, A);
    }

    /// <summary>Writes the unknown attributes of an element.</summary>
    /// <param name="node">The node of the element.</param>
    /// <returns>Everything that the node keeps.</returns>
    public List<PreservedPayload> WriteAttributes(ModelNode node)
    {
        if (!node.HasPreserved)
        {
            return [];
        }

        List<PreservedPayload> own = [.. node.Preserved];
        Services.WriteAttributes(own);
        return own;
    }

    /// <summary>Writes kept content (<see cref="PptxPreservedPayloadWriter"/>).</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <param name="payload">The content.</param>
    public void WritePayload(PptxXmlWriter writer, PreservedPayload payload)
    {
        Services.WritePayload(payload);
    }
}
