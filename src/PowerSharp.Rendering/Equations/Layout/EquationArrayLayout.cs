// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Equations;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// Lays out equation arrays (chapter 19 section 6.6.5, FR-MTH-191; T19.16.02). The alignment points of the rows stand under one another: the part before
/// the first one ends there, the next part begins there, and so on in turns. Rows without alignment points are centered.
/// </summary>
internal static class EquationArrayLayout
{
    /// <summary>The most alignment points of a row that are told apart; further ones are kept where they fall.</summary>
    public const int MaxAlignmentPoints = 256;

    /// <summary>Lays out an equation array.</summary>
    /// <param name="context">The context.</param>
    /// <param name="array">The array.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox Layout(MathLayoutContext context, MathEquationArray array, MathStyleLevel style)
    {
        IReadOnlyList<MathArgument> arguments = array.Rows;
        float size = context.SizeOf(array, style);
        var rows = new List<Part>[arguments.Count];
        float[] ascents = new float[rows.Length];
        float[] descents = new float[rows.Length];
        var widths = new List<float>();
        for (int i = 0; i < rows.Length; i++)
        {
            MathArgument argument = arguments[i];
            MathStyleLevel rowStyle = context.StyleOf(argument, style, context.CellRole);
            var row = MathRow.Create(context, argument.Nodes, rowStyle, hasMarks: true);
            MathLayoutBox whole = row.ToBox();
            ascents[i] = whole.Ascent;
            descents[i] = whole.Descent;
            rows[i] = Split(row, context.Calibration.AlignsAtMarkedRuns);
            for (int k = 0; k < rows[i].Count; k++)
            {
                if (k == widths.Count)
                {
                    widths.Add(0);
                }

                widths[k] = Math.Max(widths[k], rows[i][k].Width);
            }
        }

        // Without an alignment point there is one column, whose rows are centered.
        bool isCentered = widths.Count <= 1;
        float total = 0;
        foreach (float width in widths)
        {
            total += width;
        }

        float[] baselines = MathTableRows.GetBaselines(context, ascents, descents, array.EffectiveRowSpacingRule, array.EffectiveRowSpacing, size);
        float shift = MathTableRows.GetShift(context, ascents, descents, baselines, array.EffectiveBaseJustification, size);
        var builder = new MathBoxBuilder();
        for (int i = 0; i < rows.Length; i++)
        {
            float x = 0;
            for (int k = 0; k < rows[i].Count; k++)
            {
                Part part = rows[i][k];
                float free = widths[k] - part.Width;
                float indent = isCentered ? free / 2 : k % 2 == 0 ? free : 0;
                builder.Add(part.Box, x + indent, shift + baselines[i]);
                x += widths[k];
            }
        }

        return builder.Build(total);
    }

    // The parts of a row between its alignment points. The space before an alignment point belongs to the part before it.
    private static List<Part> Split(MathRow row, bool alignsAtMarkedRuns)
    {
        var parts = new List<Part>();
        IReadOnlyList<MathRowAtom> atoms = row.Atoms;
        int start = 0;
        for (int i = 0; i <= atoms.Count; i++)
        {
            int marks = i == atoms.Count ? row.TrailingMarks : atoms[i].Marks;
            marks = Math.Max(marks, i < atoms.Count && alignsAtMarkedRuns && atoms[i].IsAligned ? 1 : 0);
            for (int k = 0; k < marks && parts.Count < MaxAlignmentPoints; k++)
            {
                MathLayoutBox box = row.ToBox(start, i);
                float after = i > start && i < atoms.Count ? atoms[i].Gap : 0;
                parts.Add(new Part(box, box.Width + after));
                start = i;
            }
        }

        MathLayoutBox last = row.ToBox(start, atoms.Count);
        parts.Add(new Part(last, last.FullWidth));
        return parts;
    }

    private readonly record struct Part(MathLayoutBox Box, float Width);
}
