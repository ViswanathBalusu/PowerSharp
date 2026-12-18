// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Values;

/// <summary>
/// Angles of ODF attributes (SR-ODP-003, FR-ODP-171, ODF 1.4 Part 3 section 18.3.2 <c>angle</c>):
/// <c>-?([0-9]+(\.[0-9]*)?|\.[0-9]+)</c> followed by <c>deg</c>, <c>grad</c> (400 to a circle) or <c>rad</c>, or by nothing. A unit is always
/// honoured. A number without a unit is in degrees or, for the gradient and hatch angles that the OpenOffice.org and LibreOffice lineage writes, in
/// tenths of a degree; which one is decided by <see cref="UnitlessAngleMode"/> and the producer of the document. Degrees and grads are converted
/// exactly to the 1/60,000 degree of <see cref="Angle"/>, radians through a double as <see cref="Angle.FromRadians(double)"/> does; the result is
/// rounded to a whole unit, ties away from zero, and must fit in 32 bits.
/// </summary>
internal static class OdfAngle
{
    private const ulong UnitsPerDegree = Angle.UnitsPerDegree;
    private const ulong UnitsPerGrad = Angle.UnitsPerDegree * 9 / 10;
    private const ulong UnitsPerTenthOfDegree = Angle.UnitsPerDegree / 10;
    private const int HalfTurnUnits = Angle.FullCircleUnits / 2;

    /// <summary>Parses an angle.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="unitlessIsTenthsOfDegree">Whether a number without a unit is in tenths of a degree (otherwise in degrees).</param>
    /// <param name="value">The angle, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="hadUnit">Whether the text names a unit; <see langword="false"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is an angle that fits.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, bool unitlessIsTenthsOfDegree, out Angle value, out bool hadUnit)
    {
        value = default;
        hadUnit = false;
        ReadOnlySpan<char> body = OdfValueSupport.Trim(text);
        if (!OdfDecimal.TryScan(body, strict: false, out OdfDecimal number, out int used))
        {
            return false;
        }

        ReadOnlySpan<char> unit = body[used..];
        ulong factor;
        if (unit.IsEmpty)
        {
            factor = unitlessIsTenthsOfDegree ? UnitsPerTenthOfDegree : UnitsPerDegree;
        }
        else if (unit.SequenceEqual("deg"))
        {
            factor = UnitsPerDegree;
        }
        else if (unit.SequenceEqual("grad"))
        {
            factor = UnitsPerGrad;
        }
        else if (unit.SequenceEqual("rad"))
        {
            hadUnit = TryScaleRadians(body[..used], out value);
            return hadUnit;
        }
        else
        {
            return false;
        }

        if (!number.TryScale(factor, out long units) || units is < int.MinValue or > int.MaxValue)
        {
            return false;
        }

        value = new Angle((int)units);
        hadUnit = !unit.IsEmpty;
        return true;
    }

    /// <summary>
    /// Reads a gradient, opacity or hatch angle attribute (FR-ODP-171) and reports PS2308 when it is invalid. A number without a unit is read as
    /// <paramref name="mode"/> says; with <see cref="UnitlessAngleMode.ByGenerator"/> the producer decides and PS2337 (info) is reported.
    /// </summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="mode">How a number without a unit is read.</param>
    /// <param name="producerWritesTenths">Whether the producer of the document is in the team-authored table of producers that write tenths of a degree; used only with <see cref="UnitlessAngleMode.ByGenerator"/>.</param>
    /// <param name="scope">The operation scope that receives PS2308 and PS2337.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The angle, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryRead(
        string? text,
        UnitlessAngleMode mode,
        bool producerWritesTenths,
        OperationScope scope,
        string attribute,
        DiagnosticLocation? location,
        out Angle value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = default;
        if (text is null)
        {
            return false;
        }

        bool tenths = mode switch
        {
            UnitlessAngleMode.Degrees => false,
            UnitlessAngleMode.TenthsOfDegree => true,
            _ => producerWritesTenths,
        };

        if (!TryParse(text, tenths, out value, out bool hadUnit))
        {
            OdfValueSupport.ReportInvalid(scope, attribute, location);
            return false;
        }

        if (!hadUnit && mode is not (UnitlessAngleMode.Degrees or UnitlessAngleMode.TenthsOfDegree))
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.UnitlessAngleInterpretedByProducerRule, location, deduplicationKey: attribute);
        }

        return true;
    }

    /// <summary>Writes a gradient or hatch angle with the <c>deg</c> unit, up to six decimals and no trailing zeros, for example <c>45deg</c> (one unit of <see cref="Angle"/> is 1/60,000 degree, so six decimals read back as the same angle).</summary>
    /// <param name="value">The angle.</param>
    /// <returns>The invariant text.</returns>
    public static string FormatDegrees(Angle value)
    {
        // units / 60,000 degrees in millionths: units * 1,000,000 / 60,000 = units * 50 / 3.
        Int128 millionths = OdfValueSupport.RoundDivide((Int128)value.Units * 50, 3);
        return OdfValueSupport.FormatScaled(millionths, 6) + "deg";
    }

    /// <summary>Writes the angle of a <c>draw:transform</c> rotation: radians with up to nine decimals and no trailing zeros, without a unit, for example <c>1.570796327</c>.</summary>
    /// <param name="value">The angle.</param>
    /// <returns>The invariant text.</returns>
    public static string FormatRadians(Angle value)
    {
        // Nine decimals are 5e-10 radian at most off, far below half a unit (1.45e-7 radian), so the angle reads back as the same unit count.
        double nanoradians = Math.Round(value.Units * Math.PI / HalfTurnUnits * 1_000_000_000.0, MidpointRounding.AwayFromZero);
        return OdfValueSupport.FormatScaled((Int128)nanoradians, 9);
    }

    private static bool TryScaleRadians(ReadOnlySpan<char> numberText, out Angle value)
    {
        value = default;
        double radians = double.Parse(numberText, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        double rounded = Math.Round(radians * HalfTurnUnits / Math.PI, MidpointRounding.AwayFromZero);
        if (!(rounded >= int.MinValue && rounded <= int.MaxValue))
        {
            return false;
        }

        value = new Angle((int)rounded);
        return true;
    }
}
