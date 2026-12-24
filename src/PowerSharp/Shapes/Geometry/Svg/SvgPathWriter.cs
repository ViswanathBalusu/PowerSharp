// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// The options of the export of geometry as SVG path data (<see cref="SvgPathWriter"/>, T09.22.03, FR-SHP-166): the unit of the coordinates
/// and the number of fractional digits.
/// </summary>
/// <remarks>
/// The defaults are points and three fractional digits, which keeps every coordinate of a shape within 0.0005 pt of its value. The record
/// is immutable; a property rejects an invalid value when it is set.
/// How the paths of an <c>a:custGeom</c> or <c>a:prstGeom</c> (ECMA-376 Part 1, section 20.1.9) are written as SVG path data.
/// </remarks>
public sealed record SvgPathExportOptions
{
    /// <summary>The default for <see cref="Decimals"/>.</summary>
    public const int DefaultDecimals = 3;

    /// <summary>The most fractional digits <see cref="Decimals"/> accepts.</summary>
    public const int MaxDecimals = 15;

    /// <summary>Gets the options with the defaults: points, <see cref="DefaultDecimals"/> fractional digits.</summary>
    public static SvgPathExportOptions Default { get; } = new();

    /// <summary>
    /// Gets the unit of the coordinates: one SVG user unit is one of these. The default is <see cref="LengthUnit.Point"/>. A viewBox of the
    /// exported path is the size of the shape in the same unit (<c>0 0 width height</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a <see cref="LengthUnit"/>.</exception>
    public LengthUnit Unit
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The unit is not a LengthUnit.");
            }

            field = value;
        }
    } = LengthUnit.Point;

    /// <summary>Gets the most fractional digits of a coordinate, from 0 to <see cref="MaxDecimals"/> (default <see cref="DefaultDecimals"/>); trailing zeros are not written.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is outside the range.</exception>
    public int Decimals
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxDecimals);
            field = value;
        }
    } = DefaultDecimals;

    /// <summary>Gets the resolution in pixels per inch for <see cref="LengthUnit.Pixel"/>, from 1 to 1,000,000 (default 96); ignored for the other units.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not in the range.</exception>
    public double Dpi
    {
        get;
        init
        {
            if (!(value >= 1.0 && value <= 1_000_000.0))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The resolution must be from 1 to 1,000,000 pixels per inch.");
            }

            field = value;
        }
    } = 96.0;
}

/// <summary>
/// Writes evaluated geometry as SVG path data (T09.22.03, FR-SHP-166): the <c>d</c> attribute of an SVG <c>path</c> element.
/// </summary>
/// <remarks>
/// <para>
/// <b>Content.</b> The paths of the geometry are written in order, one after the other, as the subpaths of one data string: shape-local
/// coordinates in the unit and precision the caller chose, with the origin at the top-left of the shape and y down, which is the SVG
/// convention. Preset and custom geometry are written alike, because both are evaluated (FR-SHP-161): arcs are already cubic Béziers
/// (spec 09 section 6.7), and a path that evaluated to non-finite values is not in the evaluation (FR-SHP-139) and so not written. The
/// fill mode and the stroke flag of a path have no form in the data and are not written.
/// </para>
/// <para>
/// <b>Format.</b> Every command is written absolute with its letter, <c>M x y</c>, <c>L x y</c>, <c>Q x1 y1 x y</c>,
/// <c>C x1 y1 x2 y2 x y</c> and <c>Z</c>, separated by single spaces, so the data never relies on the compact forms of the grammar.
/// Numbers are rounded to the fractional digits asked for (a tie away from zero, on the 15 significant digits of the value), written
/// without exponent, without trailing zeros and as <c>0</c> for a value that rounds to zero, always with <c>.</c> as the decimal
/// separator: the result does not depend on the culture, and is the same on every platform. Geometry without a segment gives an empty
/// string.
/// </para>
/// Writes the paths of a geometry of <c>a:pathLst</c> (ECMA-376 Part 1, section 20.1.9) as SVG path data.
/// </remarks>
public static class SvgPathWriter
{
    // "F0" to "F15", built once so that a number is formatted without building its format string.
    private static readonly string[] s_formats = BuildFormats();

    // Beyond this magnitude a double has no fractional digits worth keeping and cannot be a decimal.
    private const double DecimalLimit = 1e15;

    /// <summary>Writes the paths of evaluated geometry as SVG path data.</summary>
    /// <param name="geometry">The evaluated geometry, in shape-local EMU.</param>
    /// <param name="options">The unit and precision, or <see langword="null"/> for <see cref="SvgPathExportOptions.Default"/>.</param>
    /// <returns>The path data; empty when the geometry has no segment.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="geometry"/> is <see langword="null"/>.</exception>
    public static string ToSvgPathData(EvaluatedGeometry geometry, SvgPathExportOptions? options)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        options ??= SvgPathExportOptions.Default;
        double emuPerUnit = EmuPerUnit(options.Unit, options.Dpi);
        int decimals = options.Decimals;

