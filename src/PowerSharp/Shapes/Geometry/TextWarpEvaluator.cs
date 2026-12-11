// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Evaluates a preset text warp (ECMA-376 Part 1 section 20.1.10.76, <c>presetTextWarpDefinitions.xml</c>; spec 09 section 4.9,
/// FR-SHP-150 to FR-SHP-152) with the pipeline of preset geometry: the built-in guides from the size of the text box, the adjust
/// values, the guides, then the envelope paths and the handles.
/// </summary>
/// <remarks>
/// A warp is compiled by the same generator as a preset shape (FR-SHP-150), so its adjust values, guides, handles and paths are
/// those of <see cref="GuideProgram"/> and <see cref="GeometryBody"/>, cached per warp for the life of the process. The adjust
/// values follow FR-SHP-083 and FR-SHP-084 as <see cref="GeometryEvaluator.Evaluate"/> does: a declared value overrides the default
/// of the same name (the last declaration of a name wins), unknown names are ignored, and a value out of the range of the handle
/// is limited only by the pin guides of the definition. <see cref="PresetTextWarp.Unknown"/> is treated as
/// <see cref="PresetTextWarp.NoShape"/> (FR-SHP-153), which has no envelope.
/// </remarks>
internal static class TextWarpEvaluator
{
    /// <summary>Evaluates a text warp for a text box size.</summary>
    /// <param name="warp">The preset text warp.</param>
    /// <param name="adjustments">The declared adjust values.</param>
    /// <param name="width">The width of the text box in EMU.</param>
    /// <param name="height">The height of the text box in EMU.</param>
    /// <param name="context">Where diagnostics go and the limits.</param>
    /// <returns>The evaluated warp.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="adjustments"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warp"/> is not a member of <see cref="PresetTextWarp"/>.</exception>
    internal static EvaluatedTextWarp Evaluate(
        PresetTextWarp warp,
        IReadOnlyList<GeometryGuide> adjustments,
        double width,
        double height,
        in GeometryEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(adjustments);
        if ((uint)warp > (uint)PresetTextWarp.Unknown)
        {
            throw new ArgumentOutOfRangeException(nameof(warp), warp, "Not a preset text warp.");
        }

        EvaluatedGeometry geometry = GeometryEvaluator.EvaluateDefinition(
            GuideProgram.ForTextWarp(warp),
            GeometryBody.ForTextWarp(warp),
            width,
            height,
            adjustments,
            context);
        return new EvaluatedTextWarp(warp, geometry);
    }
}
