// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// How shaping survives hostile fonts (chapter 12 section 8, FR-LYT-153): the operation and buffer limits of chapter 12 section 8.2, PS1220
/// with the unshaped fallback, and glyph IDs a layout table should never have produced.
/// </summary>
/// <remarks>
/// <para>
/// Every stage counts its work against the limits of the <see cref="ShapingBuffer"/>: <c>Shaping.MaxOperationsFactor</c>
/// (<see cref="TextLimits.ShapingMaxOperationsFactor"/>, 1,024) operations per UTF-16 code unit of the item and at least
/// <see cref="TextLimits.ShapingMinOperations"/> (16,384), every subtable tried, rule tried and nested lookup counting one; and
/// <c>Shaping.MaxBufferFactor</c> (<see cref="TextLimits.ShapingMaxBufferFactor"/>, 32) glyphs per code unit. Contextual lookups nest
/// at most <c>Shaping.MaxNestingLevel</c> (64) levels. A stage that would pass a limit stops. <see cref="TextShaper"/> then reports PS1220
/// (<see cref="Report"/>) and shapes the item again without layout features: the characters are normalized, mapped and mirrored, take
/// their default advances, marks get zero advances and fallback positions, and default-ignorable characters are hidden; no GSUB, GPOS or
/// <c>kern</c> lookup runs, so the work is linear in the length of the item. Every cluster boundary of such a result is unsafe to break
/// (<see cref="SafeToBreak.MarkAll"/>).
/// </para>
/// <para>
/// A GSUB lookup can name any glyph ID, also one the face does not have. Such a glyph would have no advance, outline or class, so
/// <see cref="RepairGlyphIds"/> replaces it with <c>.notdef</c> (glyph 0) before positioning and reports PS1202 once per face.
/// </para>
/// </remarks>
internal static class ShapingLimits
{
    /// <summary>Reports PS1220 for an item whose shaping passed a limit, to the reporter of the face's load.</summary>
    /// <param name="face">The face.</param>
    /// <param name="buffer">The buffer that passed the limit.</param>
    public static void Report(FontFace face, ShapingBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(buffer);
        face.ReportShapingLimitExceeded(buffer.BufferLimitExceeded);
    }

    /// <summary>Replaces every glyph ID that is not less than the glyph count of the face with <c>.notdef</c> (glyph 0), reporting PS1202.</summary>
    /// <param name="buffer">The buffer after substitution.</param>
    /// <param name="face">The face.</param>
    /// <returns>The number of glyphs replaced.</returns>
    public static int RepairGlyphIds(ShapingBuffer buffer, FontFace face)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        int glyphCount = face.GlyphCount;
        int repaired = 0;
        foreach (ref GlyphInfo info in buffer.Info)
        {
            if (info.GlyphId < glyphCount)
            {
                continue;
            }

            info.GlyphId = 0;
            repaired++;
        }

        if (repaired > 0)
        {
            face.ReportLayoutFault("GSUB", "A substitution produced a glyph ID that is not less than the glyph count; .notdef is used instead.");
        }

        return repaired;
    }
}
