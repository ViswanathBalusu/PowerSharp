// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Syntax;

/// <summary>
/// Tests of <see cref="PdfStringDecoder"/>, <see cref="PdfName"/> and <see cref="PdfNameTable"/> (T31.02.02, FR-IMP-022 to FR-IMP-024). The expected bytes are
/// written out from ISO 32000-2 sections 7.3.4.2, 7.3.4.3 and 7.3.5, not computed by the decoders.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-022")]
[Requirement("FR-IMP-023")]
[Requirement("FR-IMP-024")]
public sealed class PdfStringTests
{
    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3119 = DiagnosticCode.Parse("PS3119", CultureInfo.InvariantCulture);

    private static byte[] Latin1(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private static byte[] Literal(string content)
    {
        return Literal(Latin1(content));
    }

    private static byte[] Literal(byte[] input)
    {
        int length = PdfStringDecoder.DecodeLiteral(input, default);
        byte[] output = new byte[length];
        Assert.AreEqual(length, PdfStringDecoder.DecodeLiteral(input, output));
        return output;
    }

    private static byte[] Hex(string content, out bool recovered)
    {
        byte[] input = Latin1(content);
        int length = PdfStringDecoder.DecodeHex(input, default, out bool measured);
        byte[] output = new byte[length];
        Assert.AreEqual(length, PdfStringDecoder.DecodeHex(input, output, out recovered));
        Assert.AreEqual(measured, recovered);
        return output;
    }

    private static byte[] Name(string content, out bool recovered)
    {
        byte[] input = Latin1(content);
        int length = PdfStringDecoder.DecodeName(input, default, out bool measured);
        byte[] output = new byte[length];
        Assert.AreEqual(length, PdfStringDecoder.DecodeName(input, output, out recovered));
        Assert.AreEqual(measured, recovered);
        return output;
    }

    private static LimitGuard NewGuard(out ImportDiagnosticAggregator aggregator)
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        aggregator = new ImportDiagnosticAggregator(reporter, "test");
        return new LimitGuard(reporter, CancellationToken.None) { Aggregator = aggregator };
    }

    // ------------------------------------------------------------------ literal strings (section 7.3.4.2)

    [TestMethod]
    public void Literal_PlainBytes_AreUnchanged()
    {
        CollectionAssert.AreEqual(Latin1("This is a string"), Literal("This is a string"));
        CollectionAssert.AreEqual(Array.Empty<byte>(), Literal(string.Empty));
        CollectionAssert.AreEqual(new byte[] { 0x00, 0x80, 0xFF }, Literal([0x00, 0x80, 0xFF]));
    }

    [TestMethod]
    public void Literal_BalancedParentheses_AreKept()
    {
        // The standard's examples: "(This string contains \245two octal characters\307.)" aside, nested balanced parentheses stay as they are.
        CollectionAssert.AreEqual(Latin1("Strings may contain balanced parentheses ( ) and special characters (*!&}^% and so on)."), Literal("Strings may contain balanced parentheses ( ) and special characters (*!&}^% and so on)."));
        CollectionAssert.AreEqual(Latin1("a(b(c))d"), Literal("a(b(c))d"));
    }

    [TestMethod]
    public void Literal_EachNamedEscape_DecodesToItsByte()
    {
        CollectionAssert.AreEqual(new byte[] { 0x0A }, Literal("\\n"));
        CollectionAssert.AreEqual(new byte[] { 0x0D }, Literal("\\r"));
        CollectionAssert.AreEqual(new byte[] { 0x09 }, Literal("\\t"));
        CollectionAssert.AreEqual(new byte[] { 0x08 }, Literal("\\b"));
        CollectionAssert.AreEqual(new byte[] { 0x0C }, Literal("\\f"));
        CollectionAssert.AreEqual(new byte[] { 0x28 }, Literal("\\("));
        CollectionAssert.AreEqual(new byte[] { 0x29 }, Literal("\\)"));
        CollectionAssert.AreEqual(new byte[] { 0x5C }, Literal("\\\\"));
        CollectionAssert.AreEqual(Latin1("a\nb\rc\td(e)f\\g"), Literal("a\\nb\\rc\\td\\(e\\)f\\\\g"));
    }

