using System.Buffers;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

/// <summary>The hex color, GUID, W3CDTF date-time, base64 and hexBinary codecs (T04.05.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MiscCodecTests
{
    private const string NonCanonicalValue = "PS0412";
    private const string PrecisionReduced = "PS0413";
    private const string InvalidGuid = "PS0415";
    private const string InvalidDateTime = "PS0416";
    private const string InvalidHexColor = "PS0417";

    // ---- ST_HexColorRGB ------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-280")]
    [DataRow("4472C4", 0x44, 0x72, 0xC4)]
    [DataRow("4472c4", 0x44, 0x72, 0xC4)]
    [DataRow("aBcDeF", 0xAB, 0xCD, 0xEF)]
    [DataRow("000000", 0, 0, 0)]
    [DataRow("FFFFFF", 255, 255, 255)]
    [DataRow("ffffff", 255, 255, 255)]
    public void ParseHexColorRgb_SixDigitsInEitherCase_IsOk(string text, int r, int g, int b)
    {
        ValueParseResult<Rgb24> result = OoxmlValues.ParseHexColorRgb(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.IsNull(result.DiagnosticCode);
        Assert.AreEqual(new Rgb24((byte)r, (byte)g, (byte)b), result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [Requirement("FR-CORE-280")]
    [DataRow(" 4472C4")]
    [DataRow("4472C4\r\n")]
    [DataRow("\t4472c4 ")]
    public void ParseHexColorRgb_SurroundingXmlWhitespace_IsIgnored(string text)
    {
        ValueParseResult<Rgb24> result = OoxmlValues.ParseHexColorRgb(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.AreEqual(new Rgb24(0x44, 0x72, 0xC4), result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-280")]
    [DataRow("4472C")]
    [DataRow("4472C45")]
    [DataRow("4472C4FF")]
    [DataRow("#4472C4")]
    [DataRow("0x4472C4")]
    [DataRow("FFF")]
    [DataRow("44 72C4")]
    [DataRow("4472 C4")]
    [DataRow("GGGGGG")]
    [DataRow("4472CZ")]
    [DataRow("４４７２C４")]
    [DataRow("٤٤٧٢٠٤")]
    [DataRow("4472C4 ")]
    [DataRow("4472C4\0")]
    public void ParseHexColorRgb_NotSixHexDigits_IsInvalid(string text)
    {
        ValueParseResult<Rgb24> result = OoxmlValues.ParseHexColorRgb(text);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status);
        Assert.AreEqual(InvalidHexColor, result.DiagnosticCode);
        Assert.AreEqual(default, result.Value);
        Assert.IsFalse(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\r\n\t")]
    public void ParseHexColorRgb_EmptyText_IsEmpty(string text)
    {
        ValueParseResult<Rgb24> result = OoxmlValues.ParseHexColorRgb(text);

        Assert.AreEqual(ValueParseStatus.Empty, result.Status);
        Assert.IsNull(result.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-239")]
    public void ParseHexColorRgb_OverlongText_IsInvalid()
    {
        ValueParseResult<Rgb24> result = OoxmlValues.ParseHexColorRgb(new string(' ', 300) + "4472C4");

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status);
        Assert.AreEqual(InvalidHexColor, result.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-280")]
    public void TryFormatHexColorRgb_WritesUppercaseAndRoundTrips()
    {
        var random = new Random(280);
        Span<char> chars = stackalloc char[6];
        Span<byte> bytes = stackalloc byte[6];
        for (int i = 0; i < 2000; i++)
        {
            var color = new Rgb24((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));

            Assert.IsTrue(OoxmlValues.TryFormatHexColorRgb(color, chars, out int charCount));
            Assert.IsTrue(OoxmlValues.TryFormatHexColorRgb(color, bytes, out int byteCount));
            Assert.AreEqual(6, charCount);
            Assert.AreEqual(6, byteCount);
            Assert.AreEqual(color.ToHex(), chars.ToString());
            Assert.AreEqual(color.ToHex(), Encoding.ASCII.GetString(bytes));
            Assert.AreEqual(color, OoxmlValues.ParseHexColorRgb(chars).Value);
        }

        Assert.AreEqual("4472C4", new Rgb24(0x44, 0x72, 0xC4).ToHex());
    }

    [TestMethod]
    [Requirement("FR-CORE-280")]
    public void TryFormatHexColorRgb_SmallDestination_ReturnsFalseAndWritesNothing()
    {
        Span<char> chars = stackalloc char[5];
        Span<byte> bytes = stackalloc byte[5];

        Assert.IsFalse(OoxmlValues.TryFormatHexColorRgb(new Rgb24(1, 2, 3), chars, out int charCount));
        Assert.IsFalse(OoxmlValues.TryFormatHexColorRgb(new Rgb24(1, 2, 3), bytes, out int byteCount));
        Assert.AreEqual(0, charCount);
        Assert.AreEqual(0, byteCount);
        Assert.IsTrue(chars.IndexOfAnyExcept('\0') < 0);
        Assert.IsTrue(bytes.IndexOfAnyExcept((byte)0) < 0);
    }

    // ---- ST_Guid -------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-281")]
    [DataRow("{01234567-89AB-CDEF-0123-456789ABCDEF}")]
    [DataRow("{01234567-89ab-cdef-0123-456789abcdef}")]
    [DataRow("{01234567-89aB-cDeF-0123-456789AbCdEf}")]
    public void ParseGuid_BracedInEitherCase_IsOk(string text)
    {
        ValueParseResult<Guid> result = OoxmlValues.ParseGuid(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.IsNull(result.DiagnosticCode);
        Assert.AreEqual(new Guid("01234567-89AB-CDEF-0123-456789ABCDEF"), result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-281")]
    [DataRow("01234567-89AB-CDEF-0123-456789ABCDEF")]
    [DataRow("01234567-89ab-cdef-0123-456789abcdef")]
    public void ParseGuid_WithoutBraces_IsNonCanonical(string text)
    {
        ValueParseResult<Guid> result = OoxmlValues.ParseGuid(text);

        Assert.AreEqual(ValueParseStatus.NonCanonical, result.Status);
        Assert.AreEqual(NonCanonicalValue, result.DiagnosticCode);
        Assert.AreEqual(new Guid("01234567-89AB-CDEF-0123-456789ABCDEF"), result.Value);
        Assert.IsTrue(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [Requirement("FR-CORE-281")]
    public void ParseGuid_SurroundingXmlWhitespace_IsIgnoredAndInnerWhitespaceIsInvalid()
    {
        ValueParseResult<Guid> padded = OoxmlValues.ParseGuid("\r\n {00000000-0000-0000-0000-000000000001}\t");
        ValueParseResult<Guid> inner = OoxmlValues.ParseGuid("{00000000-0000-0000-0000- 00000000001}");

        Assert.AreEqual(ValueParseStatus.Ok, padded.Status);
        Assert.AreEqual(new Guid("00000000-0000-0000-0000-000000000001"), padded.Value);
        Assert.AreEqual(ValueParseStatus.Invalid, inner.Status);
    }

    [TestMethod]
    [Requirement("FR-CORE-281")]
    [DataRow("{01234567-89AB-CDEF-0123-456789ABCDEF")]
    [DataRow("01234567-89AB-CDEF-0123-456789ABCDEF}")]
    [DataRow("(01234567-89AB-CDEF-0123-456789ABCDEF)")]
    [DataRow("{{01234567-89AB-CDEF-0123-456789ABCDEF}")]
    [DataRow("0123456789ABCDEF0123456789ABCDEF")]
    [DataRow("{0123456789ABCDEF0123456789ABCDEF}")]
    [DataRow("{01234567-89AB-CDEF-0123-456789ABCDE}")]
    [DataRow("{01234567-89AB-CDEF-0123-456789ABCDEF0}")]
    [DataRow("{0123456-789AB-CDEF-0123-456789ABCDEF}")]
    [DataRow("{01234567_89AB_CDEF_0123_456789ABCDEF}")]
    [DataRow("{01234567-89AB-CDEF-0123-456789ABCDEG}")]
    [DataRow("{G1234567-89AB-CDEF-0123-456789ABCDEF}")]
    [DataRow("{01234567-89AB-CDEF-0123-456789ABCDEF}}")]
    [DataRow("{{}}")]
    [DataRow("{}")]
    [DataRow("x")]
    public void ParseGuid_MalformedText_IsInvalid(string text)
    {
        ValueParseResult<Guid> result = OoxmlValues.ParseGuid(text);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status);
        Assert.AreEqual(InvalidGuid, result.DiagnosticCode);
        Assert.AreEqual(Guid.Empty, result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow(" \r\n")]
    public void ParseGuid_EmptyText_IsEmpty(string text)
    {
        Assert.AreEqual(ValueParseStatus.Empty, OoxmlValues.ParseGuid(text).Status);
    }

    [TestMethod]
    [Requirement("FR-CORE-281")]
    public void ParseGuid_AgreesWithRuntimeAndFormatsUppercaseWithBraces()
    {
        var random = new Random(281);
        Span<byte> raw = stackalloc byte[16];
        Span<char> chars = stackalloc char[38];
        Span<byte> bytes = stackalloc byte[38];
        for (int i = 0; i < 2000; i++)
        {
            random.NextBytes(raw);
            var guid = new Guid(raw);
            string expected = "{" + guid.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant() + "}";

            Assert.IsTrue(OoxmlValues.TryFormatGuid(guid, chars, out int charCount));
            Assert.IsTrue(OoxmlValues.TryFormatGuid(guid, bytes, out int byteCount));
            Assert.AreEqual(38, charCount);
            Assert.AreEqual(38, byteCount);
            Assert.AreEqual(expected, chars.ToString());
            Assert.AreEqual(expected, Encoding.ASCII.GetString(bytes));

            ValueParseResult<Guid> upper = OoxmlValues.ParseGuid(expected);
            ValueParseResult<Guid> lower = OoxmlValues.ParseGuid(expected.ToLowerInvariant());
            Assert.AreEqual(ValueParseStatus.Ok, upper.Status);
            Assert.AreEqual(guid, upper.Value);
            Assert.AreEqual(guid, lower.Value);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-281")]
    public void TryFormatGuid_SmallDestination_ReturnsFalseAndWritesNothing()
    {
        Span<char> chars = stackalloc char[37];
        Span<byte> bytes = stackalloc byte[37];

        Assert.IsFalse(OoxmlValues.TryFormatGuid(Guid.NewGuid(), chars, out int charCount));
        Assert.IsFalse(OoxmlValues.TryFormatGuid(Guid.NewGuid(), bytes, out int byteCount));
        Assert.AreEqual(0, charCount);
        Assert.AreEqual(0, byteCount);
        Assert.IsTrue(chars.IndexOfAnyExcept('\0') < 0);
    }

    // ---- W3CDTF --------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-282")]
    [DataRow("2026", W3cPrecision.Year, 2026, 1, 1, 0, 0, 0, 0L)]
    [DataRow("2026-12", W3cPrecision.YearMonth, 2026, 12, 1, 0, 0, 0, 0L)]
    [DataRow("2026-12-11", W3cPrecision.Date, 2026, 12, 11, 0, 0, 0, 0L)]
    [DataRow("2026-12-11T09:05", W3cPrecision.Minutes, 2026, 12, 11, 9, 5, 0, 0L)]
    [DataRow("2026-12-11T09:05:07", W3cPrecision.Seconds, 2026, 12, 11, 9, 5, 7, 0L)]
    [DataRow("2026-12-11T09:05:07.5", W3cPrecision.FractionalSeconds, 2026, 12, 11, 9, 5, 7, 5_000_000L)]
    [DataRow("2026-12-11T09:05:07.123", W3cPrecision.FractionalSeconds, 2026, 12, 11, 9, 5, 7, 1_230_000L)]
    [DataRow("2026-12-11T09:05:07.1234567", W3cPrecision.FractionalSeconds, 2026, 12, 11, 9, 5, 7, 1_234_567L)]
    [DataRow("0001-01-01T00:00:00", W3cPrecision.Seconds, 1, 1, 1, 0, 0, 0, 0L)]
    [DataRow("9999-12-31T23:59:59.9999999", W3cPrecision.FractionalSeconds, 9999, 12, 31, 23, 59, 59, 9_999_999L)]
    public void ParseW3cDateTime_EachPrecisionWithoutOffset_KeepsPrecisionAndNoOffset(
        string text, W3cPrecision precision, int year, int month, int day, int hour, int minute, int second, long fractionTicks)
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.IsNull(result.DiagnosticCode);
        Assert.AreEqual(precision, result.Value.Precision);
        Assert.IsFalse(result.Value.HasOffset);
        Assert.IsFalse(result.Value.IsZulu);
        Assert.AreEqual(TimeSpan.Zero, result.Value.Value.Offset);
        Assert.AreEqual(new DateTime(year, month, day, hour, minute, second).Ticks + fractionTicks, result.Value.Value.Ticks);
        AssertWritesBack(text, result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-282")]
    [Requirement("SR-CORE-047")]
    [DataRow("2026Z", W3cPrecision.Year, 0)]
    [DataRow("2026+01:00", W3cPrecision.Year, 60)]
    [DataRow("2026-05:30", W3cPrecision.Year, -330)]
    [DataRow("2026-12Z", W3cPrecision.YearMonth, 0)]
    [DataRow("2026-12+05:45", W3cPrecision.YearMonth, 345)]
    [DataRow("2026-12-01:00", W3cPrecision.YearMonth, -60)]
    [DataRow("2026-12-11Z", W3cPrecision.Date, 0)]
    [DataRow("2026-12-11-08:00", W3cPrecision.Date, -480)]
    [DataRow("2026-12-11+14:00", W3cPrecision.Date, 840)]
    [DataRow("2026-12-11T09:05Z", W3cPrecision.Minutes, 0)]
    [DataRow("2026-12-11T09:05+01:00", W3cPrecision.Minutes, 60)]
    [DataRow("2026-12-11T09:05-12:00", W3cPrecision.Minutes, -720)]
    [DataRow("2026-12-11T09:05:07Z", W3cPrecision.Seconds, 0)]
    [DataRow("2026-12-11T09:05:07+05:30", W3cPrecision.Seconds, 330)]
    [DataRow("2026-12-11T09:05:07-14:00", W3cPrecision.Seconds, -840)]
    [DataRow("2026-12-11T09:05:07.25Z", W3cPrecision.FractionalSeconds, 0)]
    [DataRow("2026-12-11T09:05:07.250-03:30", W3cPrecision.FractionalSeconds, -210)]
    [DataRow("2026-12-11T09:05:07.0000001+00:30", W3cPrecision.FractionalSeconds, 30)]
    public void ParseW3cDateTime_EachPrecisionWithOffset_KeepsPrecisionAndOffset(string text, W3cPrecision precision, int offsetMinutes)
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        Assert.AreEqual(precision, result.Value.Precision);
        Assert.IsTrue(result.Value.HasOffset);
        Assert.AreEqual(text.EndsWith('Z'), result.Value.IsZulu);
        Assert.AreEqual(TimeSpan.FromMinutes(offsetMinutes), result.Value.Value.Offset);
        AssertWritesBack(text, result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-282")]
    public void ParseW3cDateTime_OffsetShiftsTheInstant()
    {
        DateTimeOffset local = OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07+05:30").Value.Value;
        DateTimeOffset utc = OoxmlValues.ParseW3cDateTime("2026-12-11T03:35:07Z").Value.Value;

        Assert.AreEqual(utc.UtcTicks, local.UtcTicks);
        Assert.AreEqual(new DateTime(2026, 12, 11, 9, 5, 7).Ticks, local.Ticks);
    }

    [TestMethod]
    [Requirement("SR-CORE-047")]
    public void ParseW3cDateTime_ZuluAndZeroOffsetAndFractionWidth_AreWrittenBackAsRead()
    {
        string[] corpus =
        [
            "2026-12-11T09:05:07Z",
            "2026-12-11T09:05:07+00:00",
            "2026-12-11T09:05:07.1Z",
            "2026-12-11T09:05:07.10Z",
            "2026-12-11T09:05:07.100Z",
            "2026-12-11T09:05:07.1000000Z",
            "2026-12-11T09:05:07.10000000000Z",
            "2026-12-11T09:05:07.0Z",
            "2026-12-11T09:05:07.0000000",
            "2026-12-11T09:05:07.000",
            "2026-12-11T09:05",
            "2026-12-11T09:05Z",
            "2026-12-11T00:00:00",
            "2026-12",
            "2026",
            "1999-02-28",
            "2024-02-29T23:59:59-00:30",
        ];

        foreach (string text in corpus)
        {
            ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);
            Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
            AssertWritesBack(text, result.Value);
        }

        Assert.AreNotEqual(
            OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07Z").Value,
            OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07+00:00").Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-282")]
    public void ParseW3cDateTime_NegativeZeroOffset_IsWrittenAsPositiveZero()
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07-00:00");

        Assert.AreEqual(ValueParseStatus.Ok, result.Status);
        Assert.IsTrue(result.Value.HasOffset);
        Assert.AreEqual("2026-12-11T09:05:07+00:00", Format(result.Value));
    }

    [TestMethod]
    [Requirement("FR-CORE-230")]
    [Requirement("FR-CORE-282")]
    public void ParseW3cDateTime_SurroundingXmlWhitespace_IsIgnoredAndInnerWhitespaceIsInvalid()
    {
        Assert.AreEqual(ValueParseStatus.Ok, OoxmlValues.ParseW3cDateTime(" \r\n2026-12-11T09:05:07Z\t").Status);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseW3cDateTime("2026-12-11 T09:05:07Z").Status);
        Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07 Z").Status);
    }

    [TestMethod]
    [Requirement("FR-CORE-282")]
    [DataRow("2026-12-11T09:05:60Z")]
    [DataRow("2016-12-31T23:59:60Z")]
    [DataRow("2016-12-31T23:59:60.5Z")]
    [DataRow("2026-12-11T24:00:00Z")]
    [DataRow("2026-12-11T24:00Z")]
    [DataRow("2026-12-11T09:60Z")]
    [DataRow("2026-12-11T25:00Z")]
    [DataRow("2026-13")]
    [DataRow("2026-00")]
    [DataRow("2026-12-00")]
    [DataRow("2026-12-32")]
    [DataRow("2026-04-31")]
    [DataRow("2026-02-29")]
    [DataRow("1900-02-29")]
    [DataRow("0000")]
    [DataRow("0000-01-01")]
    [DataRow("26")]
    [DataRow("026-12-11")]
    [DataRow("12026-12-11")]
    [DataRow("-2026")]
    [DataRow("2026-1-1")]
    [DataRow("2026-12-1")]
    [DataRow("2026-12-11T9:05Z")]
    [DataRow("2026-12-11T09Z")]
    [DataRow("2026-12-11T09:5Z")]
    [DataRow("2026-12-11T09:05:7Z")]
    [DataRow("2026-12-11T09:05:07.Z")]
    [DataRow("2026-12-11T09:05:07.")]
    [DataRow("2026-12-11T09:05.5Z")]
    [DataRow("2026-12-11T09:05:07,5Z")]
    [DataRow("2026-12-11t09:05:07Z")]
    [DataRow("2026-12-11T09:05:07z")]
    [DataRow("2026-12-11 09:05:07Z")]
    [DataRow("2026-12-11T09:05:07ZZ")]
    [DataRow("2026-12-11T09:05:07+01")]
    [DataRow("2026-12-11T09:05:07+0100")]
    [DataRow("2026-12-11T09:05:07+1:00")]
    [DataRow("2026-12-11T09:05:07+01:0")]
    [DataRow("2026-12-11T09:05:07+01:60")]
    [DataRow("2026-12-11T09:05:07+14:01")]
    [DataRow("2026-12-11T09:05:07+15:00")]
    [DataRow("2026-12-11T09:05:07-23:00")]
    [DataRow("2026-12-11T09:05:07+01:00x")]
    [DataRow("2026-12-11T09:05:07Z+01:00")]
    [DataRow("2026-12-11T")]
    [DataRow("2026-12-11TZ")]
    [DataRow("2026-12-11-")]
    [DataRow("2026-")]
    [DataRow("2026-12-")]
    [DataRow("2026/12/11")]
    [DataRow("20261211")]
    [DataRow("20261211T090507Z")]
    [DataRow("Z")]
    [DataRow("garbage")]
    [DataRow("２０２６-12-11")]
    [DataRow("٢٠٢٦-12-11")]
    [DataRow("2026-12-11T09:05:07 ")]
    public void ParseW3cDateTime_Malformed_IsInvalid(string text)
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
        Assert.AreEqual(InvalidDateTime, result.DiagnosticCode);
        Assert.AreEqual(default, result.Value);
        Assert.IsFalse(result.HasValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-282")]
    [DataRow("2024-02-29")]
    [DataRow("2000-02-29")]
    [DataRow("2026-02-28")]
    [DataRow("2026-04-30")]
    [DataRow("2026-12-31T23:59:59Z")]
    public void ParseW3cDateTime_LastDayOfMonth_IsOk(string text)
    {
        Assert.AreEqual(ValueParseStatus.Ok, OoxmlValues.ParseW3cDateTime(text).Status, text);
    }

    [TestMethod]
    [Requirement("FR-CORE-282")]
    [DataRow("0001-01-01T00:00:00+01:00")]
    [DataRow("0001-01-01T00:00:00+00:01")]
    [DataRow("9999-12-31T23:59:59-01:00")]
    [DataRow("9999-12-31T23:59:59.99999995")]
    [DataRow("9999-12-31T23:59:59.99999995Z")]
    public void ParseW3cDateTime_InstantOutsideSupportedRange_IsInvalidWithoutThrowing(string text)
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
        Assert.AreEqual(InvalidDateTime, result.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-282")]
    [DataRow("0001-01-01T00:00:00Z")]
    [DataRow("0001-01-01T00:00:00-01:00")]
    [DataRow("9999-12-31T23:59:59.9999999Z")]
    [DataRow("9999-12-31T23:59:59+01:00")]
    [DataRow("9999-12-31T23:59:59.9999999+14:00")]
    public void ParseW3cDateTime_RangeEdges_AreOk(string text)
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);

        Assert.AreEqual(ValueParseStatus.Ok, result.Status, text);
        AssertWritesBack(text, result.Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-282")]
    public void ParseW3cDateTime_MoreThanSevenFractionDigits_RoundsToTicks()
    {
        ValueParseResult<W3cDateTime> down = OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07.12345674Z");
        ValueParseResult<W3cDateTime> up = OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07.12345675Z");
        ValueParseResult<W3cDateTime> carry = OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07.99999995Z");
        ValueParseResult<W3cDateTime> exact = OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07.12345670000Z");

        Assert.AreEqual(ValueParseStatus.Rounded, down.Status);
        Assert.AreEqual(PrecisionReduced, down.DiagnosticCode);
        Assert.AreEqual(1_234_567L, down.Value.Value.Ticks % 10_000_000);
        Assert.AreEqual(ValueParseStatus.Rounded, up.Status);
        Assert.AreEqual(1_234_568L, up.Value.Value.Ticks % 10_000_000);
        Assert.AreEqual(ValueParseStatus.Rounded, carry.Status);
        Assert.AreEqual(8, carry.Value.Value.Second);
        Assert.AreEqual(0L, carry.Value.Value.Ticks % 10_000_000);
        Assert.AreEqual(ValueParseStatus.Ok, exact.Status);
        Assert.IsNull(exact.DiagnosticCode);
        Assert.AreEqual(11, exact.Value.FractionDigits);
    }

    [TestMethod]
    [Requirement("FR-CORE-239")]
    public void ParseW3cDateTime_OverlongText_IsInvalid()
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07." + new string('0', 300));

        Assert.AreEqual(ValueParseStatus.Invalid, result.Status);
        Assert.AreEqual(InvalidDateTime, result.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-240")]
    [DataRow("")]
    [DataRow("  \r\n")]
    public void ParseW3cDateTime_EmptyText_IsEmpty(string text)
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);

        Assert.AreEqual(ValueParseStatus.Empty, result.Status);
        Assert.IsNull(result.DiagnosticCode);
    }

    [TestMethod]
    [Requirement("FR-CORE-283")]
    public void FromUtc_WritesWholeSecondsInUtcWithZ()
    {
        DateTimeOffset instant = new DateTimeOffset(2026, 12, 11, 15, 5, 7, TimeSpan.FromHours(5)).AddTicks(1_234_567);

        var value = W3cDateTime.FromUtc(instant);

        Assert.AreEqual(W3cPrecision.Seconds, value.Precision);
        Assert.IsTrue(value.HasOffset);
        Assert.IsTrue(value.IsZulu);
        Assert.AreEqual(TimeSpan.Zero, value.Value.Offset);
        Assert.AreEqual(instant.UtcTicks - 1_234_567, value.Value.UtcTicks);
        Assert.AreEqual("2026-12-11T10:05:07Z", Format(value));
        Assert.AreEqual("0001-01-01T00:00:00Z", Format(W3cDateTime.FromUtc(DateTimeOffset.MinValue)));
        Assert.AreEqual("9999-12-31T23:59:59Z", Format(W3cDateTime.FromUtc(DateTimeOffset.MaxValue)));
    }

    [TestMethod]
    [Requirement("FR-CORE-283")]
    public void TryFormat_NewValueWithoutRecordedForm_UsesTheValueItself()
    {
        var plain = new W3cDateTime(new DateTimeOffset(2026, 12, 11, 9, 5, 7, TimeSpan.FromMinutes(-90)).AddTicks(1_200_000), W3cPrecision.FractionalSeconds, true);

        Assert.AreEqual("2026-12-11T09:05:07.12-01:30", Format(plain));
        Assert.AreEqual("2026-12-11T09:05:07.1200000-01:30", Format(plain with { FractionDigits = 7 }));
        Assert.AreEqual("2026-12-11T09:05:07.12-01:30", Format(plain with { FractionDigits = 2 }));
        Assert.AreEqual("2026-12-11T09:05:07.1-01:30", Format(plain with { FractionDigits = 1 }));
        Assert.AreEqual("2026-12-11T09:05:07.120000000-01:30", Format(plain with { FractionDigits = 9 }));
        Assert.AreEqual("2026-12-11T09:05:07-01:30", Format(plain with { Precision = W3cPrecision.Seconds }));
        Assert.AreEqual("2026-12-11T09:05:07", Format(plain with { Precision = W3cPrecision.Seconds, HasOffset = false }));
        Assert.AreEqual("2026-12-11T09:05-01:30", Format(plain with { Precision = W3cPrecision.Minutes }));
        Assert.AreEqual("2026-12-11-01:30", Format(plain with { Precision = W3cPrecision.Date }));
        Assert.AreEqual("2026-12", Format(plain with { Precision = W3cPrecision.YearMonth, HasOffset = false }));
        Assert.AreEqual("2026Z", Format(plain with { Precision = W3cPrecision.Year, IsZulu = true, Value = plain.Value.ToOffset(TimeSpan.Zero) }));
        Assert.AreEqual("0007-01-01T00:00:00.0000001+00:00", Format(new W3cDateTime(new DateTimeOffset(new DateTime(7, 1, 1).AddTicks(1), TimeSpan.Zero), W3cPrecision.FractionalSeconds, true)));
        Assert.AreEqual("2026-12-11T09:05:07.0-00:00".Replace("-00:00", "+00:00"), Format(new W3cDateTime(new DateTimeOffset(2026, 12, 11, 9, 5, 7, TimeSpan.Zero), W3cPrecision.FractionalSeconds, true)));
    }

    [TestMethod]
    [Requirement("SR-CORE-047")]
    public void TryFormat_SmallDestination_ReturnsFalseAndWritesNothing()
    {
        W3cDateTime value = OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07.123+01:00").Value;
        string text = Format(value);
        Span<char> chars = stackalloc char[text.Length - 1];
        Span<byte> bytes = stackalloc byte[text.Length - 1];

        Assert.IsFalse(value.TryFormat(chars, out int charCount));
        Assert.IsFalse(value.TryFormat(bytes, out int byteCount));
        Assert.AreEqual(0, charCount);
        Assert.AreEqual(0, byteCount);
        Assert.IsTrue(chars.IndexOfAnyExcept('\0') < 0);
        Assert.IsTrue(bytes.IndexOfAnyExcept((byte)0) < 0);

        Span<char> exact = stackalloc char[text.Length];
        Assert.IsTrue(value.TryFormat(exact, out int exactCount));
        Assert.AreEqual(text.Length, exactCount);
    }

    [TestMethod]
    [Requirement("SR-CORE-047")]
    public void ParseW3cDateTime_RandomValues_AreWrittenBackCharacterForCharacter()
    {
        var random = new Random(47);
        string[] precisions = ["{0:D4}", "{0:D4}-{1:D2}", "{0:D4}-{1:D2}-{2:D2}", "{0:D4}-{1:D2}-{2:D2}T{3:D2}:{4:D2}", "{0:D4}-{1:D2}-{2:D2}T{3:D2}:{4:D2}:{5:D2}"];
        string[] zones = ["", "Z", "+00:00", "+01:00", "-05:30", "+14:00", "-12:00", "+05:45"];
        for (int i = 0; i < 3000; i++)
        {
            int year = random.Next(1, 10000);
            int month = random.Next(1, 13);
            int day = random.Next(1, DateTime.DaysInMonth(year, month) + 1);
            string format = precisions[random.Next(precisions.Length)];
            string text = string.Format(CultureInfo.InvariantCulture, format, year, month, day, random.Next(24), random.Next(60), random.Next(60));
            if (format.EndsWith("{5:D2}", StringComparison.Ordinal) && random.Next(2) == 0)
            {
                text += "." + new string('0', random.Next(0, 4)) + random.Next(1, 1000).ToString(CultureInfo.InvariantCulture) + new string('0', random.Next(0, 3));
            }

            text += zones[random.Next(zones.Length)];
            ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);

            if (result.Status == ValueParseStatus.Ok)
            {
                AssertWritesBack(text, result.Value);
            }
            else
            {
                // Only instants at the edges of the DateTimeOffset range can fail for these inputs.
                Assert.AreEqual(ValueParseStatus.Invalid, result.Status, text);
                Assert.IsTrue(year == 1 || year == 9999, text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-282")]
    [Requirement("FR-CORE-283")]
    public void W3cDateTime_IsIndependentOfCurrentCulture()
    {
        TestGlobalization.RequireCultureData();
        string[] cultures = ["tr-TR", "ar-SA", "th-TH", "fa-IR", "he-IL", "ja-JP"];
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in cultures)
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);

                ValueParseResult<W3cDateTime> parsed = OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07.5+01:00");
                var created = W3cDateTime.FromUtc(new DateTimeOffset(2026, 12, 11, 9, 5, 7, TimeSpan.FromHours(1)));

                Assert.AreEqual(ValueParseStatus.Ok, parsed.Status, name);
                Assert.AreEqual(new DateTime(2026, 12, 11, 9, 5, 7).Ticks + 5_000_000, parsed.Value.Value.Ticks, name);
                AssertWritesBack("2026-12-11T09:05:07.5+01:00", parsed.Value);
                Assert.AreEqual("2026-12-11T08:05:07Z", Format(created), name);
                Assert.AreEqual(Guid.Parse("01234567-89AB-CDEF-0123-456789ABCDEF"), OoxmlValues.ParseGuid("{01234567-89ab-cdef-0123-456789abcdef}").Value, name);
                Assert.AreEqual(new Rgb24(0xAB, 0xCD, 0xEF), OoxmlValues.ParseHexColorRgb("abcdef").Value, name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-282")]
    [Requirement("FR-CORE-283")]
    public void W3cDateTime_IsIndependentOfHostileCultureFormatSettings()
    {
        var hostile = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostile.DateTimeFormat.TimeSeparator = ".";
        hostile.DateTimeFormat.DateSeparator = "/";
        hostile.DateTimeFormat.AMDesignator = "x";
        hostile.NumberFormat.NegativeSign = "~";
        hostile.NumberFormat.PositiveSign = "!";
        hostile.NumberFormat.NumberDecimalSeparator = ",";
        hostile.NumberFormat.NativeDigits = ["٠", "١", "٢", "٣", "٤", "٥", "٦", "٧", "٨", "٩"];
        hostile.NumberFormat.DigitSubstitution = DigitShapes.NativeNational;
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = hostile;

            ValueParseResult<W3cDateTime> parsed = OoxmlValues.ParseW3cDateTime("2026-12-11T09:05:07.5-05:30");

            Assert.AreEqual(ValueParseStatus.Ok, parsed.Status);
            AssertWritesBack("2026-12-11T09:05:07.5-05:30", parsed.Value);
            Assert.AreEqual("2026-12-11T08:05:07Z", Format(W3cDateTime.FromUtc(new DateTimeOffset(2026, 12, 11, 9, 5, 7, TimeSpan.FromHours(1)))));
            Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseW3cDateTime("2026/12/11").Status);
            Assert.AreEqual(ValueParseStatus.Invalid, OoxmlValues.ParseW3cDateTime("2026-12-11T09.05.07Z").Status);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ---- base64Binary --------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-284")]
    [DataRow("", "")]
    [DataRow("Zg==", "f")]
    [DataRow("Zm8=", "fo")]
    [DataRow("Zm9v", "foo")]
    [DataRow("Zm9vYg==", "foob")]
    [DataRow("Zm9vYmE=", "fooba")]
    [DataRow("Zm9vYmFy", "foobar")]
    public void Base64Decode_Rfc4648Vectors_DecodeInBothEncodings(string encoded, string expected)
    {
        Span<byte> destination = stackalloc byte[16];

        Assert.AreEqual(OperationStatus.Done, Base64Text.Decode(encoded, destination, out int written));
        Assert.AreEqual(expected, Encoding.ASCII.GetString(destination.Slice(0, written)));

        Assert.AreEqual(OperationStatus.Done, Base64Text.Decode(Encoding.ASCII.GetBytes(encoded), destination, out int writtenUtf8));
        Assert.AreEqual(expected, Encoding.ASCII.GetString(destination.Slice(0, writtenUtf8)));
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void Base64Decode_AllByteValuesAndAlphabet_DecodeLikeTheRuntime()
    {
        byte[] data = new byte[256];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)i;
        }

        for (int length = 0; length <= data.Length; length += 1)
        {
            string encoded = Convert.ToBase64String(data, 0, length);
            byte[] destination = new byte[Base64Text.GetMaxDecodedLength(encoded.Length)];

            Assert.AreEqual(OperationStatus.Done, Base64Text.Decode(encoded, destination, out int written), length.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(length, written);
            CollectionAssert.AreEqual(data[..length], destination[..written]);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void Base64Decode_WhitespaceInsideContent_IsSkipped()
    {
        string encoded = "Zm9v\r\nYmFy\n  Z m 9\tv\r" + "YmFy\n";
        byte[] destination = new byte[32];

        Assert.AreEqual(OperationStatus.Done, Base64Text.Decode(encoded, destination, out int written));
        Assert.AreEqual("foobarfoobar", Encoding.ASCII.GetString(destination, 0, written));

        Assert.AreEqual(OperationStatus.Done, Base64Text.Decode(" \r\n\t ", destination, out int empty));
        Assert.AreEqual(0, empty);

        Assert.AreEqual(OperationStatus.Done, Base64Text.Decode("Zg\r\n=\r\n=\r\n", destination, out int padded));
        Assert.AreEqual("f", Encoding.ASCII.GetString(destination, 0, padded));
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void Base64Decode_WrappedRandomContent_MatchesTheRuntime()
    {
        var random = new Random(284);
        for (int round = 0; round < 300; round++)
        {
            byte[] data = new byte[random.Next(0, 400)];
            random.NextBytes(data);
            string plain = Convert.ToBase64String(data);
            string wrapped = Convert.ToBase64String(data, Base64FormattingOptions.InsertLineBreaks);
            string noisy = InsertWhitespace(plain, random);
            byte[] destination = new byte[plain.Length];

            foreach (string text in new[] { plain, wrapped, noisy })
            {
                Assert.AreEqual(OperationStatus.Done, Base64Text.Decode(text, destination, out int written));
                CollectionAssert.AreEqual(data, destination[..written]);
                Assert.AreEqual(OperationStatus.Done, Base64Text.Decode(Encoding.ASCII.GetBytes(text), destination, out int writtenUtf8));
                CollectionAssert.AreEqual(data, destination[..writtenUtf8]);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void Base64Decoder_NewlinesSplitAcrossBufferBoundaries_DecodeIdenticallyForEverySplit()
    {
        var random = new Random(2841);
        byte[] data = new byte[200];
        random.NextBytes(data);
        string text = Convert.ToBase64String(data, Base64FormattingOptions.InsertLineBreaks) + "\r\n";
        byte[] utf8 = Encoding.ASCII.GetBytes(text);

        for (int chunk = 1; chunk <= 12; chunk++)
        {
            for (int outputSize = 1; outputSize <= 7; outputSize += 2)
            {
                byte[] decodedChars = DecodeInChunks(text, chunk, outputSize);
                byte[] decodedBytes = DecodeInChunksUtf8(utf8, chunk, outputSize);

                CollectionAssert.AreEqual(data, decodedChars, $"chars chunk {chunk} output {outputSize}");
                CollectionAssert.AreEqual(data, decodedBytes, $"utf8 chunk {chunk} output {outputSize}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void Base64Decoder_SplitInsideGroupAndPadding_KeepsStateBetweenCalls()
    {
        var decoder = default(Base64Decoder);
        byte[] destination = new byte[8];

        Assert.AreEqual(OperationStatus.Done, decoder.Decode("Z".AsSpan(), destination, false, out int consumed, out int written));
        Assert.AreEqual(1, consumed);
        Assert.AreEqual(0, written);
        Assert.IsFalse(decoder.IsComplete);
        Assert.AreEqual(OperationStatus.Done, decoder.Decode("g=".AsSpan(), destination, false, out consumed, out written));
        Assert.AreEqual(1, written);
        Assert.IsFalse(decoder.IsComplete);
        Assert.AreEqual(OperationStatus.Done, decoder.Decode("\r\n".AsSpan(), destination.AsSpan(1), false, out consumed, out written));
        Assert.AreEqual(0, written);
        Assert.AreEqual(OperationStatus.Done, decoder.Decode("=".AsSpan(), destination.AsSpan(1), true, out consumed, out written));
        Assert.IsTrue(decoder.IsComplete);
        Assert.AreEqual((byte)'f', destination[0]);
        Assert.AreEqual(OperationStatus.InvalidData, decoder.Decode("Z".AsSpan(), destination, false, out consumed, out written));
        Assert.AreEqual(0, consumed);
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void Base64Decoder_DestinationTooSmall_StopsBeforeTheCharacterAndResumes()
    {
        var decoder = default(Base64Decoder);
        byte[] destination = new byte[2];
        ReadOnlySpan<char> source = "Zm9vYmFy";

        OperationStatus status = decoder.Decode(source, destination, true, out int consumed, out int written);

        Assert.AreEqual(OperationStatus.DestinationTooSmall, status);
        Assert.AreEqual(2, written);
        Assert.AreEqual(3, consumed);
        Assert.AreEqual("fo", Encoding.ASCII.GetString(destination));

        byte[] more = new byte[8];
        status = decoder.Decode(source.Slice(consumed), more, true, out int consumedMore, out int writtenMore);

        Assert.AreEqual(OperationStatus.Done, status);
        Assert.AreEqual(source.Length - consumed, consumedMore);
        Assert.AreEqual("obar", Encoding.ASCII.GetString(more, 0, writtenMore));
        Assert.IsTrue(decoder.IsComplete);

        Assert.AreEqual(OperationStatus.DestinationTooSmall, Base64Text.Decode("Zm9v", new byte[2], out int partial));
        Assert.AreEqual(2, partial);
        Assert.AreEqual(OperationStatus.DestinationTooSmall, Base64Text.Decode("Zg==", Span<byte>.Empty, out partial));
        Assert.AreEqual(0, partial);
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    [DataRow("Z")]
    [DataRow("Zg")]
    [DataRow("Zg=")]
    [DataRow("Zm9")]
    [DataRow("Zm9vZg")]
    [DataRow("Zg===")]
    [DataRow("Zg==Zg==")]
    [DataRow("Zg==Zm9v")]
    [DataRow("Zg=a")]
    [DataRow("Zm8=Z")]
    [DataRow("Zm8==")]
    [DataRow("Z===")]
    [DataRow("====")]
    [DataRow("=")]
    [DataRow("=Zg=")]
    [DataRow("Z=g=")]
    [DataRow("Zm9v!")]
    [DataRow("Zm9v*")]
    [DataRow("Zm9-")]
    [DataRow("Zm9_")]
    [DataRow("Zm 9v=a")]
    [DataRow("Zm9 v")]
    [DataRow("Zm9é")]
    [DataRow("Zm9Ａ")]
    [DataRow("Zm9\0")]
    public void Base64Decode_InvalidText_IsInvalidData(string text)
    {
        byte[] destination = new byte[32];

        Assert.AreEqual(OperationStatus.InvalidData, Base64Text.Decode(text, destination, out _), text);
        Assert.AreEqual(OperationStatus.InvalidData, Base64Text.Decode(Encoding.UTF8.GetBytes(text), destination, out _), text);
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void Base64Decoder_InvalidCharacter_ReportsItsIndex()
    {
        var decoder = default(Base64Decoder);
        byte[] destination = new byte[8];

        OperationStatus status = decoder.Decode("Zm9v\r\nYm!y".AsSpan(), destination, true, out int consumed, out int written);

        Assert.AreEqual(OperationStatus.InvalidData, status);
        Assert.AreEqual(8, consumed);
        Assert.AreEqual(4, written);
    }

    // A single character at a time never takes the vector path, so it is the reference for the runs that do.
    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void Base64Decoder_LongRunsWithDefects_StopWhereSingleCharactersStop()
    {
        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        const string Seldom = " \r\n\t==-_\u0141\u00E9*";
        var random = new Random(20261225);
        for (int round = 0; round < 2000; round++)
        {
            char[] text = new char[random.Next(0, 3000)];
            int defects = random.Next(0, 4);
            for (int i = 0; i < text.Length; i++)
            {
                text[i] = Alphabet[random.Next(Alphabet.Length)];
            }

            for (int i = 0; i < defects && text.Length > 0; i++)
            {
                text[random.Next(text.Length)] = Seldom[random.Next(Seldom.Length)];
            }

            // The Latin-1 encoder of the framework would make a letter of the alphabet out of U+0141.
            byte[] bytes = Array.ConvertAll(text, static c => c < 256 ? (byte)c : (byte)'?');
            byte[] expected = new byte[random.Next(4) == 0 ? random.Next(0, 2000) : text.Length];
            byte[] actual = new byte[expected.Length];
            byte[] actualUtf8 = new byte[expected.Length];
            var single = default(Base64Decoder);
            OperationStatus status = OperationStatus.Done;
            int consumed = 0;
            int written = 0;
            while (consumed < text.Length && status == OperationStatus.Done)
            {
                status = single.Decode(text.AsSpan(consumed, 1), expected.AsSpan(written), false, out int taken, out int given);
                consumed += taken;
                written += given;
            }

            var chars = default(Base64Decoder);
            Assert.AreEqual(status, chars.Decode(text, actual, false, out int charsConsumed, out int charsWritten));
            Assert.AreEqual((consumed, written, single.IsComplete), (charsConsumed, charsWritten, chars.IsComplete));
            CollectionAssert.AreEqual(expected, actual);

            var utf8 = default(Base64Decoder);
            Assert.AreEqual(status, utf8.Decode(bytes, actualUtf8, false, out int bytesConsumed, out int bytesWritten));
            Assert.AreEqual((consumed, written, single.IsComplete), (bytesConsumed, bytesWritten, utf8.IsComplete));
            CollectionAssert.AreEqual(expected, actualUtf8);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void Base64Decoder_NonFinalBlock_AllowsAnIncompleteGroup()
    {
        var decoder = default(Base64Decoder);
        byte[] destination = new byte[8];

        Assert.AreEqual(OperationStatus.Done, decoder.Decode("Zm9vYg".AsSpan(), destination, false, out _, out int written));
        Assert.AreEqual(4, written);
        Assert.IsFalse(decoder.IsComplete);

        Base64Decoder finalDecoder = decoder;
        Assert.AreEqual(OperationStatus.InvalidData, finalDecoder.Decode(ReadOnlySpan<char>.Empty, destination, true, out _, out _));
        Assert.AreEqual(OperationStatus.Done, decoder.Decode("==".AsSpan(), destination, true, out _, out written));
        Assert.AreEqual(0, written);
        Assert.IsTrue(decoder.IsComplete);
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void Base64GetMaxDecodedLength_CoversEveryLength()
    {
        for (int length = 0; length < 200; length++)
        {
            byte[] data = new byte[length];
            string encoded = Convert.ToBase64String(data);

            Assert.IsTrue(Base64Text.GetMaxDecodedLength(encoded.Length) >= length);
        }

        Assert.AreEqual(0, Base64Text.GetMaxDecodedLength(0));
        Assert.AreEqual(3, Base64Text.GetMaxDecodedLength(4));
        Assert.AreEqual(int.MaxValue / 4 * 3, Base64Text.GetMaxDecodedLength(int.MaxValue / 4 * 4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Base64Text.GetMaxDecodedLength(-1));
    }

    // ---- hexBinary -----------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-CORE-284")]
    [DataRow("", new byte[0])]
    [DataRow("00", new byte[] { 0x00 })]
    [DataRow("4472C4", new byte[] { 0x44, 0x72, 0xC4 })]
    [DataRow("4472c4", new byte[] { 0x44, 0x72, 0xC4 })]
    [DataRow("0aFf", new byte[] { 0x0A, 0xFF })]
    [DataRow(" 44 72\r\nC4\t", new byte[] { 0x44, 0x72, 0xC4 })]
    [DataRow("4\n4", new byte[] { 0x44 })]
    public void HexBinaryDecode_ValidText_DecodesInBothEncodings(string text, byte[] expected)
    {
        byte[] destination = new byte[16];

        Assert.AreEqual(OperationStatus.Done, HexBinaryText.Decode(text, destination, out int written));
        CollectionAssert.AreEqual(expected, destination[..written]);
        Assert.AreEqual(OperationStatus.Done, HexBinaryText.Decode(Encoding.ASCII.GetBytes(text), destination, out int writtenUtf8));
        CollectionAssert.AreEqual(expected, destination[..writtenUtf8]);
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    [DataRow("4")]
    [DataRow("447")]
    [DataRow("4 4 7")]
    [DataRow("GG")]
    [DataRow("44G2")]
    [DataRow("0x44")]
    [DataRow("44-72")]
    [DataRow("44 72")]
    [DataRow("４４")]
    [DataRow("٤٤")]
    [DataRow("44\0")]
    public void HexBinaryDecode_InvalidText_IsInvalidData(string text)
    {
        byte[] destination = new byte[16];

        Assert.AreEqual(OperationStatus.InvalidData, HexBinaryText.Decode(text, destination, out _), text);
        Assert.AreEqual(OperationStatus.InvalidData, HexBinaryText.Decode(Encoding.UTF8.GetBytes(text), destination, out _), text);
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void HexBinaryDecoder_SplitBetweenDigitsAndInWhitespace_DecodesIdenticallyForEverySplit()
    {
        var random = new Random(2842);
        byte[] data = new byte[150];
        random.NextBytes(data);
        string text = InsertWhitespace(Convert.ToHexString(data), random) + "\r\n";
        byte[] utf8 = Encoding.ASCII.GetBytes(text);

        for (int chunk = 1; chunk <= 9; chunk++)
        {
            for (int outputSize = 1; outputSize <= 5; outputSize += 2)
            {
                var decoder = default(HexBinaryDecoder);
                var result = new List<byte>();
                byte[] buffer = new byte[outputSize];
                int position = 0;
                while (true)
                {
                    int take = Math.Min(chunk, text.Length - position);
                    bool final = position + take == text.Length;
                    OperationStatus status = decoder.Decode(text.AsSpan(position, take), buffer, final, out int consumed, out int written);
                    result.AddRange(buffer.AsSpan(0, written).ToArray());
                    position += consumed;
                    if (status == OperationStatus.DestinationTooSmall)
                    {
                        continue;
                    }

                    Assert.AreEqual(OperationStatus.Done, status);
                    if (final)
                    {
                        break;
                    }
                }

                CollectionAssert.AreEqual(data, result.ToArray(), $"chunk {chunk} output {outputSize}");
                Assert.IsTrue(decoder.IsComplete);

                var utf8Decoder = default(HexBinaryDecoder);
                Assert.AreEqual(OperationStatus.Done, utf8Decoder.Decode(utf8, new byte[utf8.Length], true, out _, out int total));
                Assert.AreEqual(data.Length, total);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void HexBinaryDecoder_LoneDigitIsOnlyAnErrorInTheFinalBlock()
    {
        var decoder = default(HexBinaryDecoder);
        byte[] destination = new byte[4];

        Assert.AreEqual(OperationStatus.Done, decoder.Decode("4".AsSpan(), destination, false, out _, out int written));
        Assert.AreEqual(0, written);
        Assert.IsFalse(decoder.IsComplete);
        Assert.AreEqual(OperationStatus.Done, decoder.Decode("a".AsSpan(), destination, true, out _, out written));
        Assert.AreEqual(1, written);
        Assert.AreEqual((byte)0x4A, destination[0]);

        var lone = default(HexBinaryDecoder);
        Assert.AreEqual(OperationStatus.InvalidData, lone.Decode("4".AsSpan(), destination, true, out int consumed, out _));
        Assert.AreEqual(1, consumed);
    }

    [TestMethod]
    [Requirement("FR-CORE-284")]
    public void HexBinaryDecode_DestinationTooSmall_StopsAndResumes()
    {
        byte[] destination = new byte[1];
        var decoder = default(HexBinaryDecoder);
        ReadOnlySpan<char> source = "4472C4";

        OperationStatus status = decoder.Decode(source, destination, true, out int consumed, out int written);

        Assert.AreEqual(OperationStatus.DestinationTooSmall, status);
        Assert.AreEqual(1, written);
        Assert.AreEqual(3, consumed);
        Assert.AreEqual((byte)0x44, destination[0]);

        byte[] more = new byte[4];
        Assert.AreEqual(OperationStatus.Done, decoder.Decode(source.Slice(consumed), more, true, out _, out written));
        CollectionAssert.AreEqual(new byte[] { 0x72, 0xC4 }, more[..written]);

        Assert.AreEqual(2, HexBinaryText.GetMaxDecodedLength(5));
        Assert.AreEqual(0, HexBinaryText.GetMaxDecodedLength(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HexBinaryText.GetMaxDecodedLength(-1));
    }

    // ---- helpers -------------------------------------------------------------------------------------------------

    private static void AssertWritesBack(string text, W3cDateTime value)
    {
        Assert.AreEqual(text, Format(value));

        Span<byte> bytes = stackalloc byte[320];
        Assert.IsTrue(value.TryFormat(bytes, out int count));
        Assert.AreEqual(text, Encoding.ASCII.GetString(bytes.Slice(0, count)));
    }

    private static string Format(W3cDateTime value)
    {
        Span<char> buffer = stackalloc char[320];
        Assert.IsTrue(value.TryFormat(buffer, out int count));
        return buffer.Slice(0, count).ToString();
    }

    private static string InsertWhitespace(string text, Random random)
    {
        const string Whitespace = " \t\r\n";
        var builder = new StringBuilder();
        foreach (char c in text)
        {
            if (random.Next(5) == 0)
            {
                builder.Append(Whitespace[random.Next(Whitespace.Length)]);
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    private static byte[] DecodeInChunks(string text, int chunk, int outputSize)
    {
        var decoder = default(Base64Decoder);
        var result = new List<byte>();
        byte[] buffer = new byte[outputSize];
        int position = 0;
        while (true)
        {
            int take = Math.Min(chunk, text.Length - position);
            bool final = position + take == text.Length;
            OperationStatus status = decoder.Decode(text.AsSpan(position, take), buffer, final, out int consumed, out int written);
            result.AddRange(buffer.AsSpan(0, written).ToArray());
            position += consumed;
            if (status == OperationStatus.DestinationTooSmall)
            {
                continue;
            }

            Assert.AreEqual(OperationStatus.Done, status);
            if (final)
            {
                Assert.IsTrue(decoder.IsComplete);
                return result.ToArray();
            }
        }
    }

    private static byte[] DecodeInChunksUtf8(byte[] text, int chunk, int outputSize)
    {
        var decoder = default(Base64Decoder);
        var result = new List<byte>();
        byte[] buffer = new byte[outputSize];
        int position = 0;
        while (true)
        {
            int take = Math.Min(chunk, text.Length - position);
            bool final = position + take == text.Length;
            OperationStatus status = decoder.Decode(text.AsSpan(position, take), buffer, final, out int consumed, out int written);
            result.AddRange(buffer.AsSpan(0, written).ToArray());
            position += consumed;
            if (status == OperationStatus.DestinationTooSmall)
            {
                continue;
            }

            Assert.AreEqual(OperationStatus.Done, status);
            if (final)
            {
                Assert.IsTrue(decoder.IsComplete);
                return result.ToArray();
            }
        }
    }
}
