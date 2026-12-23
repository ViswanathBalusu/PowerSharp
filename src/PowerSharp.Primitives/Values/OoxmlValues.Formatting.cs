// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

// Writers of the simple types of spec 04 section 5.3 (T04.06.03). Every method has a UTF-16 and a UTF-8 overload that
// write the same ASCII text through the shared text builders, so the two forms cannot drift apart, and every method is
// allocation-free, culture-invariant and all-or-nothing: when the destination is too small it returns false, sets
// "written" to zero and does not touch the destination.
//
// The writers for xsd:hexBinary colors (TryFormatHexColorRgb), ST_Guid (TryFormatGuid), the CT_ complex types
// (TryFormatPoint2D and relatives) and W3cDateTime (W3cDateTime.TryFormat) live with their parsers; this file adds the
// writers for coordinates, angles, percentages and booleans, and the writer for new UTC date-times.
public static partial class OoxmlValues
{
    // Large enough for every text below: the longest is a long ("-27273042329600" is shorter) or an int percent string.
    private const int SimpleTypeBufferLength = UnitText.MaxLength;

    /// <summary>
    /// Formats a coordinate (<c>ST_Coordinate</c> and its relatives, spec 04 section 5.3) as UTF-16 text: an unqualified
    /// integer count of EMU, never a universal measure (FR-CORE-254). A value outside the range of <paramref name="type"/>
    /// is clamped to the nearest bound (FR-CORE-252).
    /// </summary>
    /// <param name="value">The coordinate.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="destination">The span that receives the digits. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="clamped"><see langword="true"/> when <paramref name="value"/> was outside the range and was clamped (whether or not the text fit); the writer reports PS0420.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined member.</exception>
    public static bool TryFormatCoordinate(Length value, CoordinateType type, Span<char> destination, out int written, out bool clamped)
    {
        Span<byte> text = stackalloc byte[SimpleTypeBufferLength];
        int length = FormatCoordinateText(value, type, text, out clamped);
        return InvariantFormat.TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>Formats a coordinate as UTF-8 text; see <see cref="TryFormatCoordinate(Length, CoordinateType, Span{char}, out int, out bool)"/>.</summary>
    /// <param name="value">The coordinate.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="destination">The span that receives the digits. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="clamped"><see langword="true"/> when <paramref name="value"/> was outside the range and was clamped (whether or not the text fit); the writer reports PS0420.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined member.</exception>
    public static bool TryFormatCoordinate(Length value, CoordinateType type, Span<byte> destination, out int written, out bool clamped)
    {
        Span<byte> text = stackalloc byte[SimpleTypeBufferLength];
        int length = FormatCoordinateText(value, type, text, out clamped);
        return InvariantFormat.TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>
    /// Formats an angle (<c>ST_Angle</c>, <c>ST_FixedAngle</c>, <c>ST_PositiveFixedAngle</c>, <c>ST_FOVAngle</c>) as UTF-16
    /// text: an integer count of 1/60,000 degree.
    /// </summary>
    /// <remarks>
    /// A value outside the range of <paramref name="type"/> is made valid and reported through <paramref name="clamped"/>:
    /// <see cref="AngleType.FixedAngle"/> and <see cref="AngleType.FovAngle"/> are clamped to the nearest valid value
    /// (-5,399,999 and 5,399,999 for <see cref="AngleType.FixedAngle"/>, whose bounds are exclusive).
    /// <see cref="AngleType.PositiveFixedAngle"/> is normalized modulo 21,600,000, the operation <see cref="ParseAngle"/> applies,
    /// because an angle is periodic: 21,600,000 is written as "0" and -60,000 as "21,540,000" (spec 04 section 6.4), which keeps
    /// the direction of the rotation or the hue.
    /// </remarks>
    /// <param name="value">The angle.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="destination">The span that receives the digits. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="clamped"><see langword="true"/> when <paramref name="value"/> was outside the range and was clamped or normalized (whether or not the text fit); the writer reports PS0420.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined member.</exception>
    public static bool TryFormatAngle(Angle value, AngleType type, Span<char> destination, out int written, out bool clamped)
    {
        Span<byte> text = stackalloc byte[SimpleTypeBufferLength];
        int length = FormatAngleText(value, type, text, out clamped);
        return InvariantFormat.TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>Formats an angle as UTF-8 text; see <see cref="TryFormatAngle(Angle, AngleType, Span{char}, out int, out bool)"/>.</summary>
    /// <param name="value">The angle.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="destination">The span that receives the digits. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="clamped"><see langword="true"/> when <paramref name="value"/> was outside the range and was clamped or normalized (whether or not the text fit); the writer reports PS0420.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined member.</exception>
    public static bool TryFormatAngle(Angle value, AngleType type, Span<byte> destination, out int written, out bool clamped)
    {
        Span<byte> text = stackalloc byte[SimpleTypeBufferLength];
        int length = FormatAngleText(value, type, text, out clamped);
        return InvariantFormat.TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>
    /// Formats a percentage (<c>ST_Percentage</c>, <c>ST_PositivePercentage</c>, <c>ST_FixedPercentage</c>,
    /// <c>ST_PositiveFixedPercentage</c>) as UTF-16 text in the form of the syntax: an integer count of 1/100,000 for
    /// <see cref="OoxmlValueSyntax.Transitional"/>, a percent string without trailing zeros, with up to three decimals or with two for the fixed types, for
    /// <see cref="OoxmlValueSyntax.Strict"/> (FR-CORE-274). A value outside the range of <paramref name="type"/> is
    /// clamped to the nearest bound (FR-CORE-273).
    /// </summary>
    /// <remarks>
    /// A writer in ECMA-376 1st-edition compatibility mode (FR-CORE-275) passes <see cref="OoxmlValueSyntax.Transitional"/>: the
    /// 1st-edition schema knows only the integer form, which is also what Transitional writes.
    /// </remarks>
    /// <param name="value">The percentage.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="syntax">The syntax of the package.</param>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="clamped"><see langword="true"/> when <paramref name="value"/> was outside the range and was clamped (whether or not the text fit); the writer reports PS0420.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> or <paramref name="syntax"/> is not a defined member.</exception>
    public static bool TryFormatPercentage(Ratio value, PercentageType type, OoxmlValueSyntax syntax, Span<char> destination, out int written, out bool clamped)
    {
        Span<byte> text = stackalloc byte[SimpleTypeBufferLength];
        int length = FormatPercentageText(value, type, syntax, text, out clamped);
        return InvariantFormat.TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>Formats a percentage as UTF-8 text; see <see cref="TryFormatPercentage(Ratio, PercentageType, OoxmlValueSyntax, Span{char}, out int, out bool)"/>.</summary>
    /// <param name="value">The percentage.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="syntax">The syntax of the package.</param>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="clamped"><see langword="true"/> when <paramref name="value"/> was outside the range and was clamped (whether or not the text fit); the writer reports PS0420.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> or <paramref name="syntax"/> is not a defined member.</exception>
    public static bool TryFormatPercentage(Ratio value, PercentageType type, OoxmlValueSyntax syntax, Span<byte> destination, out int written, out bool clamped)
    {
        Span<byte> text = stackalloc byte[SimpleTypeBufferLength];
        int length = FormatPercentageText(value, type, syntax, text, out clamped);
        return InvariantFormat.TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>
    /// Formats an <c>xsd:boolean</c> or <c>ST_OnOff</c> value as UTF-16 text in the form PowerPoint writes: "1" or "0"
    /// (SR-CORE-042). The text is valid in Transitional and in Strict packages.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="destination">The span that receives the character. It is not written to when it is empty.</param>
    /// <param name="written">The number of characters written: 1, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> had room for the text.</returns>
    public static bool TryFormatBoolean(bool value, Span<char> destination, out int written)
    {
        if (destination.IsEmpty)
        {
            written = 0;
            return false;
        }

        destination[0] = value ? '1' : '0';
        written = 1;
        return true;
    }

    /// <summary>Formats an <c>xsd:boolean</c> or <c>ST_OnOff</c> value as UTF-8 text, "1" or "0" (SR-CORE-042).</summary>
    /// <param name="value">The value.</param>
    /// <param name="destination">The span that receives the byte. It is not written to when it is empty.</param>
    /// <param name="written">The number of bytes written: 1, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> had room for the text.</returns>
    public static bool TryFormatBoolean(bool value, Span<byte> destination, out int written)
    {
        if (destination.IsEmpty)
        {
            written = 0;
            return false;
        }

        destination[0] = value ? (byte)'1' : (byte)'0';
        written = 1;
        return true;
    }

    /// <summary>
    /// Formats an <c>xsd:boolean</c> as the words "true" or "false" in UTF-16, for the fields whose owning chapter
    /// specifies that form instead of "1" and "0" (SR-CORE-042).
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written (4 or 5), or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    public static bool TryFormatBooleanWords(bool value, Span<char> destination, out int written)
    {
        return InvariantFormat.TryCopyAscii(value ? "true"u8 : "false"u8, destination, out written);
    }

    /// <summary>Formats an <c>xsd:boolean</c> as the words "true" or "false" in UTF-8; see <see cref="TryFormatBooleanWords(bool, Span{char}, out int)"/>.</summary>
    /// <param name="value">The value.</param>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written (4 or 5), or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    public static bool TryFormatBooleanWords(bool value, Span<byte> destination, out int written)
    {
        return InvariantFormat.TryCopyAscii(value ? "true"u8 : "false"u8, destination, out written);
    }

    /// <summary>
    /// Formats a new <c>dcterms:W3CDTF</c> date-time as UTF-16 text in UTC with whole seconds: "YYYY-MM-DDThh:mm:ssZ", the form
    /// PowerPoint writes for <c>dcterms:created</c> and <c>dcterms:modified</c> (FR-CORE-283).
    /// </summary>
    /// <remarks>Values that were read are written back through <see cref="W3cDateTime.TryFormat(Span{char}, out int)"/>, which keeps their precision and offset.</remarks>
    /// <param name="value">The instant. It is converted to UTC by its own offset, so the host time zone plays no part. Fractions of a second are dropped.</param>
    /// <param name="destination">The span that receives the 20 characters. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written: 20, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> had room for the text.</returns>
    public static bool TryFormatNewW3cDateTime(DateTimeOffset value, Span<char> destination, out int written)
    {
        return W3cDateTime.FromUtc(value).TryFormat(destination, out written);
    }

    /// <summary>Formats a new <c>dcterms:W3CDTF</c> date-time as UTF-8 text; see <see cref="TryFormatNewW3cDateTime(DateTimeOffset, Span{char}, out int)"/>.</summary>
    /// <param name="value">The instant. It is converted to UTC by its own offset, so the host time zone plays no part. Fractions of a second are dropped.</param>
    /// <param name="destination">The span that receives the 20 bytes. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written: 20, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> had room for the text.</returns>
    public static bool TryFormatNewW3cDateTime(DateTimeOffset value, Span<byte> destination, out int written)
    {
        return W3cDateTime.FromUtc(value).TryFormat(destination, out written);
    }

    private static int FormatCoordinateText(Length value, CoordinateType type, Span<byte> buffer, out bool clamped)
    {
        GetCoordinateRange(type, out long min, out long max, out _);
        long emu = value.Emu;
        clamped = emu < min || emu > max;
        return InvariantFormat.FormatInt64(emu < min ? min : emu > max ? max : emu, buffer);
    }

    private static int FormatAngleText(Angle value, AngleType type, Span<byte> buffer, out bool clamped)
    {
        long units = value.Units;
        long min;
        long max;
        switch (type)
        {
            case AngleType.Angle:
                min = int.MinValue;
                max = int.MaxValue;
                break;
            case AngleType.FixedAngle:
                min = 1 - AngleFixedLimitUnits;
                max = AngleFixedLimitUnits - 1;
                break;
            case AngleType.PositiveFixedAngle:
                clamped = units < 0 || units >= AngleFullCircleUnits;
                if (clamped)
                {
                    units = ((units % AngleFullCircleUnits) + AngleFullCircleUnits) % AngleFullCircleUnits;
                }

                return InvariantFormat.FormatInt64(units, buffer);
            case AngleType.FovAngle:
                min = 0;
                max = AngleFovMaxUnits;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "The value is not an AngleType member.");
        }

        clamped = units < min || units > max;
        return InvariantFormat.FormatInt64(units < min ? min : units > max ? max : units, buffer);
    }

    // The patterns of the Strict schema (ISO/IEC 29500-1, shared-commonSimpleTypes.xsd): the fixed types end in (\.[0-9][0-9]?)?%, the others take any number of decimals.
    private static int StrictDecimals(PercentageType type)
    {
        return type is PercentageType.FixedPercentage or PercentageType.PositiveFixedPercentage ? 2 : 3;
    }

    private static int FormatPercentageText(Ratio value, PercentageType type, OoxmlValueSyntax syntax, Span<byte> buffer, out bool clamped)
    {
        long min;
        long max;
        switch (type)
        {
            case PercentageType.Percentage:
                min = int.MinValue;
                max = int.MaxValue;
                break;
            case PercentageType.PositivePercentage:
                min = 0;
                max = int.MaxValue;
                break;
            case PercentageType.FixedPercentage:
                min = -PercentageWholeUnits;
                max = PercentageWholeUnits;
                break;
            case PercentageType.PositiveFixedPercentage:
                min = 0;
                max = PercentageWholeUnits;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "The value is not a PercentageType member.");
        }

        if (syntax != OoxmlValueSyntax.Transitional && syntax != OoxmlValueSyntax.Strict)
        {
            throw new ArgumentOutOfRangeException(nameof(syntax), syntax, "The value is not an OoxmlValueSyntax member.");
        }

        long units = value.Units;
        clamped = units < min || units > max;
        if (clamped)
        {
            units = units < min ? min : max;
        }

        return syntax == OoxmlValueSyntax.Strict
            ? UnitText.WriteQuotient(buffer, units, UnitsPerPercentSign, StrictDecimals(type), "%"u8)
            : InvariantFormat.FormatInt64(units, buffer);
    }
}