    [TestMethod]
    public void Literal_OctalEscapes_TakeOneToThreeDigits()
    {
        // The standard: \053 \53 and \0053 (the last is \005 followed by the digit 3). "\245" and "\307" are bytes A5 and C7.
        CollectionAssert.AreEqual(new byte[] { 0x2B }, Literal("\\053"));
        CollectionAssert.AreEqual(new byte[] { 0x2B }, Literal("\\53"));
        CollectionAssert.AreEqual(new byte[] { 0x05, 0x33 }, Literal("\\0053"));
        CollectionAssert.AreEqual(new byte[] { 0x00 }, Literal("\\0"));
        CollectionAssert.AreEqual(new byte[] { 0x07 }, Literal("\\7"));
        CollectionAssert.AreEqual(new byte[] { 0xA5 }, Literal("\\245"));
        CollectionAssert.AreEqual(new byte[] { 0xC7 }, Literal("\\307"));
        CollectionAssert.AreEqual(new byte[] { 0xFF }, Literal("\\377"));
    }

    [TestMethod]
    public void Literal_OctalEscape_StopsAtANonOctalDigit()
    {
        // \18 is \1 and the digit 8; \7a is \7 and a letter.
        CollectionAssert.AreEqual(new byte[] { 0x01, 0x38 }, Literal("\\18"));
        CollectionAssert.AreEqual(new byte[] { 0x07, 0x61 }, Literal("\\7a"));
        CollectionAssert.AreEqual(new byte[] { 0x41, 0x31 }, Literal("\\1011"));
    }

    [TestMethod]
    public void Literal_OctalEscapeAboveOneByte_KeepsTheLowEightBits()
    {
        // The standard: high-order overflow is ignored. \400 is 256, which is 0; \777 is 511, which is FF.
        CollectionAssert.AreEqual(new byte[] { 0x00 }, Literal("\\400"));
        CollectionAssert.AreEqual(new byte[] { 0xFF }, Literal("\\777"));
        CollectionAssert.AreEqual(new byte[] { 0x01 }, Literal("\\401"));
    }

    [TestMethod]
    public void Literal_BackslashBeforeAnEndOfLine_IsALineContinuation()
    {
        // The standard's example: the string is "These two strings are the same."
        CollectionAssert.AreEqual(Latin1("These two strings are the same."), Literal("These \\\ntwo strings \\\nare the same."));
        CollectionAssert.AreEqual(Latin1("ab"), Literal("a\\\nb"));
        CollectionAssert.AreEqual(Latin1("ab"), Literal("a\\\rb"));
        CollectionAssert.AreEqual(Latin1("ab"), Literal("a\\\r\nb"));
        CollectionAssert.AreEqual(Latin1("a\nb"), Literal("a\\\r\n\nb"));
        CollectionAssert.AreEqual(Latin1("ab"), Literal("a\\\r\\\nb"));
        CollectionAssert.AreEqual(Array.Empty<byte>(), Literal("\\\r\n"));
    }

    [TestMethod]
    public void Literal_UnescapedEndOfLine_IsNormalizedToLineFeed()
    {
        CollectionAssert.AreEqual(Latin1("a\nb"), Literal("a\r\nb"));
        CollectionAssert.AreEqual(Latin1("a\nb"), Literal("a\rb"));
        CollectionAssert.AreEqual(Latin1("a\nb"), Literal("a\nb"));
        CollectionAssert.AreEqual(Latin1("a\n\nb"), Literal("a\r\rb"));
        CollectionAssert.AreEqual(Latin1("a\n\nb"), Literal("a\r\n\r\nb"));
        CollectionAssert.AreEqual(Latin1("a\n\nb"), Literal("a\n\nb"));
        CollectionAssert.AreEqual(Latin1("a\n\nb"), Literal("a\r\n\nb"));
        CollectionAssert.AreEqual(Latin1("\n"), Literal("\r"));
        CollectionAssert.AreEqual(Latin1("\n"), Literal("\r\n"));
    }

