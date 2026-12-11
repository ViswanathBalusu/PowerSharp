// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Commands;

/// <summary>The fields of a <see cref="Opcode.PushTransform"/> command (spec 03 section 4.1); read with <see cref="Command.AsPushTransform"/>.</summary>
public readonly record struct PushTransformView
{
    internal PushTransformView(Matrix3x2 transform)
    {
        Transform = transform;
    }

    /// <summary>Gets the matrix that pre-multiplies the current transform (row-vector convention, <c>p' = p × Transform × current</c>).</summary>
    public Matrix3x2 Transform { get; }

    /// <summary>Formats the matrix with the invariant culture.</summary>
    /// <returns>For example <c>PushTransform [1 0; 0 1; 10 20]</c>.</returns>
    public override string ToString()
    {
        return "PushTransform " + ViewFormat.Matrix(Transform);
    }
}

/// <summary>The fields of a <see cref="Opcode.PushClip"/> command (spec 03 section 4.1); read with <see cref="Command.AsPushClip"/>.</summary>
public readonly record struct PushClipView
{
    internal PushClipView(PathId path, FillRule fillRule, bool antialias)
    {
        Path = path;
        FillRule = fillRule;
        Antialias = antialias;
    }

    /// <summary>Gets the path the clip is intersected with.</summary>
    public PathId Path { get; }

    /// <summary>Gets the fill rule that decides the inside of <see cref="Path"/>.</summary>
    public FillRule FillRule { get; }

    /// <summary>Gets a value that tells whether the clip edge is antialiased (analytic coverage) or pixel-center sampled.</summary>
    public bool Antialias { get; }
}

/// <summary>The fields of a <see cref="Opcode.PushClipGlyphs"/> command (spec 03 section 4.1); read with <see cref="Command.AsPushClipGlyphs"/>.</summary>
public readonly record struct PushClipGlyphsView
{
    internal PushClipGlyphsView(GlyphRunId glyphRun)
    {
        GlyphRun = glyphRun;
    }

    /// <summary>Gets the glyph run whose outlines the clip is intersected with.</summary>
    public GlyphRunId GlyphRun { get; }
}

/// <summary>The fields of a <see cref="Opcode.PushLayer"/> command (spec 03 sections 4.1 and 4.5); read with <see cref="Command.AsPushLayer"/>.</summary>
public readonly record struct PushLayerView
{
    internal PushLayerView(LayerParams parameters)
    {
        Parameters = parameters;
    }

    /// <summary>Gets the parameters of the offscreen group: opacity, blend mode, isolation, clip, mask, effects and bounds hint.</summary>
    public LayerParams Parameters { get; }

    /// <summary>Formats the parameters with the invariant culture.</summary>
    /// <returns>For example <c>PushLayer opacity 0.5 Multiply isolated</c>.</returns>
    public override string ToString()
    {
        return Parameters.ToString();
    }
}

/// <summary>The fields of a <see cref="Opcode.FillPath"/> command (spec 03 section 4.1); read with <see cref="Command.AsFillPath"/>.</summary>
public readonly record struct FillPathView
{
    internal FillPathView(PathId path, PaintId paint, FillRule fillRule)
    {
        Path = path;
        Paint = paint;
        FillRule = fillRule;
    }

    /// <summary>Gets the path to fill.</summary>
    public PathId Path { get; }

    /// <summary>Gets the paint of the fill.</summary>
    public PaintId Paint { get; }

    /// <summary>Gets the fill rule that decides the inside of <see cref="Path"/>.</summary>
    public FillRule FillRule { get; }
}

/// <summary>The fields of a <see cref="Opcode.StrokePath"/> command (spec 03 section 4.1); read with <see cref="Command.AsStrokePath"/>.</summary>
public readonly record struct StrokePathView
{
    internal StrokePathView(PathId path, StrokeId stroke, PaintId paint)
    {
        Path = path;
        Stroke = stroke;
        Paint = paint;
    }

    /// <summary>Gets the path to stroke along its center line.</summary>
    public PathId Path { get; }

    /// <summary>Gets the stroke style: width, caps, joins, miter limit and dashes.</summary>
    public StrokeId Stroke { get; }

    /// <summary>Gets the paint of the stroke.</summary>
    public PaintId Paint { get; }
}

/// <summary>The fields of a <see cref="Opcode.DrawImage"/> command (spec 03 section 4.1, FR-DLS-055); read with <see cref="Command.AsDrawImage"/>.</summary>
public readonly record struct DrawImageView
{
    internal DrawImageView(ImageId image, Matrix3x2 transform, RectangleF sourceRect, ImageInterpolation interpolation, float opacity)
    {
        Image = image;
        Transform = transform;
        SourceRect = sourceRect;
        Interpolation = interpolation;
        Opacity = opacity;
    }

    /// <summary>Gets the image resource to draw.</summary>
    public ImageId Image { get; }

    /// <summary>Gets the matrix that maps the unit square to the destination parallelogram in the current space.</summary>
    public Matrix3x2 Transform { get; }

    /// <summary>Gets the part of the image drawn, normalized so that (0, 0, 1, 1) is the whole image; it may extend beyond [0, 1].</summary>
    public RectangleF SourceRect { get; }

    /// <summary>Gets the resampling filter.</summary>
    public ImageInterpolation Interpolation { get; }

    /// <summary>Gets the opacity in [0, 1] that multiplies the image's alpha.</summary>
    public float Opacity { get; }

    /// <summary>Formats the fields with the invariant culture.</summary>
    /// <returns>For example <c>DrawImage img 0 [1 0; 0 1; 0 0] src (0 0 1 1) Bilinear opacity 1</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"DrawImage img {Image.Index} {ViewFormat.Matrix(Transform)} src ({ViewFormat.Number(SourceRect.X)} {ViewFormat.Number(SourceRect.Y)} {ViewFormat.Number(SourceRect.Width)} {ViewFormat.Number(SourceRect.Height)}) {Interpolation} opacity {ViewFormat.Number(Opacity)}");
    }
}

