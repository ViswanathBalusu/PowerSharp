// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.SmartArt;

/// <summary>A shape of the cached drawing of a diagram (<c>dsp:sp</c>, spec 18 section 3.7, SR-SMA-101). It has no setters: content is edited in the data model.</summary>
/// <remarks><see cref="Text"/> and <see cref="Style"/> are the nodes of the cache. A change to them does not reach the diagram and is lost when the drawing is made again.</remarks>
public sealed class SmartArtDrawingShape : ModelNode
{
    private readonly TextBody? _text;
    private readonly ShapeStyleReference? _style;

    // Takes ownership of the nodes it is given.
    internal SmartArtDrawingShape(
        string modelId,
        string name,
        SmartArtShapeProperties? properties = null,
        ShapeStyleReference? style = null,
        TextBody? text = null,
        DeclaredTransform? textTransform = null)
    {
        ArgumentNullException.ThrowIfNull(modelId);
        ArgumentNullException.ThrowIfNull(name);
        ModelId = modelId;
        Name = name;
        Properties = Adopt(properties ?? new SmartArtShapeProperties());
        _style = style is null ? null : Adopt(style);
        _text = text is null ? null : Adopt(text);
        TextTransform = textTransform;
    }

    /// <summary>Gets the model ID of the presentation point that the shape shows (<c>modelId</c>).</summary>
    public string ModelId { get; }

    /// <summary>
    /// Gets the node that the shape shows, or <see langword="null"/> for a decoration and for a shape of a transition. Of several nodes in one shape it is the first.
    /// </summary>
    public SmartArtNode? Node => FindAncestor<SmartArtDiagram>()?.Data.GetConnectionsTo(ModelId)
        .Where(static connection => connection.Type == ConnectionType.PresentationOf && connection.Source is { IsNode: true })
        .MinBy(static connection => connection.DestinationOrder)?.Source?.Node;

    /// <summary>Gets the name of the shape (<c>dsp:cNvPr@name</c>).</summary>
    public string Name { get; }

    /// <summary>Gets the position and size in the coordinate space of the frame, whose origin is the top left corner of the frame.</summary>
    public DeclaredTransform? Transform => Properties.Transform;

    /// <summary>Gets the geometry.</summary>
    public ShapeGeometry? Geometry => Properties.Geometry;

    /// <summary>Gets the shape properties (<c>dsp:spPr</c>).</summary>
    public SmartArtShapeProperties Properties { get; }

    /// <summary>Gets the style reference (<c>dsp:style</c>), or <see langword="null"/> when the shape has none.</summary>
    public ShapeStyleReference? Style => _style;

    /// <summary>Gets the text with its fitted sizes (<c>dsp:txBody</c>), or <see langword="null"/> when the shape has none.</summary>
    public TextBody? Text => _text;

    /// <summary>Gets the position of the text (<c>dsp:txXfrm</c>), or <see langword="null"/> when the shape has none.</summary>
    public DeclaredTransform? TextTransform { get; }

    // dsp:nvSpPr as it was read, for its ID and the attributes the model does not have.
    internal PreservedPayload? NonVisualProperties { get; init; }

    internal override string DiagnosticName => "the SmartArt drawing shape " + ModelId;

    internal SmartArtDrawingShape Copy(TextCloneMap? map = null)
    {
        var copy = new SmartArtDrawingShape(ModelId, Name, Properties.Copy(), _style?.Copy(), _text?.Clone(map), TextTransform)
        {
            NonVisualProperties = NonVisualProperties,
        };
        ShapeFormat.CopyPreserved(this, copy);
        return copy;
    }
}
