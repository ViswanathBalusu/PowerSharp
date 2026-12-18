// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Values;

/// <summary>
/// Lengths of ODF attributes (SR-ODP-001, OASIS ODF 1.4 Part 3 section 18.3.18 <c>length</c>): <c>-?([0-9]+(\.[0-9]*)?|\.[0-9]+)</c> followed by
/// <c>in</c>, <c>cm</c>, <c>mm</c>, <c>pt</c>, <c>pc</c> or <c>px</c>, in lowercase and without a space. The factors are the exact EMU counts of
/// <see cref="Length"/> (<c>px</c> is 1/96 inch) and the product is rounded to a whole EMU, ties away from zero. A relative unit (<c>em</c>), a
/// unit in another case, a number without a unit and a value that does not fit in 64 bits of EMU are invalid.
/// </summary>
internal static class OdfLength
{
    /// <summary>Parses a length.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The length, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is a length that fits.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out Length value)
    {
        value = default;
        ReadOnlySpan<char> body = OdfValueSupport.Trim(text);
        if (!OdfDecimal.TryScan(body, strict: false, out OdfDecimal number, out int used)
            || !TryGetFactor(body[used..], out long factor)
            || !number.TryScale((ulong)factor, out long emu))
        {
            return false;
        }

        value = new Length(emu);
        return true;
    }

    /// <summary>Reads a length attribute and reports PS2308 when it is invalid.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, for example <c>svg:width</c>, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The length, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryRead(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out Length value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = default;
        if (text is null)
        {
            return false;
        }

        if (TryParse(text, out value))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, attribute, location);
        return false;
    }

    /// <summary>
    /// Reads an attribute that is a length or a percentage of a reference length (for example <c>fo:font-size</c>, whose percentage is of the
    /// parent style's size) and reports PS2308 when it is neither.
    /// </summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="reference">The length that a percentage is of.</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The length, with a percentage resolved against <paramref name="reference"/>, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present, valid and a resolved percentage fits.</returns>
    public static bool TryReadRelative(string? text, Length reference, OperationScope scope, string attribute, DiagnosticLocation? location, out Length value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = default;
        if (text is null)
        {
            return false;
        }

        if (TryParse(text, out value) || (OdfPercent.TryParse(text, out Ratio ratio) && OdfPercent.TryResolve(ratio, reference, out value)))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, attribute, location);
        return false;
    }

    /// <summary>Writes a length in centimeters with up to six decimals and no trailing zeros, for example <c>2.54cm</c>; zero is <c>0cm</c>.</summary>
    /// <remarks>One EMU is 1/360,000 cm, so six decimals read back as the same EMU count for every length.</remarks>
    /// <param name="value">The length.</param>
    /// <returns>The invariant text.</returns>
    public static string Format(Length value)
    {
        // emu / 360,000 cm in millionths: emu * 1,000,000 / 360,000 = emu * 25 / 9.
        Int128 millionths = OdfValueSupport.RoundDivide((Int128)value.Emu * 25, 9);
        return OdfValueSupport.FormatScaled(millionths, 6) + "cm";
    }

    private static bool TryGetFactor(ReadOnlySpan<char> unit, out long emuPerUnit)
    {
        if (unit.SequenceEqual("cm"))
        {
            emuPerUnit = Length.EmuPerCentimeter;
        }
        else if (unit.SequenceEqual("mm"))
        {
            emuPerUnit = Length.EmuPerMillimeter;
        }
        else if (unit.SequenceEqual("in"))
        {
            emuPerUnit = Length.EmuPerInch;
        }
        else if (unit.SequenceEqual("pt"))
        {
            emuPerUnit = Length.EmuPerPoint;
        }
        else if (unit.SequenceEqual("pc"))
        {
            emuPerUnit = Length.EmuPerPica;
        }
        else if (unit.SequenceEqual("px"))
        {
            emuPerUnit = Length.EmuPerPixelAt96Dpi;
        }
        else
        {
            emuPerUnit = 0;
            return false;
        }

        return true;
    }
}

/// <summary>
/// Percentages of ODF attributes (SR-ODP-002, ODF 1.4 Part 3 section 18.3.23 <c>percent</c>): <c>-?([0-9]+(\.[0-9]*)?|\.[0-9]+)%</c>. A
/// percentage is a <see cref="Ratio"/> of 1,000 units per percent, rounded to a whole unit, ties away from zero.
/// </summary>
internal static class OdfPercent
{
    private const int UnitsPerPercent = Ratio.UnitsPerWhole / 100;

    /// <summary>Parses a percentage.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The ratio, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is a percentage whose ratio fits in 32 bits.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out Ratio value)
    {
        value = default;
        ReadOnlySpan<char> body = OdfValueSupport.Trim(text);
        if (!OdfDecimal.TryScan(body, strict: false, out OdfDecimal number, out int used)
            || !body[used..].SequenceEqual("%")
            || !number.TryScale(UnitsPerPercent, out long units)
            || units is < int.MinValue or > int.MaxValue)
        {
            return false;
        }

        value = new Ratio((int)units);
        return true;
    }

    /// <summary>Reads a percentage attribute and reports PS2308 when it is invalid.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The ratio, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryRead(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out Ratio value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = default;
        if (text is null)
        {
            return false;
        }

        if (TryParse(text, out value))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, attribute, location);
        return false;
    }

    /// <summary>Takes a percentage of a length, for a relative font size against the parent style's size; rounded to a whole EMU, ties away from zero.</summary>
    /// <param name="ratio">The percentage.</param>
    /// <param name="reference">The length it is a percentage of.</param>
    /// <param name="value">The length, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the result fits in 64 bits of EMU.</returns>
    public static bool TryResolve(Ratio ratio, Length reference, out Length value)
    {
        Int128 emu = OdfValueSupport.RoundDivide((Int128)reference.Emu * ratio.Units, Ratio.UnitsPerWhole);
        if (emu < long.MinValue || emu > long.MaxValue)
        {
            value = default;
            return false;
        }

        value = new Length((long)emu);
        return true;
    }

    /// <summary>Writes a percentage with up to three decimals and no trailing zeros (one <see cref="Ratio"/> unit is 0.001 percent), for example <c>12.5%</c>.</summary>
    /// <param name="value">The ratio.</param>
    /// <returns>The invariant text.</returns>
    public static string Format(Ratio value)
    {
        return OdfValueSupport.FormatScaled(value.Units, 3) + "%";
    }
}
