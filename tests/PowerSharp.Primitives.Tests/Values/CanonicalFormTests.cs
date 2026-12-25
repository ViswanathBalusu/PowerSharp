// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// The short way for the canonical forms of numbers (NFR-CORE-001) gives, for every text, what the general parser gives: the same value to the last bit, the same
/// status and the same code.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CanonicalFormTests
{
    private const int RandomTexts = 40_000;

    private static readonly string[] s_edges =
    [
        "", " ", "-", "+", ".", "-.", "%", "-%", ".%", "0", "-0", "+0", "00", "-00", "0.0", "-0.0", "0.", ".0", "-.0", "0%", "-0%", "0.0%", "-0.0%", "0mm", "-0mm", "007", "-007",
        "5.", ".5", "-.5", "+5", "+.5", "5.%", ".5%", "+5%", "5.mm", ".5mm", "+5mm", "1..2", "1.2.3", "1.2.%", "--1", "-+1", "1-", "1 ", " 1", "\t1\n", "1 %", "1% ", " 1%", "1 mm", "1mm ",
        "1e5", "1E5", "1e", "1e+", "1.5e-3", "-1.5E+300", "1e400", "1e-400", "0e999", "NaN", "INF", "-INF", "+INF", "nan", "Infinity", "١", "1٠", "５", "1,5", "0x10",
        "2147483647", "2147483648", "-2147483648", "-2147483649", "27273042316900", "27273042316901", "-27273042329600", "-27273042329601", "20116800", "20116801",
        "9223372036854775807", "9223372036854775808", "-9223372036854775808", "-9223372036854775809", "18446744073709551615", "18446744073709551616",
        "999999999999999999", "-999999999999999999", "1000000000000000000", "-1000000000000000000", "000000000000000001", "0000000000000000001", "00000000000000000000000000000001",
        "9007199254740991", "9007199254740992", "9007199254740993", "-9007199254740993", "900719925474099.2", "900719925474099.3", "0.9007199254740993", "0.9007199254740992",
        "123456789012345678", "1234567890.12345678", "0.12345678901234567", ".123456789012345678", "0.123456789012345678", "0.0000000000000000001", "3.141592653589793", "0.1", "0.3",
        "999999999999%", "9999999999999%", "99999999999.9%", "999999999999.9%", "0.0005%", "0.0004%", "0.00049999999%", "0.00050000000%", "-0.0005%", "33.333%", "33.3333%", "33.3335%",
        "2147483.647%", "2147483.648%", "-2147483.648%", "-2147483.649%", "100%", "100.001%", "-100%", "-100.001%", "100000", "100001", "-100000", "-100001",
        "2.54cm", "-2.54cm", "1in", "1.5in", "72pt", "6pc", "6pi", "25.4mm", "0.0000125in", "0.00000001mm", "999999999999in", "9999999999999in", "0.00000000001in", "0.000000000001in", "1in1", "1i", "1inch",
        "1MM", "1em", "1px", "1%%", "%1", "1%1", "12700000", "5400000", "-5400000", "-5399999", "5399999", "21600000", "21599999", "-1", "10800000", "10800001",
    ];

    [TestMethod]
    [Requirement("NFR-CORE-001")]
    public void Parse_EdgeForms_GivesWhatTheGeneralParserGives()
    {
        foreach (string text in s_edges)
        {
            Compare(text);
        }

        for (int length = 250; length < 260; length++)
        {
            Compare(new string('1', length));
            Compare(new string('0', length) + "1");
            Compare("0." + new string('0', length - 2));
            Compare(new string(' ', length) + "1");
        }
    }

    // 400,000 texts in rows, so that none of them takes long.
    public static IEnumerable<object[]> Seeds => Enumerable.Range(0x4E4643, 10).Select(static seed => new object[] { seed });

    [TestMethod]
    [Requirement("NFR-CORE-001")]
    [DynamicData(nameof(Seeds))]
    public void Parse_RandomForms_GivesWhatTheGeneralParserGives(int seed)
    {
        var random = new Random(seed);
        var text = new StringBuilder();
        for (int i = 0; i < RandomTexts; i++)
        {
            _ = text.Clear();
            if (random.Next(20) == 0)
            {
                _ = text.Append(" \t\r\n"[random.Next(4)]);
            }

            int sign = random.Next(8);
            _ = sign < 3 ? text.Append('-') : sign == 3 ? text.Append('+') : text;
            AppendDigits(text, random, random.Next(4) == 0 ? random.Next(23) : random.Next(9));
            if (random.Next(2) == 0)
            {
                _ = text.Append('.');
                AppendDigits(text, random, random.Next(4) == 0 ? random.Next(23) : random.Next(6));
            }

            _ = text.Append(random.Next(10) switch
            {
                0 or 1 => "%",
                2 => "mm",
                3 => "cm",
                4 => "in",
                5 => "pt",
                6 => random.Next(2) == 0 ? "pc" : "pi",
                7 => random.Next(4) == 0 ? "e" + random.Next(-330, 330).ToString(CultureInfo.InvariantCulture) : string.Empty,
                _ => string.Empty,
            });
            if (random.Next(30) == 0)
            {
                // One character of another kind at any place.
                _ = text.Insert(random.Next(text.Length + 1), "-+.% eEx/:\u0660"[random.Next(11)]);
            }

            Compare(text.ToString());
        }
    }

    [TestMethod]
    [Requirement("NFR-CORE-001")]
    public void Parse_CanonicalForms_AllocatesNothing()
    {
        // NFR-CORE-001. The first round compiles.
        ParseAll();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            ParseAll();
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);

        static void ParseAll()
        {
            _ = OoxmlValues.ParseInteger("-1234567", long.MinValue, long.MaxValue, ParseStrictness.Lenient);
            _ = OoxmlValues.ParseCoordinate("12700000", CoordinateType.Coordinate, ParseStrictness.Lenient);
            _ = OoxmlValues.ParseCoordinate("2.54cm", CoordinateType.Coordinate, ParseStrictness.Lenient);
            _ = OoxmlValues.ParseAngle("5400000", AngleType.Angle);
            _ = OoxmlValues.ParsePercentage("50000", PercentageType.Percentage, OoxmlValueSyntax.Transitional);
            _ = OoxmlValues.ParsePercentage("33.333%", PercentageType.Percentage, OoxmlValueSyntax.Strict);
            _ = OoxmlValues.ParseDouble("3.141592653589793");
        }
    }

    private static void AppendDigits(StringBuilder text, Random random, int count)
    {
        // Zeros and nines are where carries and leading digits are.
        int kind = random.Next(6);
        for (int i = 0; i < count; i++)
        {
            _ = text.Append(kind == 0 ? '0' : kind == 1 ? '9' : (char)('0' + random.Next(10)));
        }
    }

    private static void Compare(string text)
    {
        foreach (ParseStrictness strictness in Enum.GetValues<ParseStrictness>())
        {
            Same(OoxmlValues.ParseIntegerInAnyForm(text, long.MinValue, long.MaxValue, strictness), OoxmlValues.ParseInteger(text, long.MinValue, long.MaxValue, strictness), text);
            Same(OoxmlValues.ParseIntegerInAnyForm(text, -100, 5000, strictness), OoxmlValues.ParseInteger(text, -100, 5000, strictness), text);
            foreach (CoordinateType type in Enum.GetValues<CoordinateType>())
            {
                OoxmlValues.GetCoordinateRange(type, out long min, out long max, out bool allowsMeasure);
                Same(OoxmlValues.ParseCoordinateInAnyForm(text, min, max, allowsMeasure, strictness), OoxmlValues.ParseCoordinate(text, type, strictness), text);
            }
        }

        foreach (OoxmlValueSyntax syntax in (OoxmlValueSyntax[])[OoxmlValueSyntax.Transitional, OoxmlValueSyntax.Strict])
        {
            Percentage(PercentageType.Percentage, int.MinValue, int.MaxValue);
            Percentage(PercentageType.PositivePercentage, 0, int.MaxValue);
            Percentage(PercentageType.FixedPercentage, -100_000, 100_000);
            Percentage(PercentageType.PositiveFixedPercentage, 0, 100_000);

            void Percentage(PercentageType type, long min, long max)
            {
                Same(OoxmlValues.ParsePercentageInAnyForm(text, min, max, syntax), OoxmlValues.ParsePercentage(text, type, syntax), text);
            }
        }

        ValueParseResult<double> general = OoxmlValues.ParseDoubleInAnyForm(text);
        ValueParseResult<double> value = OoxmlValues.ParseDouble(text);
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(general.Value), BitConverter.DoubleToInt64Bits(value.Value), text);
        Assert.AreEqual((general.Status, general.DiagnosticCode), (value.Status, value.DiagnosticCode), text);
    }

    private static void Same<T>(ValueParseResult<T> general, ValueParseResult<T> value, string text)
    {
        if (!general.Equals(value))
        {
            Assert.Fail($"'{text}': {value} instead of {general}");
        }
    }
}
