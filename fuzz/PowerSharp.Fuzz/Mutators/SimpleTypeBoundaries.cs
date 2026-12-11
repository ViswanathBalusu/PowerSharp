// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>The boundary values of one simple type of spec 04 section 5.3.</summary>
/// <param name="TypeName">The name of the type, for example <c>ST_Coordinate32</c>.</param>
/// <param name="Range">The range or lexical form that the values are taken around, as the spec states it.</param>
/// <param name="Values">The lexical values: both edges of the range and the values one step on either side, other forms of the same type and near misses (wrong separators, signs, units, case, stray characters).</param>
public sealed record SimpleTypeBoundary(string TypeName, string Range, IReadOnlyList<string> Values);

/// <summary>
/// The boundary values of the simple types of chapter 04 section 5.3 (<c>ST_Coordinate</c>, <c>ST_Angle</c>, the percentage types,
/// <c>ST_OnOff</c>, <c>ST_HexColorRGB</c>, <c>ST_Guid</c>, <c>ST_Xstring</c> and the rest), as the text of attribute values. The XML mutator
/// (FR-TST-212) writes them into attributes to find readers that trust a range, a sign, a unit or a width.
/// </summary>
public static class SimpleTypeBoundaries
{
    private const string MaxCoordinate = "27273042316900";
    private const string MinCoordinate = "-27273042329600";

    private static readonly string[] s_universalMeasures =
    [
        "0mm", "1cm", "-1in", "72pt", "12pc", "12pi", "2.54cm", "0.0001mm", ".5in", "5.in", "1e3mm", "1 mm", "1MM", "-0pt", "+1pt", "1km", "mm", "",
        "99999999999999999999cm", "0.00000000000000000000000000000000000001in", "1.5.5pt", "--1pt", "1,5pt", string.Concat(new string('9', 300), "pt"),
    ];

    private static readonly string[] s_percentStrings =
    [
        "0%", "100%", "-100%", "101%", "-101%", "50.5%", "1000000%", "33.333%", "0.0001%", "-0%", "%", "5%%", " 5%", "5 %", "1e2%", "+5%", "99999999999999999999%",
    ];

    private static readonly string[] s_generic =
    [
        "", " ", "+5", "-0", "00000000000000000001", "1.0", "1,5", "1_000", "0x7FFFFFFF", "NaN", "Infinity", "-Infinity", "1e400", "1e-400",
        "9223372036854775807", "9223372036854775808", "-9223372036854775809", "18446744073709551615", "18446744073709551616",
    ];

    private static readonly Dictionary<string, string[]> s_hints = new(StringComparer.Ordinal)
    {
        ["x"] = ["ST_Coordinate", "ST_Coordinate32", "ST_CoordinateUnqualified"],
        ["y"] = ["ST_Coordinate", "ST_Coordinate32", "ST_CoordinateUnqualified"],
        ["cx"] = ["ST_PositiveCoordinate", "ST_PositiveCoordinate32"],
        ["cy"] = ["ST_PositiveCoordinate", "ST_PositiveCoordinate32"],
        ["w"] = ["ST_LineWidth", "ST_PositiveCoordinate"],
        ["h"] = ["ST_PositiveCoordinate", "ST_PositiveCoordinate32"],
        ["rot"] = ["ST_Angle", "ST_PositiveFixedAngle"],
        ["ang"] = ["ST_Angle", "ST_FixedAngle", "ST_PositiveFixedAngle"],
        ["fov"] = ["ST_FOVAngle"],
        ["l"] = ["ST_Percentage", "ST_Coordinate"],
        ["t"] = ["ST_Percentage", "ST_Coordinate"],
        ["r"] = ["ST_Percentage", "ST_Coordinate"],
        ["b"] = ["ST_OnOff", "ST_Percentage"],
        ["i"] = ["ST_OnOff"],
        ["alpha"] = ["ST_PositiveFixedPercentage", "ST_PositivePercentage"],
        ["lum"] = ["ST_Percentage", "ST_FixedPercentage"],
        ["sat"] = ["ST_Percentage", "ST_PositivePercentage"],
        ["val"] = ["ST_Percentage", "ST_Angle", "ST_OnOff", "ST_HexColorRGB", "ST_PositiveFixedPercentage"],
        ["flipH"] = ["ST_OnOff", "xsd:boolean"],
        ["flipV"] = ["ST_OnOff", "xsd:boolean"],
        ["rgb"] = ["ST_HexColorRGB"],
        ["id"] = ["ST_Guid", "ST_PositiveCoordinate32"],
        ["name"] = ["ST_Xstring"],
        ["dur"] = ["ST_PositiveCoordinate32"],
    };

    /// <summary>Gets the boundary values of every simple type of the table in spec 04 section 5.3, in the order of that table.</summary>
    public static IReadOnlyList<SimpleTypeBoundary> All { get; } = Build();

    /// <summary>Picks a boundary value.</summary>
    /// <param name="random">The generator.</param>
    /// <param name="attributeName">The local name of the attribute the value is for, or <see langword="null"/>; the types that such attributes usually have are three times as likely.</param>
    /// <returns>The lexical value.</returns>
    public static string Pick(FuzzRandom random, string? attributeName = null)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (random.OneIn(24))
        {
            return s_generic[random.Next(s_generic.Length)];
        }