    [TestMethod]
    public void Literal_EscapedCarriageReturnLetter_IsNotNormalized()
    {
        // The two-character escape \r is a carriage return; only an unescaped CR in the file is read as LF.
        CollectionAssert.AreEqual(new byte[] { 0x0D, 0x0A }, Literal("\\r\\n"));
    }

    [TestMethod]
    public void Literal_UnknownEscape_DropsTheBackslash()
    {
        CollectionAssert.AreEqual(Latin1("q"), Literal("\\q"));
        CollectionAssert.AreEqual(Latin1("8"), Literal("\\8"));
        CollectionAssert.AreEqual(Latin1("9 "), Literal("\\9 "));
        CollectionAssert.AreEqual(new byte[] { 0xE9 }, Literal([0x5C, 0xE9]));
    }

    [TestMethod]
    public void Literal_BackslashAtTheEnd_IsIgnored()
    {
        // This is what an unterminated string that ends in a backslash looks like (the lexer reported PS3104 for it).
        CollectionAssert.AreEqual(Latin1("ab"), Literal("ab\\"));
        CollectionAssert.AreEqual(Array.Empty<byte>(), Literal("\\"));
        CollectionAssert.AreEqual(Latin1("a\\"), Literal("a\\\\"));
    }

    [TestMethod]
    public void Literal_OctalEscapeCutByTheEnd_UsesTheDigitsThatAreThere()
    {
        CollectionAssert.AreEqual(new byte[] { 0x05 }, Literal("\\5"));
        CollectionAssert.AreEqual(new byte[] { 0x2B }, Literal("\\53"));
    }

    [TestMethod]
    public void Literal_ShortDestination_KeepsTheStartAndReturnsTheWholeLength()
    {
        byte[] input = Latin1("a\\101\r\nb\\\nc");

        byte[] destination = new byte[3];
        int length = PdfStringDecoder.DecodeLiteral(input, destination);

        // The whole string is "aA", LF, "b", "c": five bytes.
        Assert.AreEqual(5, length);
        CollectionAssert.AreEqual(new byte[] { 0x61, 0x41, 0x0A }, destination);
        Assert.AreEqual(5, PdfStringDecoder.DecodeLiteral(input, default));
        Assert.AreEqual(5, PdfStringDecoder.DecodeLiteral(input, new byte[5]));
    }

    [TestMethod]
    public void Literal_FromTheLexer_DecodesTheTokenContent()
    {
        byte[] data = Latin1("(a(b\\)c)\\101\\\r\nd) (x");
        var lexer = new PdfLexer(data);

        PdfToken first = lexer.Next();
        Assert.AreEqual(PdfTokenKind.LiteralString, first.Kind);
        CollectionAssert.AreEqual(Latin1("a(b)c)Ad"), Literal(lexer.GetContent(first).ToArray()));

        PdfToken second = lexer.Next();
        Assert.IsTrue(second.IsRecovered);
        CollectionAssert.AreEqual(Latin1("x"), Literal(lexer.GetContent(second).ToArray()));
    }

    // ------------------------------------------------------------------ hexadecimal strings (section 7.3.4.3)

    [TestMethod]
    public void Hex_Digits_DecodeToBytesInEitherCase()
    {
        CollectionAssert.AreEqual(Latin1("Hello"), Hex("48656C6c6F", out bool recovered));
        Assert.IsFalse(recovered);
        CollectionAssert.AreEqual(new byte[] { 0x00, 0xFF, 0xAB, 0xCD, 0xEF }, Hex("00ffABcdEf", out _));
        CollectionAssert.AreEqual(Array.Empty<byte>(), Hex(string.Empty, out recovered));
        Assert.IsFalse(recovered);
    }

