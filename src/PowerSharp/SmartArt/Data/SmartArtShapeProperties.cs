// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.SmartArt;

/// <summary>
/// The shape properties of a data-model point (<c>dgm:spPr</c>, SR-SMA-026) or of a cached drawing shape (<c>dsp:spPr</c>). A member
/// is <see langword="null"/> when the file does not declare it.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class SmartArtShapeProperties : ModelNode
{
    private DeclaredTransform? _transform;
    private ShapeGeometry? _geometry;
    private string? _blackWhiteModeToken;

    internal SmartArtShapeProperties()
    {
        Format = Adopt(new ShapeFormat());
    }

    /// <summary>Gets the position, size, rotation and flips (<c>a:xfrm</c>).</summary>
    public DeclaredTransform? Transform
    {
        get => _transform;
        internal set => ModelProperty.Set(this, ref _transform, value);
    }

    /// <summary>Gets the preset or custom geometry.</summary>
    public ShapeGeometry? Geometry
    {
        get => _geometry;
        internal set => ModelProperty.Set(this, ref _geometry, value);
    }

    /// <summary>Gets the black-and-white mode (<c>bwMode</c>).</summary>
    public BlackWhiteMode? BlackWhiteMode => _blackWhiteModeToken is { } token ? BlackWhiteModeTokens.Parse(token) : null;

    /// <summary>Gets the fill.</summary>
    public Fill? Fill => Format.Fill;

    /// <summary>Gets the line.</summary>
    public LineProperties? Line => Format.Line;

    /// <summary>Gets the effects.</summary>
    public EffectProperties? Effects => Format.Effects;

    /// <summary>Gets the 3D scene.</summary>
    public Scene3D? Scene3D => Format.Scene3D;

    /// <summary>Gets the 3D of the shape.</summary>
    public Shape3D? Shape3D => Format.Shape3D;

    // The [10] formatting; it also keeps the unknown content and the extensions of the element.
    internal ShapeFormat Format { get; }

    internal string? BlackWhiteModeToken
    {
        get => _blackWhiteModeToken;
        set => ModelProperty.Set(this, ref _blackWhiteModeToken, value);
    }

    // What the read kept beside the values, for the writer.
    internal SmartArtShapeReadDetails? ReadDetails { get; init; }

    internal SmartArtShapeProperties Copy()
    {
        var copy = new SmartArtShapeProperties
        {
            _transform = _transform,
            _geometry = _geometry,
            _blackWhiteModeToken = _blackWhiteModeToken,
            ReadDetails = ReadDetails,
        };
        copy.Format.CopyStateFrom(Format);
        ShapeFormat.CopyPreserved(this, copy);
        return copy;
    }
}

// What the mapping of chapter 09 keeps of a:xfrm, the geometry and the attributes of the element.
internal sealed record SmartArtShapeReadDetails(ShapeTransformTable.Entry? Transform, ShapeGeometryTable.Entry? Geometry);