        SimpleTypeBoundary type = All[random.Next(All.Count)];
        if (attributeName is not null && s_hints.TryGetValue(attributeName, out string[]? preferred) && !random.OneIn(4))
        {
            string name = preferred[random.Next(preferred.Length)];
            type = All.First(candidate => candidate.TypeName == name);
        }

        return type.Values[random.Next(type.Values.Count)];
    }

    private static List<SimpleTypeBoundary> Build()
    {
        return
        [
            Integer("ST_CoordinateUnqualified", MinCoordinate, MaxCoordinate, [], signed: true),
            Integer("ST_Coordinate", MinCoordinate, MaxCoordinate, s_universalMeasures, signed: true),
            Integer("ST_Coordinate32Unqualified", "-2147483648", "2147483647", [], signed: true),
            Integer("ST_Coordinate32", "-2147483648", "2147483647", s_universalMeasures, signed: true),
            Integer("ST_PositiveCoordinate", "0", MaxCoordinate, [], signed: false),
            Integer("ST_PositiveCoordinate32", "0", "2147483647", [], signed: false),
            Integer("ST_LineWidth", "0", "20116800", [], signed: false),
            new SimpleTypeBoundary("ST_UniversalMeasure", "decimal with suffix mm, cm, in, pt, pc or pi", s_universalMeasures),
            Integer("ST_Angle", "-2147483648", "2147483647", [], signed: true),
            Exclusive("ST_FixedAngle", -5400000, 5400000),
            Integer("ST_PositiveFixedAngle", "0", "21599999", [], signed: false, upperIsExclusive: true),
            Integer("ST_FOVAngle", "0", "10800000", [], signed: false),
            Integer("ST_Percentage", "-2147483648", "2147483647", s_percentStrings, signed: true),
            Integer("ST_PositivePercentage", "0", "2147483647", s_percentStrings, signed: false),
            Integer("ST_FixedPercentage", "-100000", "100000", s_percentStrings, signed: true),
            Integer("ST_PositiveFixedPercentage", "0", "100000", s_percentStrings, signed: false),
            new SimpleTypeBoundary("ST_OnOff", "xsd:boolean plus on and off", ["true", "false", "1", "0", "on", "off", "On", "OFF", "TRUE", "True", "yes", "no", "2", "-1", "t", "", " "]),
            new SimpleTypeBoundary("ST_HexColorRGB", "xsd:hexBinary, length 3", ["000000", "FFFFFF", "ffffff", "FFF", "GGGGGG", "FFFFFFF", "FFFFF", "#FFFFFF", "0xFFFFFF", "", " FFFFFF", "00 00 00", "ZZ", "\u00C9\u00C9\u00C9"]),
            new SimpleTypeBoundary("ST_Guid", "{8-4-4-4-12} hex pattern", ["{00000000-0000-0000-0000-000000000000}", "{FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF}", "{ffffffff-ffff-ffff-ffff-ffffffffffff}", "00000000-0000-0000-0000-000000000000", "{00000000-0000-0000-0000-00000000000}", "{00000000-0000-0000-0000-0000000000000}", "{GGGGGGGG-0000-0000-0000-000000000000}", "{}", "", "{0000000000000000000000000000000000}"]),
            new SimpleTypeBoundary("ST_Xstring", "string with _xHHHH_ escapes", ["_x0000_", "_xFFFF_", "_x005F_x0041_", "_x00_", "_xD800_", "_xDC00_", "_x10FFFF_", "_X0041_", "_x0041", "x_x0041_", "_x005F_", "_x000D__x000A_", "_x0009_", "_x0041_x0042_"]),
            new SimpleTypeBoundary("xsd:boolean", "true, false, 1, 0", ["true", "false", "1", "0", "TRUE", "True", "FALSE", "yes", "no", "2", "", " true"]),
        ];
    }

    private static SimpleTypeBoundary Integer(string type, string min, string max, string[] extra, bool signed, bool upperIsExclusive = false)
    {
        decimal low = decimal.Parse(min, CultureInfo.InvariantCulture);
        decimal high = decimal.Parse(max, CultureInfo.InvariantCulture);
        List<string> values =
        [
            Text(low - 1), Text(low), Text(low + 1), Text(high - 1), Text(high), Text(high + 1), Text(0), Text(1), Text(-1),
            "-" + Text(Math.Abs(high)), "2147483647", "2147483648", "-2147483648", "-2147483649", "4294967295", "4294967296",
        ];
        if (upperIsExclusive)
        {
            values.Add(Text(high + 1));
            values.Add(Text(high + 2));
        }

        if (!signed)
        {
            values.Add("-0");
            values.Add(Text(low - 2));
        }

        values.AddRange(extra);
        return new SimpleTypeBoundary(type, signed ? $"{min} to {max}" : $"{min} to {max} (not negative)", [.. values.Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>A type whose range is open at both ends: (-limit, limit).</summary>
    private static SimpleTypeBoundary Exclusive(string type, long low, long high)
    {
        string[] values =
        [
            Text(low - 1), Text(low), Text(low + 1), Text(high - 1), Text(high), Text(high + 1), "0", "1", "-1", "2147483647", "-2147483648", "21600000",
        ];
        return new SimpleTypeBoundary(type, $"({low}, {high})", values);
    }

    private static string Text(decimal value)
    {
        return value.ToString("0", CultureInfo.InvariantCulture);
    }
}
