// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Backends;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// The constructs that the PDF backend declares to the shared fallback planner (spec 27 FR-PDF-101, spec 03 section 5): the set of the
/// profile, cut down to what the writers of the document can draw today, so that the planner rewrites everything else (raster islands,
/// tile expansion, glyph outlines) and the page emitter never receives a construct it would refuse.
/// </summary>
/// <remarks>
/// <para>
/// <b>The profile set (FR-PDF-101).</b> Every profile but PDF/A-1 declares <see cref="BackendCapabilities.BlendModes"/>,
/// <see cref="BackendCapabilities.SoftMasks"/>, <see cref="BackendCapabilities.RectGradients"/>, <see cref="BackendCapabilities.PatternPaint"/>,
/// <see cref="BackendCapabilities.ImageTiling"/>, <see cref="BackendCapabilities.TextAsGlyphs"/>, <see cref="BackendCapabilities.Links"/>,
/// <see cref="BackendCapabilities.StructureTags"/> and <see cref="BackendCapabilities.Isolation"/>; PDF/A-1, which has no transparency, declares
/// only <see cref="BackendCapabilities.PatternPaint"/>, <see cref="BackendCapabilities.ImageTiling"/>, <see cref="BackendCapabilities.TextAsGlyphs"/>,
/// <see cref="BackendCapabilities.Links"/> and <see cref="BackendCapabilities.StructureTags"/>. No profile declares
/// <see cref="BackendCapabilities.Effects"/>, <see cref="BackendCapabilities.ShapeGradients"/>, <see cref="BackendCapabilities.SweepGradients"/> or
/// <see cref="BackendCapabilities.CompositeOperators"/>: PDF has no effects, no shape-following or sweep shading and only source-over
/// compositing, so those constructs reach the writer as raster islands (FR-PDF-096, FR-PDF-118, FR-DLS-079) that
/// <see cref="Transparency.RasterIslandWriter"/> draws.
/// </para>
/// <para>
/// <b>What is written today.</b> <see cref="Implemented"/> lists the flags whose writers exist: layers with blend modes, soft masks and
/// isolation (<see cref="Transparency.LayerWriter"/>, <see cref="Transparency.SoftMaskWriter"/>), rectangle gradients
/// (<see cref="Shading.RectGradientWriter"/>, T27.06.05), pattern paints (<see cref="Reuse.TilingPatternWriter"/>), glyph runs and glyph clips (<see cref="Text.PdfTextWriter"/>, S27.10), and links and structure
/// tags, which the emitter accepts and ignores until their stories land. Tiled image paints (T27.07.03) join
/// the declared set when their writer does; until then the planner draws them as tiles, which the writer can draw. <see cref="For"/>
/// is the intersection.
/// </para>
/// </remarks>
internal static class PdfBackendCapabilities
{
    /// <summary>The constructs that a PDF file of any profile except PDF/A-1 expresses natively (FR-PDF-101).</summary>
    public const BackendCapabilities Profile =
        BackendCapabilities.BlendModes
        | BackendCapabilities.SoftMasks
        | BackendCapabilities.RectGradients
        | BackendCapabilities.PatternPaint
        | BackendCapabilities.ImageTiling
        | BackendCapabilities.TextAsGlyphs
        | BackendCapabilities.Links
        | BackendCapabilities.StructureTags
        | BackendCapabilities.Isolation;

    /// <summary>The constructs that a PDF/A-1 file expresses natively: no transparency (FR-PDF-101, FR-PDF-291).</summary>
    public const BackendCapabilities PdfA1Profile =
        BackendCapabilities.PatternPaint
        | BackendCapabilities.ImageTiling
        | BackendCapabilities.TextAsGlyphs
        | BackendCapabilities.Links
        | BackendCapabilities.StructureTags;

    /// <summary>
    /// The constructs whose writers exist in this version of the backend: blend modes, soft masks and isolation (S27.05), rectangle gradients
    /// (T27.06.05, <see cref="Shading.RectGradientWriter"/>), pattern paints (T27.07.02), text (S27.10), and links and structure tags. Add a flag here in the
    /// change that makes its writer.
    /// </summary>
    public const BackendCapabilities Implemented =
        BackendCapabilities.BlendModes
        | BackendCapabilities.SoftMasks
        | BackendCapabilities.Isolation
        | BackendCapabilities.RectGradients
        | BackendCapabilities.PatternPaint
        | BackendCapabilities.TextAsGlyphs
        | BackendCapabilities.Links
        | BackendCapabilities.StructureTags;

    /// <summary>Gets the constructs that the profile expresses natively, whether or not their writers exist yet (FR-PDF-101).</summary>
    /// <param name="pdfAPart">The PDF/A part of the profile, 1 to 4, or 0 for a profile without PDF/A.</param>
    /// <returns><see cref="PdfA1Profile"/> for PDF/A-1, otherwise <see cref="Profile"/>.</returns>
    public static BackendCapabilities ForProfile(int pdfAPart)
    {
        return pdfAPart == 1 ? PdfA1Profile : Profile;
    }

    /// <summary>Gets the constructs that the backend declares to the planner for a profile: those of the profile that the backend writes today.</summary>
    /// <param name="pdfAPart">The PDF/A part of the profile, 1 to 4, or 0 for a profile without PDF/A.</param>
    /// <returns><see cref="ForProfile"/> limited to <see cref="Implemented"/>.</returns>
    public static BackendCapabilities For(int pdfAPart)
    {
        return ForProfile(pdfAPart) & Implemented;
    }
}
