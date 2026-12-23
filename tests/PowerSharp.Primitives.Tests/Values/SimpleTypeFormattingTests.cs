// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SimpleTypeFormattingTests
{
    private const long MinCoordinate = -27_273_042_329_600;
    private const long MaxCoordinate = 27_273_042_316_900;
    private const long MaxLineWidth = 20_116_800;
    private const int RandomIterations = 20_000;

    private static readonly OoxmlValueSyntax[] s_syntaxes = [OoxmlValueSyntax.Transitional, OoxmlValueSyntax.Strict];

    private static readonly CoordinateType[] s_coordinateTypes =
    [
        CoordinateType.Coordinate,
        CoordinateType.CoordinateUnqualified,
        CoordinateType.Coordinate32,
        CoordinateType.Coordinate32Unqualified,
        CoordinateType.PositiveCoordinate,
        CoordinateType.PositiveCoordinate32,
        CoordinateType.LineWidth,
    ];

    private static readonly AngleType[] s_angleTypes = [AngleType.Angle, AngleType.FixedAngle, AngleType.PositiveFixedAngle, AngleType.FovAngle];

    private static readonly PercentageType[] s_percentageTypes =
    [
        PercentageType.Percentage,
        PercentageType.PositivePercentage,
        PercentageType.FixedPercentage,
        PercentageType.PositiveFixedPercentage,
    ];

    // ---- Coordinates (FR-CORE-252, FR-CORE-254) ---------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-252")]
    [Requirement("FR-CORE-254")]
    [DataRow(CoordinateType.Coordinate, 0L, "0", false)]
    [DataRow(CoordinateType.Coordinate, 914_400L, "914400", false)]
    [DataRow(CoordinateType.Coordinate, -914_400L, "-914400", false)]
    [DataRow(CoordinateType.Coordinate, MinCoordinate, "-27273042329600", false)]
    [DataRow(CoordinateType.Coordinate, MaxCoordinate, "27273042316900", false)]
    [DataRow(CoordinateType.Coordinate, MinCoordinate - 1, "-27273042329600", true)]
    [DataRow(CoordinateType.Coordinate, MaxCoordinate + 1, "27273042316900", true)]
    [DataRow(CoordinateType.Coordinate, long.MinValue, "-27273042329600", true)]
    [DataRow(CoordinateType.Coordinate, long.MaxValue, "27273042316900", true)]
    [DataRow(CoordinateType.CoordinateUnqualified, MaxCoordinate + 1, "27273042316900", true)]
    [DataRow(CoordinateType.CoordinateUnqualified, MinCoordinate - 1, "-27273042329600", true)]
    [DataRow(CoordinateType.Coordinate32, int.MaxValue, "2147483647", false)]
    [DataRow(CoordinateType.Coordinate32, int.MinValue, "-2147483648", false)]
    [DataRow(CoordinateType.Coordinate32, (long)int.MaxValue + 1, "2147483647", true)]
    [DataRow(CoordinateType.Coordinate32, (long)int.MinValue - 1, "-2147483648", true)]
    [DataRow(CoordinateType.Coordinate32Unqualified, (long)int.MaxValue + 1, "2147483647", true)]
    [DataRow(CoordinateType.Coordinate32Unqualified, (long)int.MinValue - 1, "-2147483648", true)]
    [DataRow(CoordinateType.PositiveCoordinate, 0L, "0", false)]
    [DataRow(CoordinateType.PositiveCoordinate, -1L, "0", true)]
    [DataRow(CoordinateType.PositiveCoordinate, MaxCoordinate, "27273042316900", false)]
    [DataRow(CoordinateType.PositiveCoordinate, MaxCoordinate + 1, "27273042316900", true)]
    [DataRow(CoordinateType.PositiveCoordinate32, -1L, "0", true)]
    [DataRow(CoordinateType.PositiveCoordinate32, int.MaxValue, "2147483647", false)]
    [DataRow(CoordinateType.PositiveCoordinate32, (long)int.MaxValue + 1, "2147483647", true)]
    [DataRow(CoordinateType.LineWidth, 0L, "0", false)]
    [DataRow(CoordinateType.LineWidth, 12_700L, "12700", false)]
    [DataRow(CoordinateType.LineWidth, MaxLineWidth, "20116800", false)]
    [DataRow(CoordinateType.LineWidth, MaxLineWidth + 1, "20116800", true)]
    [DataRow(CoordinateType.LineWidth, -5L, "0", true)]
    public void TryFormatCoordinate_WritesUnqualifiedIntegerClampedToTheRange(CoordinateType type, long emu, string expected, bool expectedClamped)
    {
        Span<char> chars = stackalloc char[32];
        Span<byte> bytes = stackalloc byte[32];

        Assert.IsTrue(OoxmlValues.TryFormatCoordinate(new Length(emu), type, chars, out int charsWritten, out bool charsClamped));
        Assert.IsTrue(OoxmlValues.TryFormatCoordinate(new Length(emu), type, bytes, out int bytesWritten, out bool bytesClamped));

        Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
        Assert.AreEqual(expectedClamped, charsClamped);
        Assert.AreEqual(expectedClamped, bytesClamped);
    }

    [TestMethod]
    [Requirement("FR-CORE-252")]
    [Requirement("FR-CORE-254")]
    public void TryFormatCoordinate_RandomValues_RoundTripThroughParseCoordinateInBothStrictnessModes()
    {
        var random = new Random(40603);
        Span<char> chars = stackalloc char[32];
        Span<byte> bytes = stackalloc byte[32];

        foreach (CoordinateType type in s_coordinateTypes)
        {
            for (int i = 0; i < RandomIterations; i++)
            {
                long emu = NextEmu(random, i);
                Assert.IsTrue(OoxmlValues.TryFormatCoordinate(new Length(emu), type, chars, out int written, out bool clamped));
                Assert.IsTrue(OoxmlValues.TryFormatCoordinate(new Length(emu), type, bytes, out int byteCount, out bool byteClamped));
                string text = chars.Slice(0, written).ToString();
                Assert.AreEqual(text, Encoding.UTF8.GetString(bytes.Slice(0, byteCount)));
                Assert.AreEqual(clamped, byteClamped);

                // The text has no unit suffix and no sign other than a minus.
                Assert.IsTrue(text.All(c => c == '-' || (c >= '0' && c <= '9')), text);

                foreach (ParseStrictness strictness in new[] { ParseStrictness.Lenient, ParseStrictness.Strict })
                {
                    ValueParseResult<Length> parsed = OoxmlValues.ParseCoordinate(text, type, strictness);

                    Assert.AreEqual(ValueParseStatus.Ok, parsed.Status, $"{type} {strictness} {text}");
                    Assert.IsNull(parsed.DiagnosticCode);
                    Assert.AreEqual(Clamp(type, emu), parsed.Value.Emu, $"{type} {strictness} {emu}");
                }

                // Formatting the parsed value again is stable and never reports a clamp.
                Assert.IsTrue(OoxmlValues.TryFormatCoordinate(new Length(Clamp(type, emu)), type, chars, out int again, out bool againClamped));
                Assert.IsFalse(againClamped);
                Assert.AreEqual(text, chars.Slice(0, again).ToString());
            }
        }
    }

    // ---- Angles -----------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-252")]
    [DataRow(AngleType.Angle, 0, "0", false)]
    [DataRow(AngleType.Angle, -5_400_000, "-5400000", false)]
    [DataRow(AngleType.Angle, int.MaxValue, "2147483647", false)]
    [DataRow(AngleType.Angle, int.MinValue, "-2147483648", false)]
    [DataRow(AngleType.FixedAngle, 5_399_999, "5399999", false)]
    [DataRow(AngleType.FixedAngle, -5_399_999, "-5399999", false)]
    [DataRow(AngleType.FixedAngle, 5_400_000, "5399999", true)]
    [DataRow(AngleType.FixedAngle, -5_400_000, "-5399999", true)]
    [DataRow(AngleType.FixedAngle, int.MaxValue, "5399999", true)]
    [DataRow(AngleType.FixedAngle, int.MinValue, "-5399999", true)]
    [DataRow(AngleType.PositiveFixedAngle, 0, "0", false)]
    [DataRow(AngleType.PositiveFixedAngle, 21_599_999, "21599999", false)]
    [DataRow(AngleType.PositiveFixedAngle, 21_600_000, "0", true)]
    [DataRow(AngleType.PositiveFixedAngle, 21_600_001, "1", true)]
    [DataRow(AngleType.PositiveFixedAngle, -1, "21599999", true)]
    [DataRow(AngleType.PositiveFixedAngle, -60_000, "21540000", true)]
    [DataRow(AngleType.PositiveFixedAngle, -21_600_000, "0", true)]
    [DataRow(AngleType.PositiveFixedAngle, int.MinValue, "12516352", true)]
    [DataRow(AngleType.FovAngle, 0, "0", false)]
    [DataRow(AngleType.FovAngle, 10_800_000, "10800000", false)]
    [DataRow(AngleType.FovAngle, 10_800_001, "10800000", true)]
    [DataRow(AngleType.FovAngle, -1, "0", true)]
    public void TryFormatAngle_WritesIntegerMadeValidForTheType(AngleType type, int units, string expected, bool expectedClamped)
    {
        Span<char> chars = stackalloc char[32];
        Span<byte> bytes = stackalloc byte[32];

        Assert.IsTrue(OoxmlValues.TryFormatAngle(new Angle(units), type, chars, out int charsWritten, out bool charsClamped));
        Assert.IsTrue(OoxmlValues.TryFormatAngle(new Angle(units), type, bytes, out int bytesWritten, out bool bytesClamped));

        Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
        Assert.AreEqual(expectedClamped, charsClamped);
        Assert.AreEqual(expectedClamped, bytesClamped);
    }

    [TestMethod]
    [Requirement("FR-CORE-252")]
    public void TryFormatAngle_RandomValues_RoundTripThroughParseAngle()
    {
        var random = new Random(40604);
        Span<char> chars = stackalloc char[32];

        foreach (AngleType type in s_angleTypes)
        {
            for (int i = 0; i < RandomIterations; i++)
            {
                int units = NextInt32(random, i);
                Assert.IsTrue(OoxmlValues.TryFormatAngle(new Angle(units), type, chars, out int written, out bool clamped));
                string text = chars.Slice(0, written).ToString();

                ValueParseResult<Angle> parsed = OoxmlValues.ParseAngle(text, type);

                Assert.AreEqual(ValueParseStatus.Ok, parsed.Status, $"{type} {units} -> {text}");
                Assert.IsNull(parsed.DiagnosticCode);

                // The written value is what the reader makes of the model value, so a file re-read gives the clamped value.
                ValueParseResult<Angle> viaText = OoxmlValues.ParseAngle(units.ToString(CultureInfo.InvariantCulture), type);
                Assert.AreEqual(viaText.Value, parsed.Value, $"{type} {units}");
                Assert.AreEqual(viaText.Status != ValueParseStatus.Ok, clamped, $"{type} {units}");
            }
        }
    }

    // ---- Percentages (FR-CORE-273, FR-CORE-274, FR-CORE-275) --------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-274")]
    [Requirement("FR-CORE-275")]
    [DataRow(0, "0", "0%")]
    [DataRow(1, "1", "0.001%")]
    [DataRow(-1, "-1", "-0.001%")]
    [DataRow(10, "10", "0.01%")]
    [DataRow(100, "100", "0.1%")]
    [DataRow(1_000, "1000", "1%")]
    [DataRow(12_500, "12500", "12.5%")]
    [DataRow(33_333, "33333", "33.333%")]
    [DataRow(75_000, "75000", "75%")]
    [DataRow(100_000, "100000", "100%")]
    [DataRow(-100_000, "-100000", "-100%")]
    [DataRow(-100_500, "-100500", "-100.5%")]
    [DataRow(123_456_789, "123456789", "123456.789%")]
    [DataRow(int.MaxValue, "2147483647", "2147483.647%")]
    [DataRow(int.MinValue, "-2147483648", "-2147483.648%")]
    public void TryFormatPercentage_PercentageType_UsesTheFormOfTheSyntax(int units, string transitional, string strict)
    {
        AssertPercentage(units, PercentageType.Percentage, OoxmlValueSyntax.Transitional, transitional, false);
        AssertPercentage(units, PercentageType.Percentage, OoxmlValueSyntax.Strict, strict, false);
    }

    [TestMethod]
    [Requirement("FR-CORE-273")]
    [DataRow(PercentageType.PositivePercentage, -1, "0", "0%", true)]
    [DataRow(PercentageType.PositivePercentage, int.MinValue, "0", "0%", true)]
    [DataRow(PercentageType.PositivePercentage, 0, "0", "0%", false)]
    [DataRow(PercentageType.PositivePercentage, int.MaxValue, "2147483647", "2147483.647%", false)]
    [DataRow(PercentageType.PositivePercentage, 12_549, "12549", "12.549%", false)]
    [DataRow(PercentageType.FixedPercentage, 12_549, "12549", "12.55%", false)]
    [DataRow(PercentageType.FixedPercentage, -12_544, "-12544", "-12.54%", false)]
    [DataRow(PercentageType.FixedPercentage, -4, "-4", "0%", false)]
    [DataRow(PercentageType.PositiveFixedPercentage, 33_333, "33333", "33.33%", false)]
    [DataRow(PercentageType.PositiveFixedPercentage, 99_999, "99999", "100%", false)]
    [DataRow(PercentageType.FixedPercentage, 100_000, "100000", "100%", false)]
    [DataRow(PercentageType.FixedPercentage, 100_001, "100000", "100%", true)]
    [DataRow(PercentageType.FixedPercentage, -100_000, "-100000", "-100%", false)]
    [DataRow(PercentageType.FixedPercentage, -100_001, "-100000", "-100%", true)]
    [DataRow(PercentageType.FixedPercentage, int.MaxValue, "100000", "100%", true)]
    [DataRow(PercentageType.FixedPercentage, int.MinValue, "-100000", "-100%", true)]
    [DataRow(PercentageType.PositiveFixedPercentage, 0, "0", "0%", false)]
    [DataRow(PercentageType.PositiveFixedPercentage, 100_000, "100000", "100%", false)]
    [DataRow(PercentageType.PositiveFixedPercentage, 100_001, "100000", "100%", true)]
    [DataRow(PercentageType.PositiveFixedPercentage, -1, "0", "0%", true)]
    [DataRow(PercentageType.PositiveFixedPercentage, -100_000, "0", "0%", true)]
    public void TryFormatPercentage_OutOfRange_ClampsAndReports(PercentageType type, int units, string transitional, string strict, bool expectedClamped)
    {
        AssertPercentage(units, type, OoxmlValueSyntax.Transitional, transitional, expectedClamped);
        AssertPercentage(units, type, OoxmlValueSyntax.Strict, strict, expectedClamped);
    }

    [TestMethod]
    [Requirement("FR-CORE-274")]
    public void TryFormatPercentage_EveryUnitOfOneWholeInBothSyntaxes_RoundTripsThroughParsePercentage()
    {
        Span<char> chars = stackalloc char[32];

        foreach (OoxmlValueSyntax syntax in s_syntaxes)
        {
            // The Strict type allows two decimals, a hundredth of a percent (FR-CORE-274).
            int step = syntax == OoxmlValueSyntax.Strict ? 10 : 1;
            for (int units = -100_000; units <= 100_000; units += step)
            {
                Assert.IsTrue(OoxmlValues.TryFormatPercentage(new Ratio(units), PercentageType.FixedPercentage, syntax, chars, out int written, out bool clamped));
                Assert.IsFalse(clamped);
                ReadOnlySpan<char> text = chars.Slice(0, written);

                ValueParseResult<Ratio> parsed = OoxmlValues.ParsePercentage(text, PercentageType.FixedPercentage, syntax);

                if (parsed.Status != ValueParseStatus.Ok || parsed.Value.Units != units || parsed.DiagnosticCode != null)
                {
                    Assert.Fail($"{syntax} {units} -> {text.ToString()} -> {parsed.Status} {parsed.Value.Units}");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-273")]
    [Requirement("FR-CORE-274")]
    [Requirement("FR-CORE-275")]
    public void TryFormatPercentage_RandomValues_RoundTripThroughParsePercentageInBothSyntaxes()
    {
        var random = new Random(40605);
        Span<char> chars = stackalloc char[32];
        Span<byte> bytes = stackalloc byte[32];

        foreach (PercentageType type in s_percentageTypes)
        {
            foreach (OoxmlValueSyntax syntax in s_syntaxes)
            {
                for (int i = 0; i < RandomIterations; i++)
                {
                    int units = NextInt32(random, i);
                    Assert.IsTrue(OoxmlValues.TryFormatPercentage(new Ratio(units), type, syntax, chars, out int written, out bool clamped));
                    Assert.IsTrue(OoxmlValues.TryFormatPercentage(new Ratio(units), type, syntax, bytes, out int byteCount, out bool byteClamped));
                    string text = chars.Slice(0, written).ToString();
                    Assert.AreEqual(text, Encoding.UTF8.GetString(bytes.Slice(0, byteCount)));
                    Assert.AreEqual(clamped, byteClamped);

                    ValueParseResult<Ratio> parsed = OoxmlValues.ParsePercentage(text, type, syntax);

                    Assert.AreEqual(ValueParseStatus.Ok, parsed.Status, $"{type} {syntax} {units} -> {text}");
                    Assert.IsNull(parsed.DiagnosticCode);

                    // The fixed types of the Strict schema take two decimals: the last digit is rounded.
                    bool isRounded = syntax == OoxmlValueSyntax.Strict && type is (PercentageType.FixedPercentage or PercentageType.PositiveFixedPercentage);
                    Assert.IsLessThanOrEqualTo(isRounded ? 5 : 0, Math.Abs(ClampPercentage(type, units) - (long)parsed.Value.Units), $"{type} {syntax} {units}");
                    Assert.AreEqual(syntax == OoxmlValueSyntax.Strict, text.EndsWith('%'), text);
                }
            }
        }
    }

    // ---- Booleans (SR-CORE-042) -------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-CORE-042")]
    public void TryFormatBoolean_WritesOneAndZeroAndRoundTripsThroughBothParsers()
    {
        Span<char> chars = stackalloc char[4];
        Span<byte> bytes = stackalloc byte[4];

        foreach (bool value in new[] { false, true })
        {

            Assert.IsTrue(OoxmlValues.TryFormatBoolean(value, chars, out int charsWritten));
            Assert.IsTrue(OoxmlValues.TryFormatBoolean(value, bytes, out int bytesWritten));

            string expected = value ? "1" : "0";
            Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
            Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
            Assert.AreEqual(value, OoxmlValues.ParseBoolean(expected).Value);
            foreach (OoxmlValueSyntax syntax in s_syntaxes)
            {
                ValueParseResult<bool> onOff = OoxmlValues.ParseOnOff(expected, syntax);

                Assert.AreEqual(ValueParseStatus.Ok, onOff.Status);
                Assert.AreEqual(value, onOff.Value);
            }
        }
    }

    [TestMethod]
    [Requirement("SR-CORE-042")]
    public void TryFormatBooleanWords_WritesTrueAndFalseAndRoundTrips()
    {
        Span<char> chars = stackalloc char[8];
        Span<byte> bytes = stackalloc byte[8];

        foreach (bool value in new[] { false, true })
        {

            Assert.IsTrue(OoxmlValues.TryFormatBooleanWords(value, chars, out int charsWritten));
            Assert.IsTrue(OoxmlValues.TryFormatBooleanWords(value, bytes, out int bytesWritten));

            string expected = value ? "true" : "false";
            Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
            Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
            ValueParseResult<bool> parsed = OoxmlValues.ParseBoolean(expected);
            Assert.AreEqual(ValueParseStatus.Ok, parsed.Status);
            Assert.AreEqual(value, parsed.Value);
        }
    }

    // ---- Hex colors and GUIDs (FR-CORE-280, FR-CORE-281): the existing writers, round-tripped here ------------

    [TestMethod]
    [Requirement("FR-CORE-280")]
    public void TryFormatHexColorRgb_RandomColors_RoundTripAsUppercaseAndAcceptEitherCase()
    {
        var random = new Random(40606);
        Span<char> chars = stackalloc char[6];
        Span<byte> bytes = stackalloc byte[6];

        for (int i = 0; i < RandomIterations; i++)
        {
            var color = new Rgb24((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            Assert.IsTrue(OoxmlValues.TryFormatHexColorRgb(color, chars, out int written));
            Assert.IsTrue(OoxmlValues.TryFormatHexColorRgb(color, bytes, out int byteCount));
            string text = chars.Slice(0, written).ToString();

            Assert.AreEqual(6, written);
            Assert.AreEqual(text, Encoding.UTF8.GetString(bytes.Slice(0, byteCount)));
            Assert.AreEqual(text.ToUpperInvariant(), text);
            Assert.AreEqual(color, OoxmlValues.ParseHexColorRgb(text).Value);
            Assert.AreEqual(color, OoxmlValues.ParseHexColorRgb(text.ToLowerInvariant()).Value);
            Assert.AreEqual(ValueParseStatus.Ok, OoxmlValues.ParseHexColorRgb(text).Status);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-281")]
    public void TryFormatGuid_RandomGuids_RoundTripAsUppercaseBraced()
    {
        var random = new Random(40607);
        Span<char> chars = stackalloc char[38];
        Span<byte> bytes = stackalloc byte[38];
        Span<byte> raw = stackalloc byte[16];

        for (int i = 0; i < RandomIterations; i++)
        {
            random.NextBytes(raw);
            var guid = new Guid(raw);
            Assert.IsTrue(OoxmlValues.TryFormatGuid(guid, chars, out int written));
            Assert.IsTrue(OoxmlValues.TryFormatGuid(guid, bytes, out int byteCount));
            string text = chars.Slice(0, written).ToString();

            Assert.AreEqual(38, written);
            Assert.AreEqual(text, Encoding.UTF8.GetString(bytes.Slice(0, byteCount)));
            Assert.AreEqual(guid.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant(), text);
            ValueParseResult<Guid> parsed = OoxmlValues.ParseGuid(text);
            Assert.AreEqual(ValueParseStatus.Ok, parsed.Status);
            Assert.AreEqual(guid, parsed.Value);
            Assert.AreEqual(guid, OoxmlValues.ParseGuid(text.ToLowerInvariant()).Value);
        }
    }

    // ---- New date-times (FR-CORE-283) -------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-283")]
    [DataRow("2026-12-11T09:30:15+00:00", "2026-12-11T09:30:15Z")]
    [DataRow("2026-12-11T09:30:15+05:30", "2026-12-11T04:00:15Z")]
    [DataRow("2026-12-11T00:30:00+02:00", "2026-12-10T22:30:00Z")]
    [DataRow("2026-12-31T23:30:00-02:00", "2027-01-01T01:30:00Z")]
    [DataRow("2024-02-29T12:00:00.9876543+00:00", "2024-02-29T12:00:00Z")]
    [DataRow("0001-01-01T00:00:00+00:00", "0001-01-01T00:00:00Z")]
    [DataRow("9999-12-31T23:59:59+00:00", "9999-12-31T23:59:59Z")]
    public void TryFormatNewW3cDateTime_WritesUtcSecondsWithZ(string instant, string expected)
    {
        var value = DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);
        Span<char> chars = stackalloc char[32];
        Span<byte> bytes = stackalloc byte[32];

        Assert.IsTrue(OoxmlValues.TryFormatNewW3cDateTime(value, chars, out int charsWritten));
        Assert.IsTrue(OoxmlValues.TryFormatNewW3cDateTime(value, bytes, out int bytesWritten));

        Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString());
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)));
        Assert.AreEqual(20, charsWritten);
    }

    [TestMethod]
    [Requirement("FR-CORE-283")]
    public void TryFormatNewW3cDateTime_RandomInstants_RoundTripThroughParseW3cDateTime()
    {
        var random = new Random(40608);
        Span<char> chars = stackalloc char[32];

        for (int i = 0; i < RandomIterations; i++)
        {
            long ticks = random.NextInt64(DateTime.MinValue.Ticks + TimeSpan.TicksPerDay, DateTime.MaxValue.Ticks - TimeSpan.TicksPerDay);
            var offset = TimeSpan.FromMinutes(random.Next(-14 * 60, (14 * 60) + 1));
            DateTimeOffset value = new DateTimeOffset(ticks, TimeSpan.Zero).ToOffset(offset);

            Assert.IsTrue(OoxmlValues.TryFormatNewW3cDateTime(value, chars, out int written));
            ValueParseResult<W3cDateTime> parsed = OoxmlValues.ParseW3cDateTime(chars.Slice(0, written));

            Assert.AreEqual(ValueParseStatus.Ok, parsed.Status, chars.Slice(0, written).ToString());
            Assert.AreEqual(W3cPrecision.Seconds, parsed.Value.Precision);
            Assert.IsTrue(parsed.Value.HasOffset);
            Assert.AreEqual(TimeSpan.Zero, parsed.Value.Value.Offset);
            Assert.AreEqual(value.UtcTicks - (value.UtcTicks % TimeSpan.TicksPerSecond), parsed.Value.Value.UtcTicks);
            Assert.AreEqual('Z', chars[written - 1]);
        }
    }

    // ---- Destinations, arguments, allocation (FR-CORE-305) ----------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_DestinationTooSmall_ReturnsFalseWritesNothing()
    {
        // each case is the longest text of its kind; the destination is shortened by one.
        AssertTooSmall(
            (d, out w) => OoxmlValues.TryFormatCoordinate(new Length(MinCoordinate), CoordinateType.Coordinate, d, out w, out _),
            (d, out w) => OoxmlValues.TryFormatCoordinate(new Length(MinCoordinate), CoordinateType.Coordinate, d, out w, out _),
            15);
        AssertTooSmall(
            (d, out w) => OoxmlValues.TryFormatAngle(new Angle(int.MinValue), AngleType.Angle, d, out w, out _),
            (d, out w) => OoxmlValues.TryFormatAngle(new Angle(int.MinValue), AngleType.Angle, d, out w, out _),
            11);
        AssertTooSmall(
            (d, out w) => OoxmlValues.TryFormatPercentage(new Ratio(int.MinValue), PercentageType.Percentage, OoxmlValueSyntax.Strict, d, out w, out _),
            (d, out w) => OoxmlValues.TryFormatPercentage(new Ratio(int.MinValue), PercentageType.Percentage, OoxmlValueSyntax.Strict, d, out w, out _),
            13);
        AssertTooSmall(
            (d, out w) => OoxmlValues.TryFormatPercentage(new Ratio(int.MinValue), PercentageType.Percentage, OoxmlValueSyntax.Transitional, d, out w, out _),
            (d, out w) => OoxmlValues.TryFormatPercentage(new Ratio(int.MinValue), PercentageType.Percentage, OoxmlValueSyntax.Transitional, d, out w, out _),
            11);
        AssertTooSmall(
            (d, out w) => OoxmlValues.TryFormatBoolean(true, d, out w),
            (d, out w) => OoxmlValues.TryFormatBoolean(true, d, out w),
            1);
        AssertTooSmall(
            (d, out w) => OoxmlValues.TryFormatBooleanWords(false, d, out w),
            (d, out w) => OoxmlValues.TryFormatBooleanWords(false, d, out w),
            5);
        AssertTooSmall(
            (d, out w) => OoxmlValues.TryFormatNewW3cDateTime(DateTimeOffset.UnixEpoch, d, out w),
            (d, out w) => OoxmlValues.TryFormatNewW3cDateTime(DateTimeOffset.UnixEpoch, d, out w),
            20);
    }

    [TestMethod]
    public void TryFormat_UndefinedEnumMembers_Throw()
    {
        char[] chars = new char[32];
        byte[] bytes = new byte[32];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.TryFormatCoordinate(default, (CoordinateType)99, chars, out _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.TryFormatCoordinate(default, (CoordinateType)(-1), bytes, out _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.TryFormatAngle(default, (AngleType)99, chars, out _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.TryFormatAngle(default, (AngleType)99, bytes, out _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.TryFormatPercentage(default, (PercentageType)99, OoxmlValueSyntax.Strict, chars, out _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.TryFormatPercentage(default, PercentageType.Percentage, (OoxmlValueSyntax)99, bytes, out _, out _));
    }

    [TestMethod]
    [Requirement("FR-CORE-305")]
    public void TryFormat_SimpleTypes_AllocateNothing()
    {
        char[] chars = new char[48];
        byte[] bytes = new byte[48];

        // Warm up so that JIT and static initialization are not measured.
        Exercise(chars, bytes);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Exercise(chars, bytes);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);

        static void Exercise(char[] chars, byte[] bytes)
        {
            _ = OoxmlValues.TryFormatCoordinate(new Length(MinCoordinate - 1), CoordinateType.Coordinate, chars, out _, out _);
            _ = OoxmlValues.TryFormatCoordinate(new Length(12_700), CoordinateType.LineWidth, bytes, out _, out _);
            _ = OoxmlValues.TryFormatAngle(new Angle(-60_000), AngleType.PositiveFixedAngle, chars, out _, out _);
            _ = OoxmlValues.TryFormatAngle(new Angle(5_400_000), AngleType.FixedAngle, bytes, out _, out _);
            _ = OoxmlValues.TryFormatPercentage(new Ratio(33_333), PercentageType.Percentage, OoxmlValueSyntax.Strict, chars, out _, out _);
            _ = OoxmlValues.TryFormatPercentage(new Ratio(int.MinValue), PercentageType.Percentage, OoxmlValueSyntax.Transitional, bytes, out _, out _);
            _ = OoxmlValues.TryFormatBoolean(true, chars, out _);
            _ = OoxmlValues.TryFormatBooleanWords(false, bytes, out _);
            _ = OoxmlValues.TryFormatNewW3cDateTime(DateTimeOffset.UnixEpoch, chars, out _);
            _ = OoxmlValues.TryFormatNewW3cDateTime(DateTimeOffset.UnixEpoch, bytes, out _);
            _ = OoxmlValues.TryFormatCoordinate(default, CoordinateType.Coordinate, chars.AsSpan(0, 0), out _, out _);
        }
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private delegate bool TryFormat<T>(Span<T> destination, out int written);

    private static void AssertTooSmall(TryFormat<char> utf16, TryFormat<byte> utf8, int fullLength)
    {
        Span<char> chars = stackalloc char[32];
        Span<byte> bytes = stackalloc byte[32];

        Assert.IsTrue(utf16(chars, out int charsWritten));
        Assert.IsTrue(utf8(bytes, out int bytesWritten));
        Assert.AreEqual(fullLength, charsWritten);
        Assert.AreEqual(fullLength, bytesWritten);

        // One character short: false, nothing written, and the sentinel survives.
        chars.Fill('#');
        bytes.Fill((byte)'#');
        Assert.IsFalse(utf16(chars.Slice(0, fullLength - 1), out charsWritten));
        Assert.IsFalse(utf8(bytes.Slice(0, fullLength - 1), out bytesWritten));
        Assert.AreEqual(0, charsWritten);
        Assert.AreEqual(0, bytesWritten);
        Assert.IsTrue(chars.IndexOfAnyExcept('#') < 0);
        Assert.IsTrue(bytes.IndexOfAnyExcept((byte)'#') < 0);

        // Exactly the right size is enough.
        Assert.IsTrue(utf16(chars.Slice(0, fullLength), out charsWritten));
        Assert.IsTrue(utf8(bytes.Slice(0, fullLength), out bytesWritten));
        Assert.AreEqual(fullLength, charsWritten);
        Assert.AreEqual(fullLength, bytesWritten);
    }

    private static void AssertPercentage(int units, PercentageType type, OoxmlValueSyntax syntax, string expected, bool expectedClamped)
    {
        Span<char> chars = stackalloc char[32];
        Span<byte> bytes = stackalloc byte[32];

        Assert.IsTrue(OoxmlValues.TryFormatPercentage(new Ratio(units), type, syntax, chars, out int charsWritten, out bool charsClamped));
        Assert.IsTrue(OoxmlValues.TryFormatPercentage(new Ratio(units), type, syntax, bytes, out int bytesWritten, out bool bytesClamped));

        Assert.AreEqual(expected, chars.Slice(0, charsWritten).ToString(), $"{type} {syntax} {units}");
        Assert.AreEqual(expected, Encoding.UTF8.GetString(bytes.Slice(0, bytesWritten)), $"{type} {syntax} {units}");
        Assert.AreEqual(expectedClamped, charsClamped, $"{type} {syntax} {units}");
        Assert.AreEqual(expectedClamped, bytesClamped, $"{type} {syntax} {units}");
    }

    private static long Clamp(CoordinateType type, long emu)
    {
        long min;
        long max;
        switch (type)
        {
            case CoordinateType.Coordinate:
            case CoordinateType.CoordinateUnqualified:
                min = MinCoordinate;
                max = MaxCoordinate;
                break;
            case CoordinateType.Coordinate32:
            case CoordinateType.Coordinate32Unqualified:
                min = int.MinValue;
                max = int.MaxValue;
                break;
            case CoordinateType.PositiveCoordinate:
                min = 0;
                max = MaxCoordinate;
                break;
            case CoordinateType.PositiveCoordinate32:
                min = 0;
                max = int.MaxValue;
                break;
            default:
                min = 0;
                max = MaxLineWidth;
                break;
        }

        return Math.Clamp(emu, min, max);
    }

    private static int ClampPercentage(PercentageType type, int units)
    {
        return type switch
        {
            PercentageType.Percentage => units,
            PercentageType.PositivePercentage => Math.Max(units, 0),
            PercentageType.FixedPercentage => Math.Clamp(units, -100_000, 100_000),
            _ => Math.Clamp(units, 0, 100_000),
        };
    }

    // Mixes edge values with values spread over the whole range and over a small range, so that every digit count occurs.
    private static long NextEmu(Random random, int iteration)
    {
        switch (iteration % 8)
        {
            case 0:
                return random.NextInt64(MinCoordinate - 1_000_000, MaxCoordinate + 1_000_000);
            case 1:
                return random.NextInt64(-1_000_000, 1_000_000);
            case 2:
                return random.NextInt64(int.MinValue - 1_000L, (long)int.MaxValue + 1_000);
            case 3:
                return random.NextInt64(MaxLineWidth - 1_000, MaxLineWidth + 1_000);
            case 4:
                return random.NextInt64(-100, 101);
            case 5:
                return random.NextInt64(long.MinValue, long.MaxValue);
            case 6:
                return random.Next(2) == 0 ? MinCoordinate + random.Next(-2, 3) : MaxCoordinate + random.Next(-2, 3);
            default:
                return random.Next(-914_400 * 100, 914_400 * 100);
        }
    }

    private static int NextInt32(Random random, int iteration)
    {
        switch (iteration % 6)
        {
            case 0:
                return random.Next(int.MinValue, int.MaxValue);
            case 1:
                return random.Next(-30_000_000, 30_000_000);
            case 2:
                return random.Next(-200_000, 200_000);
            case 3:
                return random.Next(2) == 0 ? int.MinValue + random.Next(0, 3) : int.MaxValue - random.Next(0, 3);
            case 4:
                return (random.Next(-8, 9) * 5_400_000) + random.Next(-2, 3);
            default:
                return (random.Next(-3, 4) * 100_000) + random.Next(-2, 3);
        }
    }
}
