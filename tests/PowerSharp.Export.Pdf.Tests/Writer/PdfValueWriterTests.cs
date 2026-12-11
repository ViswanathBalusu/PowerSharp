// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the PDF value serializer (T27.01.01): golden bytes for every value kind, the rounding edges of reals, the 127-byte limit of
/// names, text strings in both encodings, both date forms, the structure checks and independence of the culture. Expected texts are
/// written by hand from ISO 32000-2 section 7.3 and spec 27 section 4.3, not produced by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PdfValueWriterTests
{
    private static string Render(Action<PdfValueWriter> write)
    {
        // A one-byte first buffer makes every write that needs more room grow the pooled buffer.
        using PooledBufferWriter output = new(initialCapacity: 1);
        write(new PdfValueWriter(output));
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    // Literal strings -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-030")]
    public void WriteBoolean_AndNull_WriteTheKeywords()
    {
        Assert.AreEqual("true", Render(w => w.WriteBoolean(true)));
        Assert.AreEqual("false", Render(w => w.WriteBoolean(false)));
        Assert.AreEqual("null", Render(static w => w.WriteNull()));
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    [DataRow(0L, "0")]
    [DataRow(7L, "7")]
    [DataRow(-17L, "-17")]
    [DataRow(2147483647L, "2147483647")]
    [DataRow(-2147483648L, "-2147483648")]
    [DataRow(123456789012L, "123456789012")]
    [DataRow(long.MaxValue, "9223372036854775807")]
    [DataRow(long.MinValue, "-9223372036854775808")]
    public void WriteInteger_Value_WritesDigitsWithoutPlusSign(long value, string expected)
    {
        Assert.AreEqual(expected, Render(w => w.WriteInteger(value)));
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    [DataRow(0.0, "0")]
    [DataRow(-0.0, "0")]
    [DataRow(1.0, "1")]
    [DataRow(-1.0, "-1")]
    [DataRow(1.5, "1.5")]
    [DataRow(0.1, "0.1")]
    [DataRow(-12.3, "-12.3")]
    [DataRow(100.0, "100")]
    [DataRow(595.275, "595.275")]
    [DataRow(841.8898, "841.8898")]
    [DataRow(123456.789, "123456.789")]
    [DataRow(1.23456, "1.2346")]
    [DataRow(1.23454, "1.2345")]
    [DataRow(100.00001, "100")]
    [DataRow(0.99994, "0.9999")]
    [DataRow(0.99995, "1")]
    [DataRow(1e-10, "0")]
    [DataRow(1e11, "100000000000")]
    [DataRow(-999999999999.0, "-999999999999")]
    public void WriteReal_Standard_RoundsToTenThousandthsWithoutExponentOrTrailingZeros(double value, string expected)
    {
        Assert.AreEqual(expected, Render(w => w.WriteReal(value)));
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    [DataRow(0.00005, "0.0001", DisplayName = "tie goes away from zero although the double is not exactly 5e-5")]
    [DataRow(-0.00005, "-0.0001")]
    [DataRow(0.00004, "0")]
    [DataRow(-0.00004, "0", DisplayName = "negative that rounds to zero is 0, not -0")]
    [DataRow(-0.00001, "0")]
    [DataRow(0.00015, "0.0002", DisplayName = "tie decided on the decimal digits, not on the nearest double")]
    [DataRow(0.00025, "0.0003")]
    [DataRow(2.00005, "2.0001")]
    [DataRow(-2.00005, "-2.0001")]
    [DataRow(0.00014, "0.0001")]
    [DataRow(0.00016, "0.0002")]
    public void WriteReal_Standard_RoundingEdges(double value, string expected)
    {
        Assert.AreEqual(expected, Render(w => w.WriteReal(value)));
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    [DataRow(0.00005, "0.00005")]
    [DataRow(0.0000005, "0.000001")]
    [DataRow(0.0000004, "0")]
    [DataRow(-0.0000004, "0")]
    [DataRow(0.123456, "0.123456")]
    [DataRow(-0.123456, "-0.123456")]
    [DataRow(1.5, "1.5")]
    [DataRow(0.9999995, "1")]
    [DataRow(255.0, "255")]
    [DataRow(1.0000001, "1")]
    public void WriteReal_Fine_RoundsToMillionths(double value, string expected)
    {
        Assert.AreEqual(expected, Render(w => w.WriteReal(value, PdfRealPrecision.Fine)));
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    [DataRow(1e12)]
    [DataRow(-1e12)]
    [DataRow(1e300)]
    public void WriteReal_NotFiniteOrTooLarge_Throws(double value)
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.WriteReal(value));
        Assert.AreEqual(0, output.WrittenCount, "A rejected value must not leave bytes behind.");
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    public void WriteReal_UndefinedPrecision_Throws()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.WriteReal(1, (PdfRealPrecision)9));
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    public void TryFormatReal_DestinationTooShort_ReturnsFalse()
    {
        Span<byte> destination = stackalloc byte[PdfValueWriter.MaxRealLength - 1];

        Assert.IsFalse(PdfValueWriter.TryFormatReal(1.5, PdfRealPrecision.Standard, destination, out int written));
        Assert.AreEqual(0, written);
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    public void TryFormatReal_ManyDigitsAtFinePrecision_FitsMaxRealLength()
    {
        Span<byte> destination = stackalloc byte[PdfValueWriter.MaxRealLength];

        Assert.IsTrue(PdfValueWriter.TryFormatReal(-123456789.123456, PdfRealPrecision.Fine, destination, out int written));
        Assert.AreEqual("-123456789.123456", Encoding.ASCII.GetString(destination[..written]));
        Assert.IsTrue(written <= PdfValueWriter.MaxRealLength);
    }

    // Names -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-031")]
    [DataRow("Type", "/Type")]
    [DataRow("F1", "/F1")]
    [DataRow("", "/")]
    [DataRow("A B", "/A#20B")]
    [DataRow("#", "/#23")]
    [DataRow("a(b)c<d>[e]{f}/g%h", "/a#28b#29c#3Cd#3E#5Be#5D#7Bf#7D#2Fg#25h")]
    [DataRow("!~", "/!~", DisplayName = "0x21 and 0x7E are the ends of the plain range")]
    [DataRow("é", "/#C3#A9", DisplayName = "non-ASCII is UTF-8 and escaped byte by byte")]
    [DataRow("€", "/#E2#82#AC")]
    [DataRow("\U0001F600", "/#F0#9F#98#80")]
    [DataRow("a\tb", "/a#09b")]
    [DataRow("a\u007Fb", "/a#7Fb")]
    public void WriteName_Text_EscapesBytesOutsideThePlainRange(string name, string expected)
    {
        Assert.AreEqual(expected, Render(w => w.WriteName(name)));
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void WriteName_Bytes_EscapesEveryByteValue()
    {
        byte[] all = [0x01, 0x20, 0x21, 0x7E, 0x7F, 0x80, 0xFF];

        Assert.AreEqual("/#01#20!~#7F#80#FF", Render(w => w.WriteName(all)));
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void WriteName_127Bytes_IsAccepted()
    {
        string name = new('a', 127);

        Assert.AreEqual("/" + name, Render(w => w.WriteName(name)));
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void WriteName_127BytesThatNeedEscapes_IsAcceptedAndTheLimitCountsBytesBeforeEscaping()
    {
        string name = new(' ', 127);

        string text = Render(w => w.WriteName(name));

        Assert.AreEqual(1 + (127 * 3), text.Length);
        Assert.AreEqual("/" + string.Concat(Enumerable.Repeat("#20", 127)), text);
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void WriteName_128Bytes_Throws()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);

        Assert.ThrowsExactly<ArgumentException>(() => writer.WriteName(new string('a', 128)));
        Assert.ThrowsExactly<ArgumentException>(() => writer.WriteName(new byte[128]));
        Assert.AreEqual(0, output.WrittenCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void WriteName_LimitIsInUtf8Bytes_NotCharacters()
    {
        string sixtyThreeAccents = new('é', 63); // 126 bytes
        string expected127 = sixtyThreeAccents + "a"; // 127 bytes
        string expected128 = sixtyThreeAccents + "ab"; // 128 bytes

        Assert.AreEqual("/" + string.Concat(Enumerable.Repeat("#C3#A9", 63)) + "a", Render(w => w.WriteName(expected127)));
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);
        Assert.ThrowsExactly<ArgumentException>(() => writer.WriteName(expected128));
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void WriteName_ZeroByteOrInvalidUtf16_Throws()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);

        Assert.ThrowsExactly<ArgumentException>(() => writer.WriteName("a\0b"));
        Assert.ThrowsExactly<ArgumentException>(() => writer.WriteName(new byte[] { 0x61, 0x00 }));
        Assert.ThrowsExactly<ArgumentException>(() => writer.WriteName("a\uD800"));
        Assert.ThrowsExactly<ArgumentException>(() => writer.WriteName("\uDC00a"));
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void EncodedLength_Name_MatchesTheBytesThatAreWritten()
    {
        byte[] name = [0x41, 0x20, 0x28, 0x7A, 0xC3, 0xA9];
        string written = Render(w => w.WriteName(name));

        Assert.AreEqual(written.Length, PdfName.EncodedLength(name));
        Assert.AreEqual("/A#20#28z#C3#A9", written);
    }

    // Strings ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-033")]
    public void WriteLiteralString_PlainBytes_AreCopiedBetweenParentheses()
    {
        Assert.AreEqual("(Hello, world!)", Render(static w => w.WriteLiteralString("Hello, world!"u8)));
        Assert.AreEqual("()", Render(static w => w.WriteLiteralString([])));
    }

    [TestMethod]
    [Requirement("FR-PDF-033")]
    public void WriteLiteralString_BackslashAndParentheses_AreEscaped()
    {
        Assert.AreEqual("(a\\(b\\)\\\\c)", Render(static w => w.WriteLiteralString("a(b)\\c"u8)));
    }

    [TestMethod]
    [Requirement("FR-PDF-033")]
    public void WriteLiteralString_ControlAndHighBytes_AreThreeDigitOctalEscapes()
    {
        byte[] bytes = [0x00, 0x0A, 0x0D, 0x1F, 0x20, 0x7E, 0x7F, 0x80, 0xFF, 0x41];

        // 0x20 and 0x7E stay literal; 0x7F and everything above are octal as well.
        Assert.AreEqual("(\\000\\012\\015\\037 ~\\177\\200\\377A)", Render(w => w.WriteLiteralString(bytes)));
    }

    [TestMethod]
    [Requirement("FR-PDF-033")]
    public void WriteLiteralString_LongerThanOneChunk_EscapesAcrossTheBoundary()
    {
        // 1,300 bytes cycling through a character that needs escaping at every position of the 512-byte chunks.
        byte[] source = new byte[1300];
        StringBuilder expected = new("(");
        for (int index = 0; index < source.Length; index++)
        {
            source[index] = (byte)"()\\x\n"[index % 5];
            expected.Append(source[index] switch
            {
                (byte)'(' => "\\(",
                (byte)')' => "\\)",
                (byte)'\\' => "\\\\",
                (byte)'\n' => "\\012",
                _ => "x",
            });
        }

        expected.Append(')');
        Assert.AreEqual(expected.ToString(), Render(w => w.WriteLiteralString(source)));
    }

    [TestMethod]
    [Requirement("FR-PDF-033")]
    public void WriteHexString_Bytes_AreUppercaseHexBetweenAngleBrackets()
    {
        Assert.AreEqual("<00ABCDEF1F>", Render(static w => w.WriteHexString([0x00, 0xAB, 0xCD, 0xEF, 0x1F])));
        Assert.AreEqual("<>", Render(static w => w.WriteHexString([])));
    }

    [TestMethod]
    [Requirement("FR-PDF-033")]
    public void WriteHexString_LongerThanOneChunk_WritesEveryByte()
    {
        byte[] source = new byte[1500];
        StringBuilder expected = new("<");
        for (int index = 0; index < source.Length; index++)
        {
            source[index] = (byte)(index * 7);
            expected.Append(((byte)(index * 7)).ToString("X2", CultureInfo.InvariantCulture));
        }

        expected.Append('>');
        Assert.AreEqual(expected.ToString(), Render(w => w.WriteHexString(source)));
    }

    [TestMethod]
    [Requirement("FR-PDF-032")]
    [DataRow("", "()")]
    [DataRow("Quarterly review", "(Quarterly review)")]
    [DataRow("Hello (world)", "(Hello \\(world\\))")]
    [DataRow("a\\b", "(a\\\\b)")]
    [DataRow(" ~", "( ~)", DisplayName = "0x20 and 0x7E are printable ASCII")]
    public void WriteTextString_PrintableAscii_IsALiteralString(string value, string expected)
    {
        Assert.AreEqual(expected, Render(w => w.WriteTextString(value)));
    }

    [TestMethod]
    [Requirement("FR-PDF-032")]
    [DataRow("Café", "(\\376\\377\\000C\\000a\\000f\\000\\351)", DisplayName = "Latin-1 letter")]
    [DataRow("€", "(\\376\\377 \\254)", DisplayName = "euro sign U+20AC: 0x20 is a printable space")]
    [DataRow("\U0001F600", "(\\376\\377\\330=\\336\\000)", DisplayName = "surrogate pair D83D DE00")]
    [DataRow("a\tb", "(\\376\\377\\000a\\000\\011\\000b)", DisplayName = "a control character forces UTF-16BE")]
    [DataRow("\u007F", "(\\376\\377\\000\\177)", DisplayName = "DEL is not printable ASCII")]
    [DataRow("(é)", "(\\376\\377\\000\\(\\000\\351\\000\\))", DisplayName = "parentheses inside UTF-16BE are escaped")]
    public void WriteTextString_NonAscii_IsUtf16BigEndianWithByteOrderMark(string value, string expected)
    {
        Assert.AreEqual(expected, Render(w => w.WriteTextString(value)));
    }

    [TestMethod]
    [Requirement("FR-PDF-032")]
    public void WriteTextString_UnpairedSurrogates_BecomeTheReplacementCharacter()
    {
        // Built at run time: a lone surrogate in an attribute argument would be mangled by the metadata encoding.
        string highAlone = new(['\uD800']);
        string lowThenLetter = new(['\uDC00', 'x']);
        string highThenLetter = new(['\uD800', 'x']);

        Assert.AreEqual("(\\376\\377\\377\\375)", Render(w => w.WriteTextString(highAlone)));
        Assert.AreEqual("(\\376\\377\\377\\375\\000x)", Render(w => w.WriteTextString(lowThenLetter)));
        Assert.AreEqual("(\\376\\377\\377\\375\\000x)", Render(w => w.WriteTextString(highThenLetter)));
    }
    [TestMethod]
    [Requirement("FR-PDF-032")]
    [DataRow(1)]
    [DataRow(255)]
    [DataRow(254)]
    [DataRow(253)]
    [DataRow(252)]
    [DataRow(700)]
    public void WriteTextString_LongText_DecodesBackThroughTheChunks(int accents)
    {
        // The surrogate pair is placed so that it straddles, or just fits, the 512-byte chunk edge for the counts 252 to 255.
        string text = new string('é', accents) + "\U0001F600" + "end";

        string written = Render(w => w.WriteTextString(text));

        byte[] decoded = UnescapeLiteral(written);
        CollectionAssert.AreEqual(Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(text)).ToArray(), decoded);
    }

    [TestMethod]
    [Requirement("FR-PDF-032")]
    public void WriteTextString_InPdf20_StillUsesUtf16BigEndian()
    {
        // The writer has no version switch for text strings: UTF-8 text strings of PDF 2.0 are not used for compatibility (FR-PDF-032).
        Assert.AreEqual("(\\376\\377\\000\\351)", Render(static w => w.WriteTextString("é")));
    }

    // Dates -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-034")]
    public void WriteDate_Utc_EndsInZInBothForms()
    {
        DateTimeOffset value = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

        Assert.AreEqual("(D:20260102030405Z)", Render(w => w.WriteDate(value, PdfDateForm.Pdf1)));
        Assert.AreEqual("(D:20260102030405Z)", Render(w => w.WriteDate(value, PdfDateForm.Pdf2)));
    }

    [TestMethod]
    [Requirement("FR-PDF-034")]
    [DataRow(5, 30, "(D:20261231235959+05'30')", "(D:20261231235959+05'30)")]
    [DataRow(-8, 0, "(D:20261231235959-08'00')", "(D:20261231235959-08'00)")]
    [DataRow(0, -45, "(D:20261231235959-00'45')", "(D:20261231235959-00'45)", DisplayName = "negative offset below one hour keeps its sign")]
    [DataRow(14, 0, "(D:20261231235959+14'00')", "(D:20261231235959+14'00)")]
    public void WriteDate_WithOffset_UsesTheFormOfTheVersion(int hours, int minutes, string pdf1, string pdf2)
    {
        DateTimeOffset value = new(2026, 12, 31, 23, 59, 59, new TimeSpan(hours, minutes, 0));

        Assert.AreEqual(pdf1, Render(w => w.WriteDate(value, PdfDateForm.Pdf1)));
        Assert.AreEqual(pdf2, Render(w => w.WriteDate(value, PdfDateForm.Pdf2)));
    }

    [TestMethod]
    [Requirement("FR-PDF-034")]
    public void WriteDate_FractionOfSecondAndEarlyYear_AreTruncatedAndPadded()
    {
        DateTimeOffset value = new(new DateTime(1, 1, 1, 0, 0, 0, 999, DateTimeKind.Utc));

        Assert.AreEqual("(D:00010101000000Z)", Render(w => w.WriteDate(value, PdfDateForm.Pdf2)));
    }

    [TestMethod]
    [Requirement("FR-PDF-034")]
    public void WriteDate_UndefinedForm_Throws()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.WriteDate(DateTimeOffset.UnixEpoch, (PdfDateForm)7));
        Assert.AreEqual(0, output.WrittenCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-034")]
    public void PdfDateTryFormat_ShortDestination_ReturnsFalse()
    {
        Span<byte> destination = stackalloc byte[PdfDate.MaxLength - 1];

        Assert.IsFalse(PdfDate.TryFormat(DateTimeOffset.UnixEpoch, PdfDateForm.Pdf1, destination, out int written));
        Assert.AreEqual(0, written);
    }

    // References, arrays and dictionaries -----------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void WriteReference_ObjectNumber_WritesGenerationZero()
    {
        Assert.AreEqual("12 0 R", Render(static w => w.WriteReference(12)));
    }

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void WriteReference_BelowOne_Throws()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.WriteReference(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.WriteReference(-1));
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    public void Arrays_Numbers_AreSeparatedBySingleSpaces()
    {
        string text = Render(static w =>
        {
            w.BeginArray();
            w.WriteInteger(1);
            w.WriteReal(2.5);
            w.WriteInteger(-3);
            w.EndArray();
        });

        Assert.AreEqual("[1 2.5 -3]", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    public void Arrays_MixedValues_NeedASpaceOnlyBetweenRegularCharacters()
    {
        string text = Render(static w =>
        {
            w.BeginArray();
            w.WriteName("A");
            w.WriteInteger(1);
            w.WriteLiteralString("s"u8);
            w.WriteReference(2);
            w.WriteBoolean(true);
            w.WriteNull();
            w.WriteName("B");
            w.WriteName("C");
            w.WriteInteger(4);
            w.BeginArray();
            w.EndArray();
            w.WriteHexString([0x01]);
            w.EndArray();
        });

        Assert.AreEqual("[/A 1(s)2 0 R true null/B/C 4[]<01>]", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-030")]
    public void Dictionaries_KeysAndValues_AreWrittenCompactly()
    {
        string text = Render(static w =>
        {
            w.BeginDictionary();
            w.WriteName("Type");
            w.WriteName("Page");
            w.WriteName("Count");
            w.WriteInteger(3);
            w.WriteName("Parent");
            w.WriteReference(2);
            w.WriteName("MediaBox");
            w.BeginArray();
            w.WriteInteger(0);
            w.WriteInteger(0);
            w.WriteReal(720);
            w.WriteReal(405.5);
            w.EndArray();
            w.WriteName("Title");
            w.WriteTextString("Deck");
            w.WriteName("Nested");
            w.BeginDictionary();
            w.WriteName("Empty");
            w.BeginDictionary();
            w.EndDictionary();
            w.EndDictionary();
            w.EndDictionary();
        });

        Assert.AreEqual("<</Type/Page/Count 3/Parent 2 0 R/MediaBox[0 0 720 405.5]/Title(Deck)/Nested<</Empty<<>>>>>>", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void Depth_ReflectsTheOpenContainers()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);

        Assert.AreEqual(0, writer.Depth);
        writer.BeginArray();
        writer.BeginDictionary();
        Assert.AreEqual(2, writer.Depth);
        writer.EndDictionary();
        writer.EndArray();
        Assert.AreEqual(0, writer.Depth);
    }

    [TestMethod]
    [Requirement("FR-PDF-021")]
    public void WriteLineFeed_BetweenValues_WritesLfAndNeedsNoSpace()
    {
        string text = Render(static w =>
        {
            w.WriteInteger(1);
            w.WriteLineFeed();
            w.WriteInteger(2);
        });

        Assert.AreEqual("1\n2", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-021")]
    public void WriteLineFeed_InsideAContainer_Throws()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);
        writer.BeginArray();

        Assert.ThrowsExactly<InvalidOperationException>(writer.WriteLineFeed);
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void Dictionary_NonNameWhereAKeyIsDue_Throws()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);
        writer.BeginDictionary();

        Assert.ThrowsExactly<InvalidOperationException>(() => writer.WriteInteger(1));
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.WriteTextString("x"));
        Assert.ThrowsExactly<InvalidOperationException>(writer.BeginArray);
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void EndDictionary_KeyWithoutValue_Throws()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);
        writer.BeginDictionary();
        writer.WriteName("Key");

        Assert.ThrowsExactly<InvalidOperationException>(writer.EndDictionary);
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void End_WrongOrMissingContainer_Throws()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);

        Assert.ThrowsExactly<InvalidOperationException>(writer.EndArray);
        Assert.ThrowsExactly<InvalidOperationException>(writer.EndDictionary);
        writer.BeginArray();
        Assert.ThrowsExactly<InvalidOperationException>(writer.EndDictionary);
        writer.EndArray();
        writer.BeginDictionary();
        Assert.ThrowsExactly<InvalidOperationException>(writer.EndArray);
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void BeginArray_BeyondMaxDepth_Throws()
    {
        using PooledBufferWriter output = new();
        PdfValueWriter writer = new(output);
        for (int level = 0; level < PdfValueWriter.MaxDepth; level++)
        {
            writer.BeginArray();
        }

        Assert.ThrowsExactly<InvalidOperationException>(writer.BeginArray);
        for (int level = 0; level < PdfValueWriter.MaxDepth; level++)
        {
            writer.EndArray();
        }

        Assert.AreEqual(0, writer.Depth);
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void WriteName_RejectedName_LeavesTheDictionaryUsable()
    {
        string text = Render(static w =>
        {
            w.BeginDictionary();
            Assert.ThrowsExactly<ArgumentException>(() => w.WriteName(new string('a', 128)));
            w.WriteName("K");
            w.WriteInteger(1);
            w.EndDictionary();
        });

        Assert.AreEqual("<</K 1>>", text);
    }

    [TestMethod]
    public void Constructor_NullOutput_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(static () => _ = new PdfValueWriter(null!));
    }

    // Culture and determinism -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-030")]
    [Requirement("FR-PDF-034")]
    public void Values_UnderAnotherCulture_AreWrittenTheSame()
    {
        var foreign = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        foreign.NumberFormat.NegativeSign = "−";
        foreign.NumberFormat.NumberDecimalSeparator = ",";
        foreign.NumberFormat.NumberGroupSeparator = ".";
        foreign.NumberFormat.PositiveSign = "plus";
        CultureInfo original = CultureInfo.CurrentCulture;
        string text;
        try
        {
            CultureInfo.CurrentCulture = foreign;
            text = Render(static w =>
            {
                w.BeginArray();
                w.WriteInteger(-1234567);
                w.WriteReal(-1234.5678);
                w.WriteReal(0.00005, PdfRealPrecision.Fine);
                w.WriteReference(1000);
                w.WriteDate(new DateTimeOffset(2026, 3, 4, 5, 6, 7, new TimeSpan(-3, -30, 0)), PdfDateForm.Pdf1);
                w.EndArray();
            });
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        Assert.AreEqual("[-1234567 -1234.5678 0.00005 1000 0 R(D:20260304050607-03'30')]", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-007")]
    public void SameCalls_GiveIdenticalBytes()
    {
        static string Build(PdfValueWriter w)
        {
            w.BeginDictionary();
            w.WriteName("A");
            w.WriteReal(1.0 / 3.0);
            w.EndDictionary();
            return string.Empty;
        }

        Assert.AreEqual(Render(w => Build(w)), Render(w => Build(w)));
        Assert.AreEqual("<</A 0.3333>>", Render(w => Build(w)));
    }

    [TestMethod]
    [Requirement("IR-PDF-007")]
    public void WriterTypes_AreInternal()
    {
        Type[] writerTypes = typeof(PdfValueWriter).Assembly.GetTypes()
            .Where(static type => type.Namespace == "PowerSharp.Export.Pdf.Writer")
            .ToArray();

        Assert.IsTrue(writerTypes.Length >= 4, "The writer namespace should hold the value writer and its helpers.");
        foreach (Type type in writerTypes)
        {
            Assert.IsFalse(type.IsVisible, $"{type.FullName} must be internal (IR-PDF-007).");
        }
    }

    private static byte[] UnescapeLiteral(string literal)
    {
        Assert.IsTrue(literal.StartsWith('(') && literal.EndsWith(')'), literal);
        List<byte> bytes = [];
        for (int index = 1; index < literal.Length - 1; index++)
        {
            char c = literal[index];
            if (c != '\\')
            {
                bytes.Add((byte)c);
                continue;
            }

            char next = literal[index + 1];
            if (next is >= '0' and <= '7')
            {
                bytes.Add((byte)(((next - '0') << 6) | ((literal[index + 2] - '0') << 3) | (literal[index + 3] - '0')));
                index += 3;
            }
            else
            {
                bytes.Add((byte)next);
                index++;
            }
        }

        return [.. bytes];
    }
}