        var text = new StringBuilder();
        foreach (EvaluatedPath path in geometry.Paths)
        {
            foreach (EvaluatedSegment segment in path.Segments)
            {
                if (text.Length > 0)
                {
                    text.Append(' ');
                }

                switch (segment.Kind)
                {
                    case SegmentKind.MoveTo:
                        text.Append('M');
                        AppendPoint(text, segment.X1, segment.Y1, emuPerUnit, decimals);
                        break;
                    case SegmentKind.LineTo:
                        text.Append('L');
                        AppendPoint(text, segment.X1, segment.Y1, emuPerUnit, decimals);
                        break;
                    case SegmentKind.QuadTo:
                        text.Append('Q');
                        AppendPoint(text, segment.X1, segment.Y1, emuPerUnit, decimals);
                        AppendPoint(text, segment.X2, segment.Y2, emuPerUnit, decimals);
                        break;
                    case SegmentKind.CubicTo:
                        text.Append('C');
                        AppendPoint(text, segment.X1, segment.Y1, emuPerUnit, decimals);
                        AppendPoint(text, segment.X2, segment.Y2, emuPerUnit, decimals);
                        AppendPoint(text, segment.X3, segment.Y3, emuPerUnit, decimals);
                        break;
                    default:
                        text.Append('Z');
                        break;
                }
            }
        }

        return text.ToString();
    }

    /// <summary>Evaluates geometry for a shape size and writes its paths as SVG path data.</summary>
    /// <param name="geometry">The geometry, preset or custom.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="options">The unit and precision, or <see langword="null"/> for <see cref="SvgPathExportOptions.Default"/>.</param>
    /// <param name="diagnostics">Where the diagnostics of the evaluation go, as for <see cref="GeometryEvaluator.Evaluate"/>, or <see langword="null"/>.</param>
    /// <returns>The path data; empty when the geometry has no segment.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="geometry"/> is <see langword="null"/>.</exception>
    public static string ToSvgPathData(ShapeGeometry geometry, Length width, Length height, SvgPathExportOptions? options = null, DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        return ToSvgPathData(GeometryEvaluator.Evaluate(geometry, width, height, diagnostics), options);
    }

    private static void AppendPoint(StringBuilder text, double x, double y, double emuPerUnit, int decimals)
    {
        text.Append(' ');
        AppendNumber(text, x / emuPerUnit, decimals);
        text.Append(' ');
        AppendNumber(text, y / emuPerUnit, decimals);
    }

    // EMU in one unit; the constants of Length, and for pixels 914,400 per inch divided by the resolution.
    internal static double EmuPerUnit(LengthUnit unit, double dpi)
    {
        return unit switch
        {
            LengthUnit.Emu => 1.0,
            LengthUnit.Point => Length.EmuPerPoint,
            LengthUnit.Inch => Length.EmuPerInch,
            LengthUnit.Centimeter => Length.EmuPerCentimeter,
            LengthUnit.Millimeter => Length.EmuPerMillimeter,
            LengthUnit.Pica => Length.EmuPerPica,
            LengthUnit.Twip => Length.EmuPerTwip,
            LengthUnit.Centipoint => Length.EmuPerCentipoint,
            LengthUnit.HundredthMillimeter => Length.EmuPerHundredthMillimeter,
            LengthUnit.MasterUnit => Length.EmuPerMasterUnit,
            LengthUnit.Pixel => Length.EmuPerInch / dpi,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "The unit is not a LengthUnit."),
        };
    }

    // The value as its 15 significant digits rounded to the digits asked for, a tie away from zero (the decimal type does both); without
    // trailing zeros, a trailing point, an exponent or a negative zero.
    private static void AppendNumber(StringBuilder text, double value, int decimals)
    {
        string digits;
        if (Math.Abs(value) < DecimalLimit)
        {
            decimal rounded = Math.Round((decimal)value, decimals, MidpointRounding.AwayFromZero);
            digits = rounded.ToString(s_formats[decimals], CultureInfo.InvariantCulture);
        }
        else
        {
            digits = value.ToString(s_formats[0], CultureInfo.InvariantCulture);
        }

        int end = digits.Length;
        if (digits.Contains('.', StringComparison.Ordinal))
        {
            while (digits[end - 1] == '0')
            {
                end--;
            }

            if (digits[end - 1] == '.')
            {
                end--;
            }
        }

        if (end == 2 && digits[0] == '-' && digits[1] == '0')
        {
            text.Append('0');
            return;
        }

        text.Append(digits, 0, end);
    }

    private static string[] BuildFormats()
    {
        string[] formats = new string[SvgPathExportOptions.MaxDecimals + 1];
        for (int i = 0; i < formats.Length; i++)
        {
            formats[i] = "F" + i.ToString(CultureInfo.InvariantCulture);
        }

        return formats;
    }
}
