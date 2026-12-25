// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>Which side of the shape a guide of the model is measured against, besides the shorter one.</summary>
internal enum AdjustScale : byte
{
    /// <summary>The binary value and the guide are fractions of the same side.</summary>
    None = 0,

    /// <summary>The binary value is a fraction of the width, the guide one of the shorter side.</summary>
    Width = 1,

    /// <summary>The binary value is a fraction of the height, the guide one of the shorter side.</summary>
    Height = 2,
}

/// <summary>How one guide of the model follows from the adjust values.</summary>
internal enum AdjustTransform : byte
{
    /// <summary>(factor × value + offset) / 21600.</summary>
    Linear = 0,

    /// <summary>A constant of the model: the binary format has no handle for it.</summary>
    Constant = 1,

    /// <summary>The thickness of a curved arrow: (2 × value 2 − value 1 − 21600) / 21600.</summary>
    Curve = 2,

    /// <summary>An angle of 16.16 degrees on the circle, turned to the angle at the ellipse of the shape.</summary>
    Turn = 3,
}

/// <summary>One guide of a preset.</summary>
/// <param name="Transform">The transform.</param>
/// <param name="Adjust">The number of the adjust value, from 1; 0 for a constant.</param>
/// <param name="Factor">The factor of the adjust value.</param>
/// <param name="Offset">The offset in shape units, or the constant.</param>
/// <param name="Scale">The side that the binary value is measured against.</param>
internal readonly record struct AdjustGuide(AdjustTransform Transform, byte Adjust, sbyte Factor, int Offset, AdjustScale Scale);

/// <summary>The adjust values of one shape type.</summary>
/// <param name="Defaults">The value of each adjust value that the file does not state, in shape units or 16.16 degrees.</param>
/// <param name="Guides">The guides of the model in their order, <c>adj</c> or <c>adj1</c> onwards.</param>
internal sealed record AdjustRow(int[] Defaults, AdjustGuide[] Guides);

/// <summary>
/// Converts the adjust values of the binary format, 0 to 21600 shape units or 16.16 degrees, to the guides of the preset geometries and text
/// warps (SR-PPT-040, T22.10.02). Every row was measured on shapes that PowerPoint converted from PPT to PPTX; the research note
/// docs/research/ppt-adjust-values.md tells how, and the tests repeat the measured values.
/// </summary>
internal static class AdjustValueMap
{
    private const double ShapeUnits = 21600;
    private const double Ratio = 100_000;
    private const long MaxGuide = int.MaxValue;
    private const long FullCircle = 21_600_000;