    [TestMethod]
    public void Hex_OddDigit_IsFollowedByZero()
    {
        // The standard's example: <901FA> is <901FA0>.
        CollectionAssert.AreEqual(new byte[] { 0x90, 0x1F, 0xA0 }, Hex("901FA", out bool recovered));
        Assert.IsFalse(recovered);
        CollectionAssert.AreEqual(new byte[] { 0x70 }, Hex("7", out _));
        CollectionAssert.AreEqual(new byte[] { 0x12, 0x30 }, Hex("123", out _));
    }

    [TestMethod]
    public void Hex_WhiteSpace_IsIgnoredEverywhere()
    {
        CollectionAssert.AreEqual(new byte[] { 0x90, 0x1F, 0xA0 }, Hex("9 0\t1\nF\rA\f\0", out bool recovered));
        Assert.IsFalse(recovered);
        CollectionAssert.AreEqual(new byte[] { 0x48, 0x65 }, Hex(" 4\r\n8 6 \n 5 ", out _));
        CollectionAssert.AreEqual(Array.Empty<byte>(), Hex(" \t\r\n\f\0", out recovered));
        Assert.IsFalse(recovered);
    }

    [TestMethod]
    public void Hex_OtherBytes_AreSkippedAndReported()
    {
        // The 'G' is not a digit: it is dropped, so 4 and 8 join; 'z' and '%' too.
        CollectionAssert.AreEqual(new byte[] { 0x48 }, Hex("4G8", out bool recovered));
        Assert.IsTrue(recovered);
        CollectionAssert.AreEqual(new byte[] { 0xAB }, Hex("Az%B", out recovered));
        Assert.IsTrue(recovered);
        CollectionAssert.AreEqual(Array.Empty<byte>(), Hex("xyz", out recovered));
        Assert.IsTrue(recovered);
    }

