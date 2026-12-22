// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Equations;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>Places the rows of a matrix, an equation array or a broken equation (chapter 19 section 6.6.5).</summary>
internal static class MathTableRows
{
    /// <summary>The number of twips in a point.</summary>
    public const float TwipsPerPoint = 20;

    /// <summary>Gets the height of a line of the math font at a size, with its line gap.</summary>
    /// <param name="context">The context.</param>
    /// <param name="size">The font size.</param>
    /// <returns>The distance between the baselines of two plain rows.</returns>
    public static float GetLineHeight(MathLayoutContext context, float size)
    {
        if ((context.Math?.Face ?? context.Font.TextFace) is not { } face)
        {
            return 1.2f * size;
        }

        FontMetrics metrics = face.Metrics;
        float height = metrics.Ascender - metrics.Descender + metrics.LineGap;
        return height > 0 ? height * size / face.UnitsPerEm : 1.2f * size;
    }

    /// <summary>Gets the ascent, with the line gap, and the descent of a line of the math font at a size.</summary>
    /// <param name="context">The context.</param>
    /// <param name="size">The font size.</param>
    /// <returns>The distances from the baseline; 0 without a font.</returns>
    public static (float Ascent, float Descent) GetLineExtent(MathLayoutContext context, float size)
    {
        if ((context.Math?.Face ?? context.Font.TextFace) is not { } face)
        {
            return (0, 0);
        }

        return (Math.Max(0, (float)face.Metrics.Ascender + face.Metrics.LineGap) * size / face.UnitsPerEm, Math.Max(0, -(float)face.Metrics.Descender) * size / face.UnitsPerEm);
    }

    /// <summary>Gets the baselines of rows, measured down from the first one.</summary>
    /// <param name="context">The context.</param>
    /// <param name="ascents">The ascent of each row.</param>
    /// <param name="descents">The descent of each row.</param>
    /// <param name="rule">The row spacing rule.</param>
    /// <param name="spacing">The value of the rule: twips for <see cref="MathSpacingRule.Exactly"/>, half lines for <see cref="MathSpacingRule.Multiple"/>.</param>
    /// <param name="size">The font size.</param>
    /// <returns>The baselines.</returns>
    public static float[] GetBaselines(MathLayoutContext context, float[] ascents, float[] descents, MathSpacingRule rule, int spacing, float size)
    {
        float line = GetLineHeight(context, size);
        float pitch = !context.Calibration.AppliesSpacingRules ? line : rule switch
        {
            MathSpacingRule.OneAndHalf => 1.5f * line,
            MathSpacingRule.Double => 2 * line,
            MathSpacingRule.Exactly => Math.Max(0, spacing) / TwipsPerPoint,
            MathSpacingRule.Multiple => Math.Max(0, spacing) * line / 2,
            _ => line,
        };
        MathConstant between = context.Calibration.TableRowsKeepStackGap ? MathConstant.StackDisplayStyleGapMin : MathConstant.MathLeading;
        float gap = context.Get(between, size);
        float[] baselines = new float[ascents.Length];
        for (int i = 1; i < baselines.Length; i++)
        {
            baselines[i] = baselines[i - 1] + Math.Max(pitch, descents[i - 1] + gap + ascents[i]);
        }

        return baselines;
    }

    /// <summary>Gets the baselines of the lines of a broken equation, which are spaced like lines of text.</summary>
    /// <param name="context">The context.</param>
    /// <param name="ascents">The ascent of each line.</param>
    /// <param name="descents">The descent of each line.</param>
    /// <param name="size">The font size.</param>
    /// <returns>The baselines, measured down from the first one.</returns>
    public static float[] GetLineBaselines(MathLayoutContext context, float[] ascents, float[] descents, float size)
    {
        (float ascent, float descent) = context.Calibration.AddsLeadingToEquations ? GetLineExtent(context, size) : (0, 0);
        float leading = context.Get(MathConstant.MathLeading, size);
        float[] baselines = new float[ascents.Length];
        for (int i = 1; i < baselines.Length; i++)
        {
            baselines[i] = baselines[i - 1] + Math.Max(descent, descents[i - 1]) + Math.Max(ascent, ascents[i] + leading);
        }

        return baselines;
    }

    /// <summary>Gets how far to lower the first baseline so that the table stands on its baseline.</summary>
    /// <param name="context">The context.</param>
    /// <param name="ascents">The ascent of each row.</param>
    /// <param name="descents">The descent of each row.</param>
    /// <param name="baselines">The baselines.</param>
    /// <param name="alignment">The part of the table on the baseline: the first row, the middle on the axis, or the last row.</param>
    /// <param name="size">The font size.</param>
    /// <returns>The distance, negative to raise the rows.</returns>
    public static float GetShift(MathLayoutContext context, float[] ascents, float[] descents, float[] baselines, MathVerticalAlignment alignment, float size)
    {
        return alignment switch
        {
            _ when baselines.Length == 0 => 0,
            MathVerticalAlignment.Top => 0,
            MathVerticalAlignment.Bottom => -baselines[^1],
            _ => ((ascents[0] - baselines[^1] - descents[^1]) / 2) - context.Get(MathConstant.AxisHeight, size),
        };
    }
}