/// <summary>The fields of a <see cref="Opcode.DrawGlyphRun"/> command (spec 03 section 4.1); read with <see cref="Command.AsDrawGlyphRun"/>.</summary>
/// <remarks><see cref="Stroke"/> and <see cref="StrokePaint"/> are both set or both <see langword="null"/>.</remarks>
public readonly record struct DrawGlyphRunView
{
    internal DrawGlyphRunView(GlyphRunId glyphRun, PaintId? fillPaint, StrokeId? stroke, PaintId? strokePaint)
    {
        GlyphRun = glyphRun;
        FillPaint = fillPaint;
        Stroke = stroke;
        StrokePaint = strokePaint;
    }

    /// <summary>Gets the glyph run to draw.</summary>
    public GlyphRunId GlyphRun { get; }

    /// <summary>Gets the paint that fills the glyphs, or <see langword="null"/> when the glyphs are not filled.</summary>
    public PaintId? FillPaint { get; }

    /// <summary>Gets the stroke style of the glyph outlines, or <see langword="null"/> when the glyphs are not stroked.</summary>
    public StrokeId? Stroke { get; }

    /// <summary>Gets the paint of the glyph outline stroke, or <see langword="null"/> when the glyphs are not stroked.</summary>
    public PaintId? StrokePaint { get; }

    /// <summary>Gets a value that tells whether the glyphs are filled.</summary>
    public bool HasFill => FillPaint.HasValue;

    /// <summary>Gets a value that tells whether the glyph outlines are stroked.</summary>
    public bool HasStroke => Stroke.HasValue;
}

/// <summary>The fields of a <see cref="Opcode.DrawList"/> command (spec 03 section 4.1); read with <see cref="Command.AsDrawList"/>.</summary>
public readonly record struct DrawListView
{
    internal DrawListView(SubListId subList, Matrix3x2 transform)
    {
        SubList = subList;
        Transform = transform;
    }

    /// <summary>Gets the sub-list to draw.</summary>
    public SubListId SubList { get; }

    /// <summary>Gets the matrix that pre-multiplies the current transform while the sub-list is drawn.</summary>
    public Matrix3x2 Transform { get; }

    /// <summary>Formats the fields with the invariant culture.</summary>
    /// <returns>For example <c>DrawList sub 2 [1 0; 0 1; 10 20]</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"DrawList sub {SubList.Index} {ViewFormat.Matrix(Transform)}");
    }
}

/// <summary>The fields of a <see cref="Opcode.BeginTag"/> command (spec 03 sections 4.1 and 4.8); read with <see cref="Command.AsBeginTag"/>.</summary>
public readonly record struct BeginTagView
{
    internal BeginTagView(TagId tag)
    {
        Tag = tag;
    }

    /// <summary>Gets the structure tag (role and attributes) of the element that opens.</summary>
    public TagId Tag { get; }
}

/// <summary>The fields of a <see cref="Opcode.BeginArtifact"/> command (spec 03 section 4.1); read with <see cref="Command.AsBeginArtifact"/>.</summary>
public readonly record struct BeginArtifactView
{
    internal BeginArtifactView(ArtifactKind kind)
    {
        Kind = kind;
    }

    /// <summary>Gets the kind of artifact content that opens.</summary>
    public ArtifactKind Kind { get; }
}

/// <summary>The fields of a <see cref="Opcode.Link"/> command (spec 03 sections 4.1 and 4.8); read with <see cref="Command.AsLink"/>.</summary>
public readonly record struct LinkView
{
    internal LinkView(PathId region, LinkId target)
    {
        Region = region;
        Target = target;
    }

    /// <summary>Gets the path whose nonzero fill area is the clickable region, in the current space.</summary>
    public PathId Region { get; }

    /// <summary>Gets the link target.</summary>
    public LinkId Target { get; }
}

/// <summary>The fields of a <see cref="Opcode.BeginElement"/> command (FR-DLS-019); read with <see cref="Command.AsBeginElement"/>.</summary>
public readonly record struct BeginElementView
{
    internal BeginElementView(string elementRef)
    {
        ElementRef = elementRef;
    }

    /// <summary>Gets the canonical element ref of spec 38 section 4 of the element whose drawing follows.</summary>
    public string ElementRef { get; }
}

/// <summary>Invariant formatting of view fields for <c>ToString</c>; the debug text format of spec 03 section 9 has its own writer.</summary>
internal static class ViewFormat
{
    internal static string Number(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    internal static string Matrix(Matrix3x2 m)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"[{Number(m.M11)} {Number(m.M12)}; {Number(m.M21)} {Number(m.M22)}; {Number(m.M31)} {Number(m.M32)}]");
    }
}
