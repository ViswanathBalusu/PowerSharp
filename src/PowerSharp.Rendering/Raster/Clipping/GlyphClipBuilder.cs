// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Text;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Raster.Clipping;

/// <summary>
/// Builds the shape of a <c>PushClipGlyphs</c> clip: the union of the glyph outlines of a run, each placed on the device with the quantized
/// placement that the glyph fills use (spec 25 section 4.4, FR-RAS-073, T25.01.08; quantized placement T25.10.01).
/// </summary>
/// <remarks>
/// <para>
/// <b>One path, one rasterization.</b> The outlines of every glyph of the run, in visual order, are concatenated into one path. The clip
/// stack rasterizes that path once under the non-zero rule with antialiasing (<see cref="ClipStack.PushGlyphs"/>), so the winding numbers
/// of overlapping glyphs add up before they are turned into coverage and the coverage of the union never exceeds 255 (a pixel that two glyph
/// boxes cover is 255, not the sum of two coverages, and where each covers half of it the union is the area of the union, not 2 × 50%).
/// Because the shape is an ordinary path, a clip of a run is byte for byte the clip of the equivalent union path.
/// </para>
/// <para>
/// <b>Same placement as the fills.</b> The path is built by <see cref="GlyphRunRenderer.TryBuildDeviceOutline"/> in device space: each glyph
/// matrix of <see cref="GlyphRunGeometry"/> times the current transform is quantized by <see cref="GlyphPlacement"/> (em size to 1/64 pixel,
/// normalized matrix to 1/4096, origin to 1/4 pixel), the outline is flattened in the local frame of its whole pixel with its vertices on
/// the 24.8 grid of the coverage walk, and moved by that whole pixel. <c>DrawGlyphRun</c> rasterizes exactly those vertices, so a fill
/// clipped by a run covers exactly the pixels of that run's glyph fill, and a gradient clipped to a run lines up with the glyphs of the run.
/// The clip stack fills the path with the identity transform. The outlines come from the same per-page outline store as the fills, so a
/// run that is both a clip and a fill fetches each glyph once.
/// </para>
/// <para>
/// <b>Synthetic style.</b> A run that is emboldened or skewed by a <see cref="SyntheticStyle"/> contributes its emboldened outlines, as its
/// fills do. The style is the <see cref="GlyphRun.SyntheticStyle"/> of the run (T03.07.07), so a run drawn from a display list is emboldened
/// and skewed without the caller passing a style; <see cref="StyleOf"/> is the single place that gives the style of a run.
/// </para>
/// <para>
/// <b>Failure.</b> A run whose glyphs cannot be placed (a matrix or a coordinate leaves the range of a float) is reported as <c>PS2503</c>
/// and clips everything, like a clip path that is not finite. A resource that is not a <see cref="GlyphRun"/> has no outlines and clips
/// everything, silently, as a path clip whose path does not exist would.
/// </para>
/// </remarks>
internal static class GlyphClipBuilder
{
    /// <summary>Gives the synthetic style of a run, which decides whether its outlines are emboldened and skewed.</summary>
    /// <param name="run">The glyph run.</param>
    /// <returns>The <see cref="GlyphRun.SyntheticStyle"/> of the run; <see cref="SyntheticStyle.None"/> for a run that is used as its face has it.</returns>
    internal static SyntheticStyle StyleOf(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.SyntheticStyle;
    }

    /// <summary>Builds the union outline of the run of a <c>PushClipGlyphs</c> command in device space, placed under the current transform.</summary>
    /// <param name="context">The context of the render, whose page holds the glyph run.</param>
    /// <param name="glyphRun">The glyph run of the command.</param>
    /// <param name="outline">
    /// The outlines of all glyphs in device pixels, to be filled with the non-zero rule and the identity transform; <see cref="Path.Empty"/>
    /// for a run without glyphs or whose glyphs draw nothing. <see cref="Path.Empty"/> also when the result is <see langword="false"/>.
    /// </param>
    /// <returns>
    /// <see langword="false"/> when the run does not exist, is not a <see cref="GlyphRun"/> or cannot be placed (reported as <c>PS2503</c>);
    /// the clip is then empty.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    internal static bool TryBuildOutline(RenderContext context, GlyphRunId glyphRun, out Path outline)
    {
        ArgumentNullException.ThrowIfNull(context);
        outline = Path.Empty;
        if (context.Page is not { } page
            || !page.Resources.GlyphRuns.TryGet(glyphRun, out object? resource)
            || resource is not GlyphRun run)
        {
            return false;
        }

        if (!context.Glyphs.TryBuildDeviceOutline(context, run, StyleOf(run), out outline))
        {
            return false;
        }

        if (!outline.IsEmpty && !outline.Bounds.IsFinite)
        {
            // The span of the outlines leaves the range of a float: the clip cannot be placed on the surface.
            HandlerGuards.ReportNonFinite(context, Opcode.PushClipGlyphs, "device bounds");
            outline = Path.Empty;
            return false;
        }

        return true;
    }
}
