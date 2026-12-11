// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

public static partial class OoxmlValues
{
    private const long AngleFullCircleUnits = Angle.FullCircleUnits;

    private const long AngleFixedLimitUnits = 5_400_000;

    private const long AngleFovMaxUnits = 10_800_000;

    /// <summary>
    /// Parses an angle (<c>ST_Angle</c>, <c>ST_FixedAngle</c>, <c>ST_PositiveFixedAngle</c>, <c>ST_FOVAngle</c>): an
    /// integer count of 1/60,000 degree (FR-CORE-260, FR-CORE-261).
    /// </summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: an integer inside the range of the type.</description></item>
    /// <item><description><see cref="ValueParseStatus.Rounded"/> (PS0412): an integer form with a decimal point ("12.5"), rounded to nearest, ties away from zero.</description></item>
    /// <item><description><see cref="ValueParseStatus.Clamped"/> (PS0411): a value outside the range. <see cref="AngleType.PositiveFixedAngle"/> values are normalized modulo 21,600,000 (so 21,600,000 becomes 0 and -1 becomes 21,599,999); the other types are clamped to the nearest valid value (for <see cref="AngleType.FixedAngle"/>, whose bounds are exclusive, -5,399,999 or 5,399,999).</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0410): anything else, and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace.</description></item>
    /// </list>
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined member.</exception>
    public static ValueParseResult<Angle> ParseAngle(ReadOnlySpan<char> s, AngleType type)
    {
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
                // Out-of-range values are normalized, not clamped; the integer codec only has to deliver them.
                min = long.MinValue;
                max = long.MaxValue;
                break;
            case AngleType.FovAngle:
                min = 0;
                max = AngleFovMaxUnits;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "The value is not an AngleType member.");
        }

        ValueParseResult<long> integer = ParseInteger(s, min, max, ParseStrictness.Lenient);
        if (!integer.HasValue)
        {
            return new ValueParseResult<Angle>(default, integer.Status, integer.DiagnosticCode);
        }

        long units = integer.Value;
        ValueParseStatus status = integer.Status;
        string? code = integer.DiagnosticCode;
        if (type == AngleType.PositiveFixedAngle && (units < 0 || units >= AngleFullCircleUnits))
        {
            units = ((units % AngleFullCircleUnits) + AngleFullCircleUnits) % AngleFullCircleUnits;
            status = ValueParseStatus.Clamped;
            code = ValueDiagnosticCodes.ValueClamped;
        }

        return new ValueParseResult<Angle>(new Angle((int)units), status, code);
    }
}
