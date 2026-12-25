// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>Everything that a page paints, in painting order, independent of how it becomes a slide (spec 31 section 3.1). Coordinates are in the default user space of the page.</summary>
/// <param name="Page">The page, or <see langword="null"/> for a content stream that is interpreted on its own.</param>
/// <param name="Marks">The visible marks.</param>
/// <param name="Points">The marked-content points.</param>
/// <param name="OperatorCount">The number of operators, those of forms included.</param>
/// <param name="IsTruncated">Whether a limit ended the interpretation early (PS3119).</param>
internal sealed record PageContent(PdfPage? Page, IReadOnlyList<PageMark> Marks, IReadOnlyList<MarkedPoint> Points, int OperatorCount, bool IsTruncated)
{
    /// <summary>Gets what <c>d0</c> or <c>d1</c> said when the content is the glyph of a Type 3 font, or <see langword="null"/>.</summary>
    public PdfGlyphMetrics? Glyph { get; init; }
}

/// <summary>What the first operator of a Type 3 glyph says (ISO 32000-2 table 111), in the space of the glyph.</summary>
/// <param name="Width">The horizontal advance.</param>
/// <param name="Bounds">The box around the glyph that <c>d1</c> gives, or <see langword="null"/> after <c>d0</c>.</param>
internal readonly record struct PdfGlyphMetrics(double Width, PdfRectangle? Bounds)
{
    /// <summary>Gets a value that tells whether the glyph takes the color of the text: <c>d1</c>, after which operators that set colors are ignored.</summary>
    public bool IsUncolored => Bounds is not null;
}

/// <summary>One use of a form by <c>Do</c>, or the appearance of an annotation.</summary>
/// <param name="parent">The use around it, or <see langword="null"/>.</param>
internal sealed class FormInvocation(FormInvocation? parent)
{
    /// <summary>Gets the use around it, or <see langword="null"/>.</summary>
    public FormInvocation? Parent { get; } = parent;

    /// <summary>Gets the number of uses around it. The limit on the depth of forms bounds it.</summary>
    public int Depth { get; } = parent is null ? 0 : parent.Depth + 1;
}

/// <summary>Something that a page paints with one operator.</summary>
internal abstract class PageMark
{
    /// <summary>Initializes a mark with what all marks take from the graphics state.</summary>
    /// <param name="state">The graphics state.</param>
    /// <param name="scope">The marked-content sequence, or <see langword="null"/>.</param>
    protected PageMark(GraphicsState state, MarkedContentScope? scope)
    {
        ArgumentNullException.ThrowIfNull(state);
        Clip = state.Clip;
        BlendMode = state.BlendMode;
        SoftMask = state.SoftMask;
        Alpha = state.FillAlpha;
        Scope = scope;
    }

    /// <summary>Gets the clip, or <see langword="null"/> when nothing is clipped.</summary>
    public ClipChain? Clip { get; }

    /// <summary>Gets the blend mode.</summary>
    public PdfBlendMode BlendMode { get; }

    /// <summary>Gets the soft mask, or <see langword="null"/>.</summary>
    public PdfSoftMask? SoftMask { get; }

    /// <summary>Gets the opacity of areas and images. Lines have their own.</summary>
    public double Alpha { get; private set; }

    /// <summary>Gets the marked-content sequence, or <see langword="null"/>.</summary>
    public MarkedContentScope? Scope { get; }

    /// <summary>Gets or sets the innermost use of a form that painted it, or <see langword="null"/>. The interpreter sets it.</summary>
    public FormInvocation? Form { get; set; }

    /// <summary>Makes a copy that is more transparent.</summary>
    /// <param name="factor">The factor of the opacities.</param>
    /// <returns>The copy.</returns>
    public PageMark WithOpacity(double factor)
    {
        var copy = (PageMark)MemberwiseClone();
        copy.Fade(factor);
        return copy;
    }

    /// <summary>Multiplies the opacities of the mark, which is a copy that nothing else has yet.</summary>
    /// <param name="factor">The factor.</param>
    protected virtual void Fade(double factor)
    {
        Alpha *= factor;
    }
}

/// <summary>How a path is stroked.</summary>
/// <param name="Paint">The paint.</param>
/// <param name="Alpha">The opacity.</param>
/// <param name="Width">The width in user space; 0 for a hairline.</param>
/// <param name="Matrix">The matrix from user space to page space, which can make the width depend on the direction.</param>
/// <param name="Cap">The ends of lines.</param>
/// <param name="Join">The corners of lines.</param>
/// <param name="MiterLimit">The miter limit.</param>
/// <param name="Dash">The dash pattern in user space.</param>
/// <param name="IsAdjusted">Whether lines are adjusted to the pixels of the device.</param>
internal sealed record PdfStroke(
    PdfPaint Paint, double Alpha, double Width, PdfMatrix Matrix, PdfLineCap Cap, PdfLineJoin Join, double MiterLimit, PdfDash Dash, bool IsAdjusted)
{
    /// <summary>Gets a value that tells whether the line is as thin as the device can draw it (spec 31 FR-IMP-128).</summary>
    public bool IsHairline => Width == 0;

    /// <summary>Takes the line from a graphics state.</summary>
    /// <param name="state">The graphics state.</param>
    /// <returns>The line.</returns>
    public static PdfStroke From(GraphicsState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new PdfStroke(
            state.Stroke, state.StrokeAlpha, state.LineWidth, state.Matrix, state.LineCap, state.LineJoin, state.MiterLimit, state.Dash, state.StrokeAdjustment);
    }
}

