// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Equations;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// Breaks a display equation that is wider than its paragraph (chapter 19 section 6.6.7, FR-MTH-190; T19.16.04): lines are filled greedily and break before
/// a binary or relation operator at the top level of the equation, and at the manual breaks of runs and boxes. The inside of a structure is never broken.
/// </summary>
internal static class MathLineBreaker
{
    /// <summary>Lays out a zone in as many lines as it needs.</summary>
    /// <param name="context">The context.</param>
    /// <param name="row">The zone.</param>
    /// <param name="availableWidth">The width of the paragraph; 0 or less keeps the zone together except at manual breaks.</param>
    /// <param name="style">The style of the zone.</param>
    /// <returns>The box, with its origin on the baseline of the first line. The lines start at one left edge.</returns>
    public static MathLayoutBox Layout(MathLayoutContext context, MathRow row, float availableWidth, MathStyleLevel style)
    {
        float indent = context.Calibration.ContinuationIndentTwips / MathTableRows.TwipsPerPoint;
        List<int> starts = GetLineStarts(row, availableWidth, indent, context.Calibration.PrefersRelationBreaks);
        if (starts.Count <= 1)
        {
            return row.ToBox();
        }

        var lines = new MathLayoutBox[starts.Count];
        float[] ascents = new float[lines.Length];
        float[] descents = new float[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = row.ToBox(starts[i], i + 1 < lines.Length ? starts[i + 1] : row.Atoms.Count);
            ascents[i] = lines[i].Ascent;
            descents[i] = lines[i].Descent;
        }

        float[] baselines = MathTableRows.GetLineBaselines(context, ascents, descents, row.Atoms[0].Size);
        var builder = new MathBoxBuilder();
        float width = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            float x = i == 0 ? 0 : row.Atoms[starts[i]].Break?.AlignAt is { } operatorIndex ? GetOperatorPosition(row, operatorIndex, starts[1], indent) : indent;
            builder.Add(lines[i], x, baselines[i]);
            width = Math.Max(width, x + lines[i].Width);
        }

        return builder.Build(width);
    }

    /// <summary>Chooses the first atoms of the lines.</summary>
    /// <param name="row">The zone.</param>
    /// <param name="availableWidth">The width of a line.</param>
    /// <param name="indent">The indent of the lines after the first.</param>
    /// <param name="prefersRelations">Whether a line breaks before its last relation rather than before a later binary operator.</param>
    /// <returns>The indexes, starting with 0.</returns>
    public static List<int> GetLineStarts(MathRow row, float availableWidth, float indent, bool prefersRelations)
    {
        List<int> starts = [0];
        IReadOnlyList<MathRowAtom> atoms = row.Atoms;
        float x = 0;
        int candidate = -1;
        bool hasRelation = false;
        for (int i = 0; i < atoms.Count; i++)
        {
            MathRowAtom atom = atoms[i];
            bool isFirst = i == starts[^1];
            if (!isFirst && atom.Break is not null)
            {
                Start(i);
                isFirst = true;
            }

            x += isFirst ? 0 : atom.Gap;
            bool isRelation = atom.Left == MathAtomClass.Rel;
            if (!isFirst && (isRelation || (atom.Left == MathAtomClass.Bin && !hasRelation)))
            {
                hasRelation = isRelation && prefersRelations;
                candidate = i;
            }

            x += atom.Box.Width;

            // A line that ends here is as wide as its last letter reaches, with the italic correction.
            float end = x + atom.Box.FullWidth - atom.Box.Width;
            if (availableWidth > 0 && end > availableWidth && candidate > starts[^1])
            {
                // What stands after the break is on the next line, where it may break again. At most a line is read twice: after the last relation there are
                // only binary operators, and the last of them is the next candidate.
                i = candidate - 1;
                Start(candidate);
            }
        }

        return starts;

        void Start(int index)
        {
            starts.Add(index);
            x = indent;
            candidate = -1;
            hasRelation = false;
        }
    }

    // m:alnAt names an operator of the first line, counted from 1.
    private static float GetOperatorPosition(MathRow row, int operatorIndex, int end, float indent)
    {
        float x = 0;
        int count = 0;
        for (int i = 0; i < end; i++)
        {
            MathRowAtom atom = row.Atoms[i];
            x += i > 0 ? atom.Gap : 0;
            if (atom.Left is MathAtomClass.Bin or MathAtomClass.Rel && ++count == operatorIndex)
            {
                return x;
            }

            x += atom.Box.Width;
        }

        return indent;
    }
}