    [TestMethod]
    public void Hex_ShortDestination_KeepsTheStartAndReturnsTheWholeLength()
    {
        byte[] destination = new byte[2];
        int length = PdfStringDecoder.DecodeHex(Latin1("0102030"), destination, out _);

        Assert.AreEqual(4, length);
        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02 }, destination);
    }

    // ------------------------------------------------------------------ names (section 7.3.5)

    [TestMethod]
    public void Name_WithoutEscapes_IsUnchanged()
    {
        CollectionAssert.AreEqual(Latin1("Name1"), Name("Name1", out bool recovered));
        Assert.IsFalse(recovered);
        CollectionAssert.AreEqual(Latin1("A;Name_With-Various***Characters?"), Name("A;Name_With-Various***Characters?", out _));
        CollectionAssert.AreEqual(Array.Empty<byte>(), Name(string.Empty, out recovered));
        Assert.IsFalse(recovered);
    }

    [TestMethod]
    public void Name_HashEscapes_DecodeToBytes()
    {
        // The standard's examples: /Lime#20Green is "Lime Green", /paired#28#29parentheses has parentheses, /The_Key_of_F#23_Minor has a number sign.
        CollectionAssert.AreEqual(Latin1("Lime Green"), Name("Lime#20Green", out bool recovered));
        Assert.IsFalse(recovered);
        CollectionAssert.AreEqual(Latin1("paired()parentheses"), Name("paired#28#29parentheses", out _));
        CollectionAssert.AreEqual(Latin1("The_Key_of_F#_Minor"), Name("The_Key_of_F#23_Minor", out _));
        CollectionAssert.AreEqual(Latin1("AB"), Name("A#42", out _));
        CollectionAssert.AreEqual(Latin1("AB"), Name("#41#42", out _));
        CollectionAssert.AreEqual(Latin1("AJ"), Name("A#4a", out _));
        CollectionAssert.AreEqual(Latin1("AJ"), Name("A#4A", out _));
        CollectionAssert.AreEqual(new byte[] { 0xFF, 0x80 }, Name("#ff#80", out _));
        CollectionAssert.AreEqual(new byte[] { 0xC3, 0xA9 }, Name("#C3#A9", out _));
    }

    [TestMethod]
    public void Name_BadHashEscape_StaysAndIsReported()
    {
        CollectionAssert.AreEqual(Latin1("a#"), Name("a#", out bool recovered));
        Assert.IsTrue(recovered);
        CollectionAssert.AreEqual(Latin1("a#4"), Name("a#4", out recovered));
        Assert.IsTrue(recovered);
        CollectionAssert.AreEqual(Latin1("#GG"), Name("#GG", out recovered));
        Assert.IsTrue(recovered);
        CollectionAssert.AreEqual(Latin1("#4G"), Name("#4G", out recovered));
        Assert.IsTrue(recovered);

        // The first number sign has '#' as its first digit, so it stays; the second one is the escape for A.
        CollectionAssert.AreEqual(Latin1("#A"), Name("##41", out recovered));
        Assert.IsTrue(recovered);

        // The escape that follows a bad one still decodes: "#4" stays, then #41 is A.
        CollectionAssert.AreEqual(Latin1("#4A"), Name("#4#41", out recovered));
        Assert.IsTrue(recovered);
    }

    [TestMethod]
    public void Name_EscapedNull_DecodesToAZeroByteAndIsReported()
    {
        CollectionAssert.AreEqual(new byte[] { 0x61, 0x00, 0x62 }, Name("a#00b", out bool recovered));
        Assert.IsTrue(recovered);
    }

    [TestMethod]
    public void Name_ShortDestination_KeepsTheStartAndReturnsTheWholeLength()
    {
        byte[] destination = new byte[2];
        int length = PdfStringDecoder.DecodeName(Latin1("A#42C#44"), destination, out _);

        Assert.AreEqual(4, length);
        CollectionAssert.AreEqual(new byte[] { 0x41, 0x42 }, destination);
    }

    // ------------------------------------------------------------------ interning (FR-IMP-024)

    [TestMethod]
    public void Table_EqualNames_AreTheSameObject()
    {
        var table = new PdfNameTable();

        PdfName plain = table.Intern(Latin1("AB"));
        PdfName escaped = table.Intern(Latin1("A#42"));
        PdfName again = table.Intern(Latin1("#41B"));

        Assert.AreSame(plain, escaped);
        Assert.AreSame(plain, again);
        Assert.AreEqual(1, table.Count);
        CollectionAssert.AreEqual(Latin1("AB"), plain.Bytes.ToArray());
    }

    [TestMethod]
    public void Table_DifferentBytes_AreDifferentNames()
    {
        var table = new PdfNameTable();

        PdfName lower = table.Intern(Latin1("a"));
        PdfName upper = table.Intern(Latin1("A"));
        PdfName empty = table.Intern(default);
        PdfName longer = table.Intern(Latin1("AA"));

        Assert.AreNotSame(lower, upper);
        Assert.AreNotEqual(lower, upper);
        Assert.AreNotSame(upper, longer);
        Assert.AreNotSame(empty, upper);
        Assert.AreEqual(4, table.Count);
        Assert.AreEqual(0, empty.Length);
    }

    [TestMethod]
    public void Table_ComparesBytesNotText()
    {
        var table = new PdfNameTable();

        // "é" as U+00E9 (C3 A9) and as "e" followed by U+0301 (65 CC 81) are different bytes, so different names.
        PdfName composed = table.Intern(Latin1("#C3#A9"));
        PdfName decomposed = table.Intern(Latin1("e#CC#81"));
        PdfName composedAgain = table.Intern([0xC3, 0xA9]);

        Assert.AreNotSame(composed, decomposed);
        Assert.AreSame(composed, composedAgain);
        Assert.AreEqual("\u00E9", composed.Text);
        Assert.AreEqual("/\u00E9", composed.ToString());
        Assert.AreEqual("e\u0301", decomposed.Text);
    }

    [TestMethod]
    public void Table_InvalidUtf8Name_ReadsAsLatin1ForMessages()
    {
        var table = new PdfNameTable();

        PdfName name = table.Intern(Latin1("#E9t#E9"));

        CollectionAssert.AreEqual(new byte[] { 0xE9, 0x74, 0xE9 }, name.Bytes.ToArray());
        Assert.AreEqual("\u00E9t\u00E9", name.Text);
    }

    [TestMethod]
    public void Table_TwoDocuments_DoNotShareNamesButTheNamesAreEqual()
    {
        var first = new PdfNameTable();
        var second = new PdfNameTable();

        PdfName a = first.Intern(Latin1("Type"));
        PdfName b = second.Intern(Latin1("Type"));

        Assert.AreNotSame(a, b);
        Assert.IsTrue(a.Equals(b));
        Assert.IsTrue(a.Equals((object)b));
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.IsTrue(a.Equals(Latin1("Type")));
        Assert.IsFalse(a.Equals(Latin1("Types")));
        Assert.IsFalse(a.Equals((PdfName?)null));
        Assert.AreEqual(0, new PdfNameTable().Count);
    }

    [TestMethod]
    public void Table_InternDecoded_SharesWithInternOfTokens()
    {
        var table = new PdfNameTable();

        PdfName fromBytes = table.InternDecoded(Latin1("Font Name"));
        PdfName fromToken = table.Intern(Latin1("Font#20Name"));

        Assert.AreSame(fromBytes, fromToken);
        Assert.AreEqual(1, table.Count);
    }

    [TestMethod]
    public void Table_LongEscapedName_UsesAHeapBufferAndInterns()
    {
        var table = new PdfNameTable();
        string escaped = new string('A', 300) + "#42";
        string expected = new string('A', 300) + "B";

        PdfName name = table.Intern(Latin1(escaped));

        Assert.AreEqual(301, name.Length);
        Assert.AreEqual(expected, name.Text);
        Assert.AreSame(name, table.Intern(Latin1(expected)));
    }

    [TestMethod]
    public void Table_FromTheLexer_InternsTheTokenContent()
    {
        byte[] data = Latin1("/Type /Ty#70e /Subtype");
        var lexer = new PdfLexer(data);
        var table = new PdfNameTable();

        PdfName first = table.Intern(lexer.GetContent(lexer.Next()));
        PdfName second = table.Intern(lexer.GetContent(lexer.Next()));
        PdfName third = table.Intern(lexer.GetContent(lexer.Next()));

        Assert.AreSame(first, second);
        Assert.AreNotSame(first, third);
        Assert.AreEqual("Subtype", third.Text);
    }

    [TestMethod]
    public void Table_LookupOfAKnownName_DoesNotAllocate()
    {
        var table = new PdfNameTable();
        byte[] plain = Latin1("MediaBox");
        byte[] escaped = Latin1("Media#42ox");
        PdfName expected = table.Intern(plain);

        // Warm up, so that nothing is left to compile or to initialize.
        Assert.AreSame(expected, table.Intern(plain));
        Assert.AreSame(expected, table.Intern(escaped));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            _ = table.Intern(plain);
            _ = table.Intern(escaped);
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.AreEqual(0, after - before);
    }

    // ------------------------------------------------------------------ limits (MaxStringBytes) and diagnostics

    [TestMethod]
    public void Limits_LiteralOverTheLimit_IsCutAndReportedAsPs3119()
    {
        LimitGuard guard = NewGuard(out ImportDiagnosticAggregator aggregator);
        PdfImportLimits limits = PdfImportLimits.Default with { MaxStringBytes = 4 };

        byte[] bytes = PdfStringDecoder.DecodeLiteral(Latin1("ab\\101cdef"), limits, guard);

        CollectionAssert.AreEqual(Latin1("abAc"), bytes);
        Assert.AreEqual(1, aggregator.GetCount(s_ps3119));
    }

    [TestMethod]
    public void Limits_LiteralWithinTheLimit_IsDecodedWithoutADiagnostic()
    {
        LimitGuard guard = NewGuard(out ImportDiagnosticAggregator aggregator);
        PdfImportLimits limits = PdfImportLimits.Default with { MaxStringBytes = 5 };

        byte[] bytes = PdfStringDecoder.DecodeLiteral(Latin1("a\\(b\r\nc"), limits, guard);

        CollectionAssert.AreEqual(Latin1("a(b\nc"), bytes);
        CollectionAssert.AreEqual(Array.Empty<byte>(), PdfStringDecoder.DecodeLiteral(default, limits, guard));
        Assert.AreEqual(0, aggregator.GetCount(s_ps3119));
    }

    [TestMethod]
    public void Limits_HexOverTheLimit_IsCutAndReportedAsPs3119()
    {
        LimitGuard guard = NewGuard(out ImportDiagnosticAggregator aggregator);
        PdfImportLimits limits = PdfImportLimits.Default with { MaxStringBytes = 2 };

        byte[] bytes = PdfStringDecoder.DecodeHex(Latin1("01 02 03 04 5"), limits, guard);

        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02 }, bytes);
        Assert.AreEqual(1, aggregator.GetCount(s_ps3119));
        Assert.AreEqual(0, aggregator.GetCount(s_ps3104));
    }

    [TestMethod]
    public void Limits_HexWithBadBytes_ReportsPs3104OncePerString()
    {
        LimitGuard guard = NewGuard(out ImportDiagnosticAggregator aggregator);

        byte[] bytes = PdfStringDecoder.DecodeHex(Latin1("4x8yz"), PdfImportLimits.Default, guard);

        CollectionAssert.AreEqual(new byte[] { 0x48 }, bytes);
        Assert.AreEqual(1, aggregator.GetCount(s_ps3104));
    }

    [TestMethod]
    public void Limits_NameOverTheLimit_IsCutAndReportedAsPs3119()
    {
        LimitGuard guard = NewGuard(out ImportDiagnosticAggregator aggregator);
        var table = new PdfNameTable(PdfImportLimits.Default with { MaxStringBytes = 3 }, guard);

        PdfName plain = table.Intern(Latin1("abcdef"));
        PdfName escaped = table.Intern(Latin1("a#62cdef"));

        Assert.AreEqual("abc", plain.Text);
        Assert.AreSame(plain, escaped);
        Assert.AreEqual(2, aggregator.GetCount(s_ps3119));
    }

    [TestMethod]
    public void Limits_NameWithoutAGuard_IsCutSilently()
    {
        var table = new PdfNameTable(PdfImportLimits.Default with { MaxStringBytes = 3 });

        Assert.AreEqual("abc", table.Intern(Latin1("abcdef")).Text);
        Assert.AreEqual("abc", table.InternDecoded(Latin1("abcdefg")).Text);
    }

    [TestMethod]
    public void Limits_NameWithABadEscape_ReportsPs3104()
    {
        LimitGuard guard = NewGuard(out ImportDiagnosticAggregator aggregator);
        var table = new PdfNameTable(null, guard);

        PdfName name = table.Intern(Latin1("a#zz"));
        _ = table.Intern(Latin1("b#00"));
        _ = table.Intern(Latin1("c#41"));

        Assert.AreEqual("a#zz", name.Text);
        Assert.AreEqual(2, aggregator.GetCount(s_ps3104));
    }

    // ------------------------------------------------------------------ robustness

    [TestMethod]
    public void Decoders_EveryPrefixOfDamagedInput_StayInsideTheInput()
    {
        byte[] input = Latin1("a\\1\\12\\123\\\r\n\\\\\\(#4#41 AB\r\n\\");

        for (int length = 0; length <= input.Length; length++)
        {
            ReadOnlySpan<byte> slice = input.AsSpan(0, length);
            int literal = PdfStringDecoder.DecodeLiteral(slice, default);
            int hex = PdfStringDecoder.DecodeHex(slice, default, out _);
            int name = PdfStringDecoder.DecodeName(slice, default, out _);

            Assert.IsLessThanOrEqualTo(length, literal);
            Assert.IsLessThanOrEqualTo((length / 2) + 1, hex);
            Assert.IsLessThanOrEqualTo(length, name);

            // A destination that is exactly the measured size is enough.
            Assert.AreEqual(literal, PdfStringDecoder.DecodeLiteral(slice, new byte[literal]));
            Assert.AreEqual(name, PdfStringDecoder.DecodeName(slice, new byte[name], out _));
        }
    }
}
