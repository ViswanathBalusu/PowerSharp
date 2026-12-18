// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Syntax;

/// <summary>
/// Tests of <see cref="PdfTextString"/> (T31.02.06, FR-IMP-026): the three encodings of ISO 32000-2 section 7.9.2.2, the language escapes of section
/// 7.9.2.2.1 and PDFDocEncoding as Annex D table D.2 lists it. The expected characters are written out from the table.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-026")]
public sealed class PdfTextStringTests
{
    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);

    // FE FF and the UTF-16BE code units of a text.
    private static byte[] Utf16(string text)
    {
        return [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)];
    }

    [TestMethod]
    public void PdfDocEncoding_AsciiAndLatin1_AreTheSameCharacters()
    {
        var text = PdfTextString.Decode("Hello, world"u8);

        Assert.AreEqual("Hello, world", text.Text);
        Assert.AreEqual(PdfTextEncoding.PdfDocEncoding, text.Encoding);
        Assert.IsFalse(text.IsRecovered);
        Assert.IsEmpty(text.Languages);
        Assert.IsNull(text.Language);
        Assert.AreEqual("\u00E9\u00FC\u00A9\u00FF", PdfTextString.Decode([0xE9, 0xFC, 0xA9, 0xFF]).Text);
        Assert.AreEqual("\t\n\r", PdfTextString.Decode([0x09, 0x0A, 0x0D]).Text);
    }

    [TestMethod]
    public void PdfDocEncoding_TableD2_SpecialCodes()
    {
        // 0x18 to 0x1F: breve, caron, circumflex, dot accent, double acute, ogonek, ring, small tilde.
        Assert.AreEqual("\u02D8\u02C7\u02C6\u02D9\u02DD\u02DB\u02DA\u02DC", PdfTextString.Decode([0x18, 0x19, 0x1A, 0x1B, 0x1C, 0x1D, 0x1E, 0x1F]).Text);

        // 0x80 to 0x9E, and 0xA0 the euro sign.
        byte[] high = new byte[31];
        for (int i = 0; i < high.Length; i++)
        {
            high[i] = (byte)(0x80 + i);
        }

        const string Expected =
            "\u2022\u2020\u2021\u2026\u2014\u2013\u0192\u2044\u2039\u203A\u2212\u2030\u201E\u201C\u201D\u2018"
            + "\u2019\u201A\u2122\uFB01\uFB02\u0141\u0152\u0160\u0178\u017D\u0131\u0142\u0153\u0161\u017E";
        Assert.AreEqual(Expected, PdfTextString.Decode(high).Text);
        Assert.AreEqual('\u20AC', PdfTextString.PdfDocCharacter(0xA0));
    }

    [TestMethod]
    public void PdfDocEncoding_UndefinedCodes_AreTheCharacterOfTheSameNumber()
    {
        Assert.AreEqual("\u0000\u0008\u000B\u0017\u007F\u009F\u00AD", PdfTextString.Decode([0x00, 0x08, 0x0B, 0x17, 0x7F, 0x9F, 0xAD]).Text);
        Assert.IsFalse(PdfTextString.Decode([0x00]).IsRecovered);
    }

    [TestMethod]
    public void Utf16BigEndian_WithBom_IsDecoded()
    {
        var text = PdfTextString.Decode([0xFE, 0xFF, 0x00, 0x48, 0x00, 0x69, 0x04, 0x14, 0xD8, 0x3D, 0xDE, 0x00]);

        Assert.AreEqual("Hi\u0414\U0001F600", text.Text);
        Assert.AreEqual(PdfTextEncoding.Utf16BigEndian, text.Encoding);
        Assert.IsFalse(text.IsRecovered);
        Assert.AreEqual(string.Empty, PdfTextString.Decode([0xFE, 0xFF]).Text);
    }

    [TestMethod]
    public void Utf16_OddFinalByte_IsDroppedAndRecovered()
    {
        var text = PdfTextString.Decode([0xFE, 0xFF, 0x00, 0x41, 0x00]);

        Assert.AreEqual("A", text.Text);
        Assert.IsTrue(text.IsRecovered);
    }

    [TestMethod]
    public void Utf16_UnpairedSurrogates_BecomeReplacementCharacters()
    {
        var high = PdfTextString.Decode([0xFE, 0xFF, 0xD8, 0x3D, 0x00, 0x41]);
        var low = PdfTextString.Decode([0xFE, 0xFF, 0xDE, 0x00]);

        Assert.AreEqual("\uFFFDA", high.Text);
        Assert.IsTrue(high.IsRecovered);
        Assert.AreEqual("\uFFFD", low.Text);
        Assert.IsTrue(low.IsRecovered);
    }

    [TestMethod]
    public void Utf16_LanguageEscape_IsRemovedAndExposed()
    {
        // U+001B, "en", U+001B, then "Hi".
        var text = PdfTextString.Decode([0xFE, 0xFF, 0x00, 0x1B, (byte)'e', (byte)'n', 0x00, 0x1B, 0x00, 0x48, 0x00, 0x69]);

        Assert.AreEqual("Hi", text.Text);
        Assert.AreEqual("en", text.Language);
        Assert.HasCount(1, text.Languages);
        Assert.AreEqual(new PdfLanguageMark(0, "en"), text.Languages[0]);
        Assert.IsFalse(text.IsRecovered);
    }

    [TestMethod]
    public void Utf16_LanguageEscapeWithCountry_IsABcp47Tag()
    {
        var text = PdfTextString.Decode([0xFE, 0xFF, 0x00, 0x1B, (byte)'E', (byte)'N', (byte)'u', (byte)'s', 0x00, 0x1B, 0x00, 0x41]);

        Assert.AreEqual("A", text.Text);
        Assert.AreEqual("en-US", text.Language);
    }

    [TestMethod]
    public void Utf16_SeveralLanguageEscapes_KeepTheirPositions()
    {
        // "A", escape ja, "B", escape de-CH, "C".
        byte[] bytes =
        [
            0xFE, 0xFF, 0x00, 0x41,
            0x00, 0x1B, (byte)'j', (byte)'a', 0x00, 0x1B,
            0x00, 0x42,
            0x00, 0x1B, (byte)'d', (byte)'e', (byte)'C', (byte)'H', 0x00, 0x1B,
            0x00, 0x43,
        ];
        var text = PdfTextString.Decode(bytes);

        Assert.AreEqual("ABC", text.Text);
        CollectionAssert.AreEqual(new[] { new PdfLanguageMark(1, "ja"), new PdfLanguageMark(2, "de-CH") }, (System.Collections.ICollection)text.Languages);
        Assert.AreEqual("ja", text.Language);
    }

    [TestMethod]
    public void Utf16_MalformedEscape_IsRemovedAndRecovered()
    {
        // U+001B followed by "A" (not two ASCII letters and a closing U+001B).
        var text = PdfTextString.Decode([0xFE, 0xFF, 0x00, 0x1B, 0x00, 0x41]);
        var unterminated = PdfTextString.Decode([0xFE, 0xFF, 0x00, 0x41, 0x00, 0x1B, (byte)'e', (byte)'n']);

        Assert.AreEqual("A", text.Text);
        Assert.IsTrue(text.IsRecovered);
        Assert.IsEmpty(text.Languages);
        Assert.AreEqual("A\u656E", unterminated.Text);
        Assert.IsTrue(unterminated.IsRecovered);
    }

    [TestMethod]
    public void Utf8_WithBom_IsDecoded()
    {
        var text = PdfTextString.Decode([0xEF, 0xBB, 0xBF, .. "Gr\u00FC\u00DFe \u65E5\u672C"u8]);

        Assert.AreEqual("Gr\u00FC\u00DFe \u65E5\u672C", text.Text);
        Assert.AreEqual(PdfTextEncoding.Utf8, text.Encoding);
        Assert.IsFalse(text.IsRecovered);
    }

    [TestMethod]
    public void Utf8_InvalidSequence_BecomesAReplacementCharacter()
    {
        var text = PdfTextString.Decode([0xEF, 0xBB, 0xBF, 0x41, 0xC3, 0x28]);

        Assert.AreEqual("A\uFFFD(", text.Text);
        Assert.IsTrue(text.IsRecovered);
    }

    [TestMethod]
    public void Utf16LittleEndian_IsReadWithRecovery()
    {
        var text = PdfTextString.Decode([0xFF, 0xFE, 0x48, 0x00, 0x14, 0x04]);

        Assert.AreEqual("H\u0414", text.Text);
        Assert.AreEqual(PdfTextEncoding.Utf16LittleEndian, text.Encoding);
        Assert.IsTrue(text.IsRecovered);
    }

    [TestMethod]
    public void Empty_IsTheEmptyText()
    {
        Assert.AreSame(PdfTextString.Empty, PdfTextString.Decode([]));
        Assert.AreEqual(string.Empty, PdfTextString.Empty.Text);
    }

    [TestMethod]
    public void Decode_WithAnAggregator_ReportsPS3104OncePerDamagedString()
    {
        var aggregator = new ImportDiagnosticAggregator(new DiagnosticsReporter(new CollectingDiagnosticsSink()), "test");

        Assert.AreEqual("Hi", PdfTextString.Decode(PdfString.Create(Utf16("Hi"), isHex: true), aggregator).Text);
        Assert.AreEqual(0, aggregator.GetCount(s_ps3104));
        _ = PdfTextString.Decode([0xFE, 0xFF, 0xD8, 0x00, 0xD8, 0x00, 0x00], aggregator);
        Assert.AreEqual(1, aggregator.GetCount(s_ps3104));
    }

    [TestMethod]
    public void Text_IsNeverLongerThanTheBytes()
    {
        byte[][] inputs = [Utf16("abc"), [0xEF, 0xBB, 0xBF, 0x80, 0x80], [0x80, 0x81], [0xFF, 0xFE, 0x00]];
        foreach (byte[] bytes in inputs)
        {
            Assert.IsLessThanOrEqualTo(bytes.Length, PdfTextString.Decode(bytes).Text.Length);
        }
    }
}
