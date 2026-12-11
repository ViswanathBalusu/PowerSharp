// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ComplexTypeCodecTests
{
    private const string InvalidValue = "PS0410";
    private const string ValueClamped = "PS0411";
    private const string NonCanonicalValue = "PS0412";
    private const string PrecisionReduced = "PS0413";

    private const long CoordinateMin = -27_273_042_329_600L;
    private const long CoordinateMax = 27_273_042_316_900L;

    private static readonly ParseStrictness[] s_strictnesses = [ParseStrictness.Lenient, ParseStrictness.Strict];

    private static readonly OoxmlValueSyntax[] s_syntaxes = [OoxmlValueSyntax.Transitional, OoxmlValueSyntax.Strict];

    // ---- CT_Point2D ----

    [TestMethod]
    [Requirement("FR-CORE-287")]
    [Requirement("SR-CORE-045")]
    [DataRow("914400", "-457200", 914_400L, -457_200L)]
    [DataRow("0", "0", 0L, 0L)]
    [DataRow(" 12 ", "\t-3\r\n", 12L, -3L)]
    [DataRow("1in", "-0.5in", 914_400L, -457_200L)]
    [DataRow("-27273042329600", "27273042316900", CoordinateMin, CoordinateMax)]
    public void ParsePoint2D_ValidAttributes_AreOkInBothModes(string x, string y, long expectedX, long expectedY)
    {
        foreach (ParseStrictness strictness in s_strictnesses)
        {
            ValueParseResult<Point2D> result = OoxmlValues.ParsePoint2D(x, y, strictness);

            Assert.AreEqual(ValueParseStatus.Ok, result.Status, x + "," + y);
            Assert.IsNull(result.DiagnosticCode);
            Assert.AreEqual(new Point2D(new Length(expectedX), new Length(expectedY)), result.Value);
        }
    }

    [TestMethod]
    [Requirement("SR-CORE-045")]
    public void ParsePoint2D_AcceptsTheFullCoordinateRange_AndClampsBeyondIt()
    {
        ValueParseResult<Point2D> beyond = OoxmlValues.ParsePoint2D("-27273042329601", "27273042316901", ParseStrictness.Lenient);

        Assert.AreEqual(ValueParseStatus.Clamped, beyond.Status);
        Assert.AreEqual(ValueClamped, beyond.DiagnosticCode);
        Assert.AreEqual(new Point2D(Length.MinCoordinate, Length.MaxCoordinate), beyond.Value);

        ValueParseResult<Point2D> clampedAndRounded = OoxmlValues.ParsePoint2D("1.5", "99999999999999999999", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, clampedAndRounded.Status);
        Assert.AreEqual(ValueClamped, clampedAndRounded.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-287")]
    public void ParsePoint2D_LenientAndStrictDifferOnFractions()
    {
        ValueParseResult<Point2D> lenient = OoxmlValues.ParsePoint2D("1.5", "2", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Rounded, lenient.Status);
        Assert.AreEqual(NonCanonicalValue, lenient.DiagnosticCode);
        Assert.AreEqual(new Point2D(new Length(2), new Length(2)), lenient.Value);

        ValueParseResult<Point2D> strict = OoxmlValues.ParsePoint2D("1.5", "2", ParseStrictness.Strict);
        Assert.AreEqual(ValueParseStatus.Invalid, strict.Status);
        Assert.AreEqual(InvalidValue, strict.DiagnosticCode);
        Assert.AreEqual(default, strict.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-287")]
    [Requirement("FR-CORE-240")]
    public void ParsePoint2D_MissingAttributes_AreEmptyWhenBothMissingAndInvalidWhenOneIs()
    {
        ValueParseResult<Point2D> both = OoxmlValues.ParsePoint2D(default, " ", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Empty, both.Status);
        Assert.IsNull(both.DiagnosticCode);

        ValueParseResult<Point2D> one = OoxmlValues.ParsePoint2D("5", default, ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Invalid, one.Status);
        Assert.AreEqual(InvalidValue, one.DiagnosticCode);
        Assert.AreEqual(default, one.Value);

        ValueParseResult<Point2D> malformed = OoxmlValues.ParsePoint2D("abc", "5", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Invalid, malformed.Status);
        Assert.AreEqual(InvalidValue, malformed.DiagnosticCode);

        ValueParseResult<Point2D> badMeasure = OoxmlValues.ParsePoint2D("5", "1xx", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Invalid, badMeasure.Status);
    }

    [TestMethod]
    [Requirement("FR-CORE-287")]
    public void ParsePoint2D_CombinesTheMostSevereStatus()
    {
        ValueParseResult<Point2D> result = OoxmlValues.ParsePoint2D("1.4", "99999999999999999999", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, result.Status);
        Assert.AreEqual(ValueClamped, result.DiagnosticCode);
        Assert.AreEqual(1, result.Value.X.Emu);
        Assert.AreEqual(CoordinateMax, result.Value.Y.Emu);

        ValueParseResult<Point2D> rounded = OoxmlValues.ParsePoint2D("5", "1.4", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Rounded, rounded.Status);
        Assert.AreEqual(NonCanonicalValue, rounded.DiagnosticCode);
    }

    // ---- CT_PositiveSize2D ----

    [TestMethod]
    [Requirement("FR-CORE-287")]
    [Requirement("SR-CORE-045")]
    [DataRow("9144000", "6858000", 9_144_000L, 6_858_000L)]
    [DataRow("0", "0", 0L, 0L)]
    [DataRow("27273042316900", "1", CoordinateMax, 1L)]
    public void ParsePositiveSize2D_ValidAttributes_AreOk(string cx, string cy, long expectedWidth, long expectedHeight)
    {
        foreach (ParseStrictness strictness in s_strictnesses)
        {
            ValueParseResult<Size2D> result = OoxmlValues.ParsePositiveSize2D(cx, cy, strictness);

            Assert.AreEqual(ValueParseStatus.Ok, result.Status);
            Assert.IsNull(result.DiagnosticCode);
            Assert.AreEqual(new Size2D(new Length(expectedWidth), new Length(expectedHeight)), result.Value);
        }
    }

    [TestMethod]
    [Requirement("SR-CORE-045")]
    [DataRow("-1", "5", 0L, 5L)]
    [DataRow("5", "-1", 5L, 0L)]
    [DataRow("-9144000", "-6858000", 0L, 0L)]
    [DataRow("-99999999999999999999", "0", 0L, 0L)]
    [DataRow("27273042316901", "5", CoordinateMax, 5L)]
    public void ParsePositiveSize2D_NegativeOrTooLarge_IsClampedWithPS0411(string cx, string cy, long expectedWidth, long expectedHeight)
    {
        foreach (ParseStrictness strictness in s_strictnesses)
        {
            ValueParseResult<Size2D> result = OoxmlValues.ParsePositiveSize2D(cx, cy, strictness);

            Assert.AreEqual(ValueParseStatus.Clamped, result.Status, cx + "," + cy);
            Assert.AreEqual(ValueClamped, result.DiagnosticCode, cx + "," + cy);
            Assert.AreEqual(new Size2D(new Length(expectedWidth), new Length(expectedHeight)), result.Value);
            Assert.IsTrue(result.Value.IsNonNegative);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-287")]
    public void ParsePositiveSize2D_MissingAndMalformedAttributes()
    {
        Assert.AreEqual(ValueParseStatus.Empty, OoxmlValues.ParsePositiveSize2D(default, default, ParseStrictness.Lenient).Status);

        ValueParseResult<Size2D> missing = OoxmlValues.ParsePositiveSize2D("5", " ", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Invalid, missing.Status);
        Assert.AreEqual(InvalidValue, missing.DiagnosticCode);

        ValueParseResult<Size2D> malformed = OoxmlValues.ParsePositiveSize2D("5", "1 2", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Invalid, malformed.Status);
        Assert.AreEqual(default, malformed.Value);
    }

    // ---- CT_RelativeRect ----

    [TestMethod]
    [Requirement("FR-CORE-287")]
    [Requirement("SR-CORE-043")]
    public void ParseRelativeRect_NoAttributes_IsNoneAndOk()
    {
        foreach (OoxmlValueSyntax syntax in s_syntaxes)
        {
            ValueParseResult<RelativeRect> result = OoxmlValues.ParseRelativeRect(default, default, default, default, syntax);

            Assert.AreEqual(ValueParseStatus.Ok, result.Status);
            Assert.IsNull(result.DiagnosticCode);
            Assert.AreEqual(RelativeRect.None, result.Value);
            Assert.IsTrue(result.HasValue);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-287")]
    public void ParseRelativeRect_MissingAttributesDefaultToZero()
    {
        ValueParseResult<RelativeRect> transitional = OoxmlValues.ParseRelativeRect("10000", default, "-25000", " ", OoxmlValueSyntax.Transitional);
        Assert.AreEqual(ValueParseStatus.Ok, transitional.Status);
        Assert.AreEqual(new RelativeRect(new Ratio(10_000), Ratio.Zero, new Ratio(-25_000), Ratio.Zero), transitional.Value);

        ValueParseResult<RelativeRect> strict = OoxmlValues.ParseRelativeRect(default, "12.5%", default, "100%", OoxmlValueSyntax.Strict);
        Assert.AreEqual(ValueParseStatus.Ok, strict.Status);
        Assert.AreEqual(new RelativeRect(Ratio.Zero, new Ratio(12_500), Ratio.Zero, new Ratio(100_000)), strict.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-287")]
    [Requirement("SR-CORE-041")]
    public void ParseRelativeRect_FollowsTheSyntaxOfThePackage()
    {
        ValueParseResult<RelativeRect> transitionalPercent = OoxmlValues.ParseRelativeRect("10%", default, default, default, OoxmlValueSyntax.Transitional);
        Assert.AreEqual(ValueParseStatus.Ok, transitionalPercent.Status);
        Assert.AreEqual(new Ratio(10_000), transitionalPercent.Value.Left);

        ValueParseResult<RelativeRect> strictInteger = OoxmlValues.ParseRelativeRect("10000", default, default, default, OoxmlValueSyntax.Strict);
        Assert.AreEqual(ValueParseStatus.NonCanonical, strictInteger.Status);
        Assert.AreEqual(NonCanonicalValue, strictInteger.DiagnosticCode);
        Assert.AreEqual(new Ratio(10_000), strictInteger.Value.Left);
    }

    [TestMethod]
    [Requirement("FR-CORE-287")]
    public void ParseRelativeRect_CombinesStatusesAndRejectsInvalidAttributes()
    {
        ValueParseResult<RelativeRect> rounded = OoxmlValues.ParseRelativeRect("10000", "33.3335%", default, default, OoxmlValueSyntax.Transitional);
        Assert.AreEqual(ValueParseStatus.Rounded, rounded.Status);
        Assert.AreEqual(PrecisionReduced, rounded.DiagnosticCode);
        Assert.AreEqual(new Ratio(33_334), rounded.Value.Top);

        ValueParseResult<RelativeRect> invalid = OoxmlValues.ParseRelativeRect("10000", "abc", default, default, OoxmlValueSyntax.Transitional);
        Assert.AreEqual(ValueParseStatus.Invalid, invalid.Status);
        Assert.AreEqual(InvalidValue, invalid.DiagnosticCode);
        Assert.AreEqual(default, invalid.Value);

        ValueParseResult<RelativeRect> beyond = OoxmlValues.ParseRelativeRect("2147483648", default, default, "1", OoxmlValueSyntax.Transitional);
        Assert.AreEqual(ValueParseStatus.Clamped, beyond.Status);
        Assert.AreEqual(ValueClamped, beyond.DiagnosticCode);
        Assert.AreEqual(int.MaxValue, beyond.Value.Left.Units);
        Assert.AreEqual(1, beyond.Value.Bottom.Units);
    }

    // ---- CT_Ratio ----

    [TestMethod]
    [Requirement("FR-CORE-287")]
    [Requirement("SR-CORE-044")]
    [DataRow("1", "1", 1L, 1L)]
    [DataRow("100", "100", 100L, 100L)]
    [DataRow("-3", "6", -3L, 6L)]
    [DataRow("3", "-6", 3L, -6L)]
    [DataRow("0", "5", 0L, 5L)]
    [DataRow("1", "0", 1L, 0L)]
    [DataRow(" 7 ", "9", 7L, 9L)]
    [DataRow("-9223372036854775808", "9223372036854775807", long.MinValue, long.MaxValue)]
    public void ParseRational_KeepsThePairExactlyAsWritten(string n, string d, long expectedN, long expectedD)
    {
        foreach (ParseStrictness strictness in s_strictnesses)
        {
            ValueParseResult<Rational> result = OoxmlValues.ParseRational(n, d, strictness);

            Assert.AreEqual(ValueParseStatus.Ok, result.Status, n + "/" + d);
            Assert.IsNull(result.DiagnosticCode);
            Assert.AreEqual(new Rational(expectedN, expectedD), result.Value);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-287")]
    public void ParseRational_OutOfRangeFractionalMissingAndMalformed()
    {
        ValueParseResult<Rational> beyond = OoxmlValues.ParseRational("9223372036854775808", "-9223372036854775809", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Clamped, beyond.Status);
        Assert.AreEqual(ValueClamped, beyond.DiagnosticCode);
        Assert.AreEqual(new Rational(long.MaxValue, long.MinValue), beyond.Value);

        ValueParseResult<Rational> fractional = OoxmlValues.ParseRational("1.5", "2", ParseStrictness.Lenient);
        Assert.AreEqual(ValueParseStatus.Rounded, fractional.Status);
        Assert.AreEqual(NonCanonicalValue, fractional.DiagnosticCode);
        Assert.AreEqual(new Rational(2, 2), fractional.Value);

        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseRational("1.5", "2", ParseStrictness.Strict).Status);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseRational("1", "x", ParseStrictness.Lenient).Status);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseRational("1", default, ParseStrictness.Lenient).Status);
        Assert.AreEqual(ValueParseStatus.Empty, OoxmlValues.ParseRational(default, default, ParseStrictness.Lenient).Status);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.ParseRational("1", "1", (ParseStrictness)99));
    }

    // ---- Formatting ----

    [TestMethod]
    [Requirement("FR-CORE-287")]
    [Requirement("FR-CORE-254")]
    public void TryFormatPoint2D_WritesUnqualifiedIntegersAndClamps()
    {
        char[] x = new char[32];
        char[] y = new char[32];

        Assert.IsTrue(OoxmlValues.TryFormatPoint2D(new Point2D(new Length(914_400), new Length(-457_200)), x, out int xWritten, y, out int yWritten, out bool clamped));
        Assert.AreEqual("914400", new string(x, 0, xWritten));
        Assert.AreEqual("-457200", new string(y, 0, yWritten));
        Assert.IsFalse(clamped);

        Assert.IsTrue(OoxmlValues.TryFormatPoint2D(new Point2D(new Length(long.MinValue), new Length(long.MaxValue)), x, out xWritten, y, out yWritten, out clamped));
        Assert.AreEqual("-27273042329600", new string(x, 0, xWritten));
        Assert.AreEqual("27273042316900", new string(y, 0, yWritten));
        Assert.IsTrue(clamped);

        Assert.IsTrue(OoxmlValues.TryFormatPoint2D(new Point2D(Length.MinCoordinate, Length.MaxCoordinate), x, out xWritten, y, out yWritten, out clamped));
        Assert.IsFalse(clamped);
    }

    [TestMethod]
    [Requirement("FR-CORE-287")]
    public void TryFormatPoint2D_Utf8MatchesUtf16()
    {
        byte[] x = new byte[32];
        byte[] y = new byte[32];

        Assert.IsTrue(OoxmlValues.TryFormatPoint2D(new Point2D(new Length(12), new Length(-34)), x, out int xWritten, y, out int yWritten, out bool clamped));
        Assert.AreEqual("12", Encoding.ASCII.GetString(x, 0, xWritten));
        Assert.AreEqual("-34", Encoding.ASCII.GetString(y, 0, yWritten));
        Assert.IsFalse(clamped);
    }

    [TestMethod]
    [Requirement("FR-CORE-287")]
    public void TryFormatPoint2D_DestinationTooSmall_WritesNothing()
    {
        char[] x = new char[6];
        char[] y = new char[1];
        Array.Fill(x, '#');
        Array.Fill(y, '#');

        Assert.IsFalse(OoxmlValues.TryFormatPoint2D(new Point2D(new Length(914_400), new Length(-5)), x, out int xWritten, y, out int yWritten, out _));

        Assert.AreEqual(0, xWritten);
        Assert.AreEqual(0, yWritten);
        Assert.AreEqual("######", new string(x));
        Assert.AreEqual("#", new string(y));

        Assert.IsTrue(OoxmlValues.TryFormatPoint2D(new Point2D(new Length(914_400), new Length(5)), x, out xWritten, y, out yWritten, out _));
        Assert.AreEqual(6, xWritten);
        Assert.AreEqual(1, yWritten);
    }

    [TestMethod]
    [Requirement("SR-CORE-045")]
    [Requirement("FR-CORE-287")]
    public void TryFormatPositiveSize2D_NegativeExtentsAreWrittenAsZeroAndReported()
    {
        char[] cx = new char[32];
        char[] cy = new char[32];

        Assert.IsTrue(OoxmlValues.TryFormatPositiveSize2D(new Size2D(new Length(9_144_000), new Length(6_858_000)), cx, out int cxWritten, cy, out int cyWritten, out bool clamped));
        Assert.AreEqual("9144000", new string(cx, 0, cxWritten));
        Assert.AreEqual("6858000", new string(cy, 0, cyWritten));
        Assert.IsFalse(clamped);

        Assert.IsTrue(OoxmlValues.TryFormatPositiveSize2D(new Size2D(new Length(-1), new Length(long.MaxValue)), cx, out cxWritten, cy, out cyWritten, out clamped));
        Assert.AreEqual("0", new string(cx, 0, cxWritten));
        Assert.AreEqual("27273042316900", new string(cy, 0, cyWritten));
        Assert.IsTrue(clamped);

        byte[] bx = new byte[32];
        byte[] by = new byte[32];
        Assert.IsTrue(OoxmlValues.TryFormatPositiveSize2D(new Size2D(new Length(-7), new Length(8)), bx, out int bxWritten, by, out int byWritten, out clamped));
        Assert.AreEqual("0", Encoding.ASCII.GetString(bx, 0, bxWritten));
        Assert.AreEqual("8", Encoding.ASCII.GetString(by, 0, byWritten));
        Assert.IsTrue(clamped);
    }

    [TestMethod]
    [Requirement("SR-CORE-044")]
    [Requirement("FR-CORE-287")]
    public void TryFormatRational_WritesThePairAsStored()
    {
        char[] n = new char[32];
        char[] d = new char[32];

        Assert.IsTrue(OoxmlValues.TryFormatRational(new Rational(100, 100), n, out int nWritten, d, out int dWritten));
        Assert.AreEqual("100", new string(n, 0, nWritten));
        Assert.AreEqual("100", new string(d, 0, dWritten));

        Assert.IsTrue(OoxmlValues.TryFormatRational(new Rational(long.MinValue, 0), n, out nWritten, d, out dWritten));
        Assert.AreEqual("-9223372036854775808", new string(n, 0, nWritten));
        Assert.AreEqual("0", new string(d, 0, dWritten));

        byte[] bn = new byte[32];
        byte[] bd = new byte[32];
        Assert.IsTrue(OoxmlValues.TryFormatRational(new Rational(-3, 6), bn, out int bnWritten, bd, out int bdWritten));
        Assert.AreEqual("-3", Encoding.ASCII.GetString(bn, 0, bnWritten));
        Assert.AreEqual("6", Encoding.ASCII.GetString(bd, 0, bdWritten));

        Assert.IsFalse(OoxmlValues.TryFormatRational(new Rational(100, 100), new char[2], out nWritten, d, out dWritten));
        Assert.AreEqual(0, nWritten);
        Assert.AreEqual(0, dWritten);
    }

    [TestMethod]
    [Requirement("SR-CORE-043")]
    [Requirement("FR-CORE-274")]
    public void TryFormatRelativeRect_OmitsZeroAttributesAndFollowsTheSyntax()
    {
        RelativeRect rect = new(new Ratio(10_000), Ratio.Zero, new Ratio(-25_000), new Ratio(33_333));
        char[] l = new char[32];
        char[] t = new char[32];
        char[] r = new char[32];
        char[] b = new char[32];

        Assert.IsTrue(OoxmlValues.TryFormatRelativeRect(rect, OoxmlValueSyntax.Transitional, l, out int lw, t, out int tw, r, out int rw, b, out int bw));
        Assert.AreEqual("10000", new string(l, 0, lw));
        Assert.AreEqual(0, tw);
        Assert.AreEqual("-25000", new string(r, 0, rw));
        Assert.AreEqual("33333", new string(b, 0, bw));

        Assert.IsTrue(OoxmlValues.TryFormatRelativeRect(rect, OoxmlValueSyntax.Strict, l, out lw, t, out tw, r, out rw, b, out bw));
        Assert.AreEqual("10%", new string(l, 0, lw));
        Assert.AreEqual(0, tw);
        Assert.AreEqual("-25%", new string(r, 0, rw));
        Assert.AreEqual("33.333%", new string(b, 0, bw));

        Assert.IsTrue(OoxmlValues.TryFormatRelativeRect(RelativeRect.None, OoxmlValueSyntax.Strict, l, out lw, t, out tw, r, out rw, b, out bw));
        Assert.AreEqual(0, lw + tw + rw + bw);

        Assert.IsTrue(OoxmlValues.TryFormatRelativeRect(new RelativeRect(new Ratio(1), new Ratio(-1), new Ratio(int.MinValue), new Ratio(int.MaxValue)), OoxmlValueSyntax.Strict, l, out lw, t, out tw, r, out rw, b, out bw));
        Assert.AreEqual("0.001%", new string(l, 0, lw));
        Assert.AreEqual("-0.001%", new string(t, 0, tw));
        Assert.AreEqual("-2147483.648%", new string(r, 0, rw));
        Assert.AreEqual("2147483.647%", new string(b, 0, bw));
    }

    [TestMethod]
    [Requirement("SR-CORE-043")]
    public void TryFormatRelativeRect_Utf8AndSmallDestinations()
    {
        RelativeRect rect = new(new Ratio(12_500), Ratio.Zero, Ratio.Zero, new Ratio(-100_000));
        byte[] l = new byte[32];
        byte[] t = new byte[32];
        byte[] r = new byte[32];
        byte[] b = new byte[32];

        Assert.IsTrue(OoxmlValues.TryFormatRelativeRect(rect, OoxmlValueSyntax.Strict, l, out int lw, t, out int tw, r, out int rw, b, out int bw));
        Assert.AreEqual("12.5%", Encoding.ASCII.GetString(l, 0, lw));
        Assert.AreEqual(0, tw);
        Assert.AreEqual(0, rw);
        Assert.AreEqual("-100%", Encoding.ASCII.GetString(b, 0, bw));

        Assert.IsFalse(OoxmlValues.TryFormatRelativeRect(rect, OoxmlValueSyntax.Strict, new byte[3], out lw, t, out tw, r, out rw, b, out bw));
        Assert.AreEqual(0, lw + tw + rw + bw);

        // A zero attribute needs no room at all.
        Assert.IsTrue(OoxmlValues.TryFormatRelativeRect(rect, OoxmlValueSyntax.Strict, l, out lw, Span<byte>.Empty, out tw, Span<byte>.Empty, out rw, b, out bw));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OoxmlValues.TryFormatRelativeRect(rect, (OoxmlValueSyntax)9, new byte[32], out _, new byte[32], out _, new byte[32], out _, new byte[32], out _));
    }

    // ---- Round trips ----

    [TestMethod]
    [Requirement("FR-CORE-287")]
    [Requirement("SR-CORE-043")]
    [Requirement("SR-CORE-044")]
    public void ComplexTypes_RandomValues_RoundTripThroughFormatAndParse()
    {
        Random random = TestRandom.Create();
        char[] first = new char[40];
        char[] second = new char[40];
        char[] third = new char[40];
        char[] fourth = new char[40];

        for (int sample = 0; sample < 20_000; sample++)
        {
            Point2D point = new(new Length(RandomLong(random, CoordinateMin, CoordinateMax)), new Length(RandomLong(random, CoordinateMin, CoordinateMax)));
            Assert.IsTrue(OoxmlValues.TryFormatPoint2D(point, first, out int a, second, out int b, out bool clamped));
            Assert.IsFalse(clamped);
            ValueParseResult<Point2D> parsedPoint = OoxmlValues.ParsePoint2D(first.AsSpan(0, a), second.AsSpan(0, b), ParseStrictness.Strict);
            Assert.AreEqual(ValueParseStatus.Ok, parsedPoint.Status);
            Assert.AreEqual(point, parsedPoint.Value);

            Size2D size = new(new Length(RandomLong(random, 0, CoordinateMax)), new Length(RandomLong(random, 0, CoordinateMax)));
            Assert.IsTrue(OoxmlValues.TryFormatPositiveSize2D(size, first, out a, second, out b, out clamped));
            Assert.IsFalse(clamped);
            ValueParseResult<Size2D> parsedSize = OoxmlValues.ParsePositiveSize2D(first.AsSpan(0, a), second.AsSpan(0, b), ParseStrictness.Strict);
            Assert.AreEqual(ValueParseStatus.Ok, parsedSize.Status);
            Assert.AreEqual(size, parsedSize.Value);

            Rational ratio = new(RandomLong(random, long.MinValue, long.MaxValue), RandomLong(random, long.MinValue, long.MaxValue));
            Assert.IsTrue(OoxmlValues.TryFormatRational(ratio, first, out a, second, out b));
            ValueParseResult<Rational> parsedRatio = OoxmlValues.ParseRational(first.AsSpan(0, a), second.AsSpan(0, b), ParseStrictness.Strict);
            Assert.AreEqual(ValueParseStatus.Ok, parsedRatio.Status);
            Assert.AreEqual(ratio, parsedRatio.Value);

            RelativeRect rect = new(RandomRatio(random), RandomRatio(random), RandomRatio(random), RandomRatio(random));
            foreach (OoxmlValueSyntax syntax in s_syntaxes)
            {
                Assert.IsTrue(OoxmlValues.TryFormatRelativeRect(rect, syntax, first, out a, second, out b, third, out int c, fourth, out int d));
                ValueParseResult<RelativeRect> parsedRect = OoxmlValues.ParseRelativeRect(first.AsSpan(0, a), second.AsSpan(0, b), third.AsSpan(0, c), fourth.AsSpan(0, d), syntax);
                Assert.AreEqual(ValueParseStatus.Ok, parsedRect.Status, syntax.ToString());
                Assert.AreEqual(rect, parsedRect.Value, syntax.ToString());
            }
        }
    }

    private static Ratio RandomRatio(Random random)
    {
        return random.Next(3) == 0 ? Ratio.Zero : new Ratio(random.Next(4) == 0 ? random.Next(int.MinValue, int.MaxValue) : random.Next(-300_000, 300_000));
    }

    private static long RandomLong(Random random, long min, long max)
    {
        return random.Next(4) switch
        {
            0 => min,
            1 => max,
            2 => random.NextInt64(min, max),
            _ => random.NextInt64(Math.Max(min, -20_000_000), Math.Min(max, 20_000_000)),
        };
    }
}
