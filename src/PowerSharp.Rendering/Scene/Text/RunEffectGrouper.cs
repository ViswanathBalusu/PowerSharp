// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Neighboring runs of a line with the same effects, which are drawn into one layer (FR-SCN-143).</summary>
/// <param name="End">The index behind the last run.</param>
/// <param name="Effects">The effects, or <see langword="null"/> when the runs have none and need no layer.</param>
/// <param name="WidestOutline">The widest outline of the runs, which reaches beyond the glyphs.</param>
internal readonly record struct RunEffectGroup(int End, EffectProperties? Effects, LineProperties? WidestOutline);

/// <summary>Finds the runs that share a layer of effects.</summary>
internal static class RunEffectGrouper
{
    /// <summary>Gets the group that starts at a run.</summary>
    /// <param name="runs">The runs of the layout, line by line.</param>
    /// <param name="start">The index of the first run.</param>
    /// <param name="paints">What the style keys of the runs stand for.</param>
    internal static RunEffectGroup GetGroup(IReadOnlyList<PositionedGlyphRun> runs, int start, IReadOnlyList<TextPaintSource> paints)
    {
        EffectProperties? effects = TextEffectEmitter.Get(paints[runs[start].Style.StyleKey].Run);
        LineProperties? widest = null;
        int end = start;
        for (; end < runs.Count && runs[end].LineIndex == runs[start].LineIndex; end++)
        {
            EffectiveRunProperties run = paints[runs[end].Style.StyleKey].Run;
            if (end > start && !Equals(TextEffectEmitter.Get(run), effects))
            {
                break;
            }

            widest = GetWider(widest, run.Outline);
        }

        return new RunEffectGroup(end, effects, widest);
    }

    /// <summary>Gets the wider one of two outlines.</summary>
    internal static LineProperties? GetWider(LineProperties? first, LineProperties? second)
    {
        return second is not null && (first is null || (second.Width ?? default) > (first.Width ?? default)) ? second : first;
    }
}