/// <summary>A path that is filled, stroked or both.</summary>
/// <param name="state">The graphics state.</param>
/// <param name="scope">The marked-content sequence, or <see langword="null"/>.</param>
/// <param name="path">The path in page space.</param>
internal sealed class PathMark(GraphicsState state, MarkedContentScope? scope, PdfPath path) : PageMark(state, scope)
{
    private PdfStroke? _stroke;

    /// <summary>Gets the path in page space.</summary>
    public PdfPath Path { get; } = path;

    /// <summary>Gets the paint of the area, or <see langword="null"/> when it is not filled.</summary>
    public PdfPaint? Fill { get; init; }

    /// <summary>Gets the rule that says what the area is.</summary>
    public PdfFillRule Rule { get; init; }

    /// <summary>Gets the line, which is painted over the area, or <see langword="null"/>.</summary>
    public PdfStroke? Stroke
    {
        get => _stroke;
        init => _stroke = value;
    }

    /// <inheritdoc/>
    protected override void Fade(double factor)
    {
        base.Fade(factor);
        _stroke = _stroke is null ? null : _stroke with { Alpha = _stroke.Alpha * factor };
    }
}

/// <summary>An image, which fills the unit square of user space with its first row at the top.</summary>
/// <param name="state">The graphics state.</param>
/// <param name="scope">The marked-content sequence, or <see langword="null"/>.</param>
/// <param name="dictionary">The dictionary of the image.</param>
/// <param name="resources">The resources in which the color space of an inline image is looked up.</param>
internal sealed class ImageMark(GraphicsState state, MarkedContentScope? scope, PdfDictionary dictionary, PdfDictionary resources) : PageMark(state, scope)
{
    /// <summary>Gets the dictionary of the image.</summary>
    public PdfDictionary Dictionary { get; } = dictionary;

    /// <summary>Gets the resources in which the color space of an inline image is looked up.</summary>
    public PdfDictionary Resources { get; } = resources;

    /// <summary>Gets the image XObject, or <see langword="null"/> for an inline image.</summary>
    public PdfStream? Stream { get; init; }

    /// <summary>Gets the encoded data of an inline image.</summary>
    public ReadOnlyMemory<byte> InlineData { get; init; }

    /// <summary>Gets the matrix from the unit square to page space.</summary>
    public PdfMatrix Matrix { get; } = state.Matrix;

    /// <summary>Gets the paint that a stencil mask is painted with.</summary>
    public PdfPaint Paint { get; } = state.Fill;
}

/// <summary>A shading that fills the clip, <c>sh</c>. The <c>/BBox</c> of the shading is part of the clip.</summary>
/// <param name="state">The graphics state.</param>
/// <param name="scope">The marked-content sequence, or <see langword="null"/>.</param>
/// <param name="shading">The shading.</param>
internal sealed class ShadingMark(GraphicsState state, MarkedContentScope? scope, PdfShading shading) : PageMark(state, scope)
{
    /// <summary>Gets the shading.</summary>
    public PdfShading Shading { get; } = shading;

    /// <summary>Gets the matrix from the space of the shading to page space.</summary>
    public PdfMatrix Matrix { get; } = state.Matrix;
}

/// <summary>
/// A transparency group (ISO 32000-2 section 11.6.6, spec 31 FR-IMP-244): its marks are painted together, then blended as one with the opacity, blend mode and soft
/// mask of the group. The clips of its marks include that of the group.
/// </summary>
/// <param name="state">The graphics state in which the group is painted.</param>
/// <param name="scope">The marked-content sequence, or <see langword="null"/>.</param>
/// <param name="marks">What the group paints.</param>
/// <param name="isIsolated">Whether the group is blended without what is behind it.</param>
internal sealed class GroupMark(GraphicsState state, MarkedContentScope? scope, IReadOnlyList<PageMark> marks, bool isIsolated) : PageMark(state, scope)
{
    /// <summary>Gets what the group paints. A knockout group is held as one that is not (PS3112).</summary>
    public IReadOnlyList<PageMark> Marks { get; private set; } = marks;

    /// <summary>Gets a value that tells whether the group is blended without what is behind it.</summary>
    public bool IsIsolated { get; } = isIsolated;

    /// <summary>Makes a copy that paints something else.</summary>
    /// <param name="members">What it paints.</param>
    /// <returns>The copy.</returns>
    public GroupMark WithMarks(IReadOnlyList<PageMark> members)
    {
        var copy = (GroupMark)MemberwiseClone();
        copy.Marks = members;
        return copy;
    }
}