    private static readonly Dictionary<ushort, AdjustRow> s_rows = new()
    {
        [2] = new([3600], [Linear(1, 1, 0)]),
        [5] = new([10800], [Linear(1, 1, 0)]),
        [7] = new([5400], [Linear(1, 1, 0, AdjustScale.Width)]),
        [9] = new([5400], [Linear(1, 1, 0, AdjustScale.Width), Constant(115470)]),
        [10] = new([6326], [Linear(1, 1, 0)]),
        [11] = new([5400], [Linear(1, 1, 0)]),
        [13] = new([16200, 5400], [Linear(2, -2, 21600), Linear(1, -1, 21600, AdjustScale.Width)]),
        [14] = new([16200, 5400], [Linear(2, -2, 21600), Linear(1, -1, 21600, AdjustScale.Width)]),
        [15] = new([16200], [Linear(1, -1, 21600, AdjustScale.Width)]),
        [16] = new([5400], [Linear(1, 1, 0)]),
        [17] = new([1800], [Linear(1, 1, -10800), Constant(66667), Constant(16667)]),
        [18] = new([2700], [Linear(1, -1, 10800)]),
        [21] = new([3600], [Linear(1, 1, 0)]),
        [22] = new([5400], [Linear(1, 1, 0, AdjustScale.Height)]),
        [34] = new([10800], [Linear(1, 1, 0)]),
        [35] = new([10800, 10800], [Linear(1, 1, 0), Linear(2, 1, 0)]),
        [36] = new([10800, 10800, 10800], [Linear(1, 1, 0), Linear(2, 1, 0), Linear(3, 1, 0)]),
        [38] = new([0], [Linear(1, 1, 0)]),
        [39] = new([0, 0], [Linear(1, 1, 0), Linear(2, 1, 0)]),
        [40] = new([0, 0, 0], [Linear(1, 1, 0), Linear(2, 1, 0), Linear(3, 1, 0)]),
        [41] = new([-8280, 24300, -1800, 4050], [Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [42] = new([-10080, 24300, -3600, 4050, -1800, 4050], [Linear(6, 1, 0), Linear(5, 1, 0), Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [43] = new([23400, 24400, 25200, 21600, 25200, 4050, 23400, 4050], [Linear(8, 1, 0), Linear(7, 1, 0), Linear(6, 1, 0), Linear(5, 1, 0), Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [44] = new([-8280, 24300, -1800, 4050], [Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [45] = new([-10080, 24300, -3600, 4050, -1800, 4050], [Linear(6, 1, 0), Linear(5, 1, 0), Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [46] = new([23400, 24400, 25200, 21600, 25200, 4050, 23400, 4050], [Linear(8, 1, 0), Linear(7, 1, 0), Linear(6, 1, 0), Linear(5, 1, 0), Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [47] = new([-8280, 24300, -1800, 4050], [Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [48] = new([-10080, 24300, -3600, 4050, -1800, 4050], [Linear(6, 1, 0), Linear(5, 1, 0), Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [49] = new([23400, 24400, 25200, 21600, 25200, 4050, 23400, 4050], [Linear(8, 1, 0), Linear(7, 1, 0), Linear(6, 1, 0), Linear(5, 1, 0), Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [50] = new([-8280, 24300, -1800, 4050], [Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [51] = new([-10080, 24300, -3600, 4050, -1800, 4050], [Linear(6, 1, 0), Linear(5, 1, 0), Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [52] = new([23400, 24400, 25200, 21600, 25200, 4050, 23400, 4050], [Linear(8, 1, 0), Linear(7, 1, 0), Linear(6, 1, 0), Linear(5, 1, 0), Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [53] = new([5400, 2700], [Linear(2, 1, 0), Linear(1, -2, 21600)]),
        [54] = new([5400, 18900], [Linear(2, -1, 21600), Linear(1, -2, 21600)]),
        [55] = new([16200], [Linear(1, -1, 21600, AdjustScale.Width)]),
        [58] = new([2538], [Linear(1, -1, 10800)]),
        [59] = new([2700], [Linear(1, -1, 10800)]),
        [60] = new([2700], [Linear(1, -1, 10800)]),
        [61] = new([1350, 25920], [Linear(1, 1, -10800), Linear(2, 1, -10800)]),
        [62] = new([1350, 25920], [Linear(1, 1, -10800), Linear(2, 1, -10800), Constant(16667)]),
        [63] = new([1350, 25920], [Linear(1, 1, -10800), Linear(2, 1, -10800)]),
        [64] = new([2809, 10800], [Linear(1, 1, 0), Linear(2, 1, -10800)]),
        [65] = new([18900], [Linear(1, -1, 21600)]),
        [66] = new([5400, 5400], [Linear(2, -2, 21600), Linear(1, 1, 0, AdjustScale.Width)]),
        [67] = new([16200, 5400], [Linear(2, -2, 21600), Linear(1, -1, 21600, AdjustScale.Height)]),
        [68] = new([5400, 5400], [Linear(2, -2, 21600), Linear(1, 1, 0, AdjustScale.Height)]),
        [69] = new([4320, 5400], [Linear(2, -2, 21600), Linear(1, 1, 0, AdjustScale.Width)]),
        [70] = new([5400, 4320], [Linear(1, -2, 21600), Linear(2, 1, 0, AdjustScale.Height)]),
        [77] = new([7200, 5400, 3600, 8100], [Linear(4, -2, 21600, AdjustScale.Height), Linear(2, -1, 10800, AdjustScale.Height), Linear(3, 1, 0, AdjustScale.Width), Linear(1, -1, 21600)]),
        [78] = new([14400, 5400, 18000, 8100], [Linear(4, -2, 21600, AdjustScale.Height), Linear(2, -1, 10800, AdjustScale.Height), Linear(3, -1, 21600, AdjustScale.Width), Linear(1, 1, 0)]),
        [79] = new([7200, 5400, 3600, 8100], [Linear(4, -2, 21600, AdjustScale.Width), Linear(2, -1, 10800, AdjustScale.Width), Linear(3, 1, 0, AdjustScale.Height), Linear(1, -1, 21600)]),
        [80] = new([14400, 5400, 18000, 8100], [Linear(4, -2, 21600, AdjustScale.Width), Linear(2, -1, 10800, AdjustScale.Width), Linear(3, -1, 21600, AdjustScale.Height), Linear(1, 1, 0)]),
        [81] = new([5400, 5400, 2700, 8100], [Linear(4, -2, 21600, AdjustScale.Height), Linear(2, -1, 10800, AdjustScale.Height), Linear(3, 1, 0, AdjustScale.Width), Linear(1, -2, 21600)]),
        [82] = new([5400, 5400, 2700, 8100], [Linear(4, -2, 21600, AdjustScale.Width), Linear(2, -1, 10800, AdjustScale.Width), Linear(3, 1, 0, AdjustScale.Height), Linear(1, -2, 21600)]),
        [84] = new([2700], [Linear(1, 1, 0)]),
        [85] = new([1800], [Linear(1, 1, 0, AdjustScale.Height)]),
        [86] = new([1800], [Linear(1, 1, 0, AdjustScale.Height)]),
        [87] = new([1800, 10800], [Linear(1, 1, 0, AdjustScale.Height), Linear(2, 1, 0)]),
        [88] = new([1800, 10800], [Linear(1, 1, 0, AdjustScale.Height), Linear(2, 1, 0)]),
        [92] = new([2700], [Linear(1, -1, 10800)]),
        [94] = new([16200, 5400], [Linear(2, -2, 21600), Linear(1, -1, 21600, AdjustScale.Width)]),
        [96] = new([17520], [Linear(1, 1, -16515)]),
        [97] = new([2700], [Linear(1, 1, 0)]),
        [98] = new([2700], [Linear(1, 1, 0)]),
        [102] = new([12960, 19440, 14400], [Curve(AdjustScale.Height), Linear(1, -1, 21600, AdjustScale.Height), Linear(3, -1, 21600, AdjustScale.Width)]),
        [103] = new([12960, 19440, 7200], [Curve(AdjustScale.Height), Linear(1, -1, 21600, AdjustScale.Height), Linear(3, 1, 0, AdjustScale.Width)]),
        [104] = new([12960, 19440, 7200], [Curve(AdjustScale.Width), Linear(1, -1, 21600, AdjustScale.Width), Linear(3, 1, 0, AdjustScale.Height)]),
        [105] = new([12960, 19440, 14400], [Curve(AdjustScale.Width), Linear(1, -1, 21600, AdjustScale.Width), Linear(3, -1, 21600, AdjustScale.Height)]),
        [106] = new([1350, 25920], [Linear(1, 1, -10800), Linear(2, 1, -10800)]),
        [107] = new([5400, 5400, 18900], [Linear(2, 1, 0), Linear(1, -2, 21600), Linear(3, -1, 21600)]),
        [108] = new([5400, 16200, 2700], [Linear(2, -1, 21600), Linear(1, -2, 21600), Linear(3, 1, 0)]),
        [136] = new([10800], [Linear(1, 1, 0)]),
        [137] = new([4800], [Linear(1, 1, 0)]),
        [138] = new([10800], [Linear(1, 1, 0)]),
        [139] = new([10800], [Linear(1, 1, 0)]),
        [140] = new([5400], [Linear(1, 1, 0)]),
        [141] = new([16200], [Linear(1, 1, 0)]),
        [142] = new([13500], [Linear(1, 1, 0)]),
        [143] = new([13500], [Linear(1, 1, 0)]),
        [144] = new([-11796480], [Turn()]),
        [145] = new([0], [Turn()]),
        [146] = new([-11730944], [Turn()]),
        [147] = new([11796480], [Turn()]),
        [148] = new([-11796480, 5400], [Turn(), Linear(2, 2, 0)]),
        [149] = new([0, 5400], [Turn(), Linear(2, 2, 0)]),
        [150] = new([-11730944, 5400], [Turn(), Linear(2, 2, 0)]),
        [151] = new([11796480, 5400], [Turn(), Linear(2, 2, 0)]),
        [152] = new([9931], [Linear(1, 1, 0)]),
        [153] = new([9391], [Linear(1, 1, 0)]),
        [154] = new([9600], [Linear(1, 1, 0)]),
        [155] = new([9600], [Linear(1, 1, 0)]),
        [156] = new([2809, 10800], [Linear(1, 1, 0), Linear(2, 1, -10800)]),
        [157] = new([2809, 10800], [Linear(1, 1, 0), Linear(2, 1, -10800)]),
        [158] = new([1404, 10800], [Linear(1, 1, 0), Linear(2, 1, -10800)]),
        [159] = new([1404, 10800], [Linear(1, 1, 0), Linear(2, 1, -10800)]),
        [160] = new([2945], [Linear(1, 1, 0)]),
        [161] = new([4050], [Linear(1, 1, 0)]),
        [162] = new([14706], [Linear(1, 1, 0)]),
        [163] = new([11475], [Linear(1, 1, 0)]),
        [164] = new([6894], [Linear(1, 1, 0)]),
        [165] = new([10125], [Linear(1, 1, 0)]),
        [166] = new([6054], [Linear(1, 1, 0)]),
        [167] = new([6054], [Linear(1, 1, 0)]),
        [168] = new([7200], [Linear(1, 1, 0)]),
        [169] = new([7200], [Linear(1, 1, 0)]),
        [170] = new([7200], [Linear(1, 1, 0)]),
        [171] = new([7200], [Linear(1, 1, 0)]),
        [172] = new([12000], [Linear(1, 1, 0)]),
        [173] = new([9600], [Linear(1, 1, 0)]),
        [174] = new([18514], [Linear(1, 1, 0)]),
        [175] = new([3086], [Linear(1, 1, 0)]),
        [178] = new([-1800, 24300, -1800, 4050], [Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [179] = new([-1800, 24300, -1800, 4050], [Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [180] = new([-1800, 24300, -1800, 4050], [Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [181] = new([-1800, 24300, -1800, 4050], [Linear(4, 1, 0), Linear(3, 1, 0), Linear(2, 1, 0), Linear(1, 1, 0)]),
        [183] = new([5400], [Linear(1, 1, 0)]),
        [184] = new([10800], [Linear(1, 1, 0)]),
        [185] = new([3600], [Linear(1, 1, 0)]),
        [186] = new([1800], [Linear(1, 1, 0)]),
        [187] = new([8100], [Linear(1, -1, 10800)]),
        [188] = new([1404, 10800], [Linear(1, 1, 0), Linear(2, 1, -10800)]),
    };

    /// <summary>The shape types that have a row.</summary>
    internal static IReadOnlyCollection<ushort> ShapeTypes => s_rows.Keys;

    /// <summary>Finds the row of a shape type.</summary>
    /// <param name="shapeType">The value of <c>MSOSPT</c>.</param>
    /// <param name="row">The row.</param>
    /// <returns><see langword="false"/> when the shape type has no adjust value that the model has a guide for.</returns>
    internal static bool TryGet(ushort shapeType, out AdjustRow row)
    {
        return s_rows.TryGetValue(shapeType, out row!);
    }

    /// <summary>Converts the adjust values of a shape to the guides of its preset.</summary>
    /// <param name="shapeType">The value of <c>MSOSPT</c>.</param>
    /// <param name="adjust">Gives the stored adjust value with a number from 1, or <see langword="null"/>.</param>
    /// <param name="width">The width of the shape, in any unit.</param>
    /// <param name="height">The height of the shape, in the same unit.</param>
    /// <returns>The values of the guides, or an empty array for a shape type without a row.</returns>
    internal static long[] Convert(ushort shapeType, Func<int, int?> adjust, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(adjust);
        if (!TryGet(shapeType, out AdjustRow? row))
        {
            return [];
        }

        long[] values = new long[row.Guides.Length];
        for (int i = 0; i < values.Length; i++)
        {
            AdjustGuide guide = row.Guides[i];
            values[i] = guide.Transform switch
            {
                AdjustTransform.Constant => guide.Offset,
                AdjustTransform.Turn => ToEllipseAngle(Value(row, adjust, 1), width, height),
                AdjustTransform.Curve => Round(((2d * Value(row, adjust, 2)) - Value(row, adjust, 1) - ShapeUnits) * Ratio / ShapeUnits * ScaleOf(guide.Scale, width, height)),
                _ => Round((((double)guide.Factor * Value(row, adjust, guide.Adjust)) + guide.Offset) * Ratio / ShapeUnits * ScaleOf(guide.Scale, width, height)),
            };
        }

        return values;
    }

    /// <summary>Makes the guides of a preset from their values.</summary>
    /// <param name="shapeType">The value of <c>MSOSPT</c>.</param>
    /// <param name="values">The values that <see cref="Convert"/> gives.</param>
    /// <returns>The guides: <c>adj</c> for one, <c>adj1</c> onwards for more, with the names that three presets have instead.</returns>
    internal static GeometryGuide[] ToGuides(ushort shapeType, long[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var guides = new GeometryGuide[values.Length];
        for (int i = 0; i < guides.Length; i++)
        {
            string name = shapeType switch
            {
                9 => i == 0 ? "adj" : "vf",
                34 or 38 => "adj1",
                _ => values.Length == 1 ? "adj" : "adj" + (i + 1).ToString(CultureInfo.InvariantCulture),
            };
            guides[i] = new GeometryGuide(name, new GuideFormula(GuideOperator.Value, GeometryValue.Of(values[i]), null, null));
        }

        return guides;
    }
    /// <summary>Finds the adjust values that give a shape type the guides of a preset, for the writer: the inverse of <see cref="Convert"/>.</summary>
    /// <param name="shapeType">The shape type.</param>
    /// <param name="guides">The value of each guide of the preset, by the names of <see cref="ToGuides"/>.</param>
    /// <param name="width">The width of the shape in EMU.</param>
    /// <param name="height">The height of the shape in EMU.</param>
    /// <param name="values">Receives the adjust values, or <see langword="null"/> for one that has its default.</param>
    /// <returns><see langword="false"/> when no adjust values give the guides within the precision of the format, so that the shape needs a geometry of its own.</returns>
    internal static bool TryInvert(ushort shapeType, Func<string, long> guides, double width, double height, out int?[] values)
    {
        ArgumentNullException.ThrowIfNull(guides);
        values = [];
        if (!TryGet(shapeType, out AdjustRow? row))
        {
            return true;
        }

        GeometryGuide[] names = ToGuides(shapeType, new long[row.Guides.Length]);
        long[] wanted = new long[names.Length];
        int?[] found = new int?[row.Defaults.Length];
        double[] steps = new double[names.Length];
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < names.Length; i++)
            {
                AdjustGuide guide = row.Guides[i];
                wanted[i] = guides(names[i].Name);
                steps[i] = Ratio / ShapeUnits * ScaleOf(guide.Scale, width, height);
                double source = wanted[i] / steps[i];
                switch (guide.Transform)
                {
                    case AdjustTransform.Linear when pass == 0:
                        found[guide.Adjust - 1] ??= ToAdjust((source - guide.Offset) / guide.Factor);
                        break;
                    case AdjustTransform.Curve when pass == 1:
                        found[1] ??= ToAdjust((source + (found[0] ?? row.Defaults[0]) + ShapeUnits) / 2);
                        break;
                    case AdjustTransform.Turn when pass == 0:
                        found[0] ??= FromEllipseAngle(wanted[i], width, height);
                        break;
                    default:
                        break;
                }
            }
        }

        long[] given = Convert(shapeType, number => found[number - 1], width, height);
        for (int i = 0; i < given.Length; i++)
        {
            // An adjust value is a whole number, so a guide is met within one step of it.
            double tolerance = row.Guides[i].Transform == AdjustTransform.Turn ? 2 : Math.Max(1, steps[i] + 1);
            double distance = Math.Abs((double)given[i] - wanted[i]);
            if (row.Guides[i].Transform == AdjustTransform.Turn)
            {
                distance = Math.Min(distance, FullCircle - distance);
            }

            if (distance > tolerance)
            {
                return false;
            }
        }

        for (int i = 0; i < found.Length; i++)
        {
            found[i] = found[i] == row.Defaults[i] ? null : found[i];
        }

        values = found;
        return true;
    }

    private static int ToAdjust(double value)
    {
        return (int)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);
    }

    private static int FromEllipseAngle(long units, double width, double height)
    {
        double degrees = units / (double)Angle.UnitsPerDegree;
        if (width > 0 && height > 0 && width != height)
        {
            (double sin, double cos) = DeterministicMath.SinCos(degrees * Math.PI / 180);
            degrees = DeterministicMath.Atan2(sin / height, cos / width) * 180 / Math.PI;
        }

        return ToAdjust(degrees * 65536);
    }

    private static int Value(AdjustRow row, Func<int, int?> adjust, int number)
    {
        return adjust(number) ?? row.Defaults[number - 1];
    }

    private static double ScaleOf(AdjustScale scale, double width, double height)
    {
        double shorter = Math.Min(width, height);
        if (scale == AdjustScale.None || shorter <= 0)
        {
            return 1;
        }

        return (scale == AdjustScale.Width ? width : height) / shorter;
    }

    // The binary angle belongs to the circle that the shape stretches to its ellipse; the guide is the angle of the point as it is drawn.
    private static long ToEllipseAngle(int fixedDegrees, double width, double height)
    {
        double degrees = fixedDegrees / 65536d;
        if (width > 0 && height > 0 && width != height)
        {
            (double sin, double cos) = DeterministicMath.SinCos(degrees * Math.PI / 180);
            degrees = DeterministicMath.Atan2(sin * height, cos * width) * 180 / Math.PI;
        }

        long units = Round(degrees * Angle.UnitsPerDegree);
        return ((units % FullCircle) + FullCircle) % FullCircle;
    }

    private static long Round(double value)
    {
        return (long)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), -MaxGuide, MaxGuide);
    }

    private static AdjustGuide Linear(byte adjust, sbyte factor, int offset, AdjustScale scale = AdjustScale.None)
    {
        return new AdjustGuide(AdjustTransform.Linear, adjust, factor, offset, scale);
    }

    private static AdjustGuide Constant(int value)
    {
        return new AdjustGuide(AdjustTransform.Constant, 0, 0, value, AdjustScale.None);
    }

    private static AdjustGuide Curve(AdjustScale scale)
    {
        return new AdjustGuide(AdjustTransform.Curve, 1, 0, 0, scale);
    }

    private static AdjustGuide Turn()
    {
        return new AdjustGuide(AdjustTransform.Turn, 1, 0, 0, AdjustScale.None);
    }
}
