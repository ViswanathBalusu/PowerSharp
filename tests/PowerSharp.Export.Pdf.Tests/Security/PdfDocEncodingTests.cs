// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Security;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Security;

/// <summary>
/// Tests of PDFDocEncoding (ISO 32000-2 Annex D.3, table D.2) as the revision 2 to 4 passwords use it (T27.18.01, FR-PDF-365). The
/// expectations are the table itself: the code of each character in the two special ranges, the identity of the printable ASCII and
/// Latin-1 ranges, and the codes the table leaves undefined.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PdfDocEncodingTests
{
    // Table D.2, the codes 0x18 to 0x1F and 0x80 to 0xA0, in code order.
    private static readonly (byte Code, char Character)[] s_specialRanges =
    [
        (0x18, '\u02D8'), (0x19, '\u02C7'), (0x1A, '\u02C6'), (0x1B, '\u02D9'), (0x1C, '\u02DD'), (0x1D, '\u02DB'), (0x1E, '\u02DA'), (0x1F, '\u02DC'),
        (0x80, '\u2022'), (0x81, '\u2020'), (0x82, '\u2021'), (0x83, '\u2026'), (0x84, '\u2014'), (0x85, '\u2013'), (0x86, '\u0192'), (0x87, '\u2044'),
        (0x88, '\u2039'), (0x89, '\u203A'), (0x8A, '\u2212'), (0x8B, '\u2030'), (0x8C, '\u201E'), (0x8D, '\u201C'), (0x8E, '\u201D'), (0x8F, '\u2018'),
        (0x90, '\u2019'), (0x91, '\u201A'), (0x92, '\u2122'), (0x93, '\uFB01'), (0x94, '\uFB02'), (0x95, '\u0141'), (0x96, '\u0152'), (0x97, '\u0160'),
        (0x98, '\u0178'), (0x99, '\u017D'), (0x9A, '\u0131'), (0x9B, '\u0142'), (0x9C, '\u0153'), (0x9D, '\u0161'), (0x9E, '\u017E'),
        (0xA0, '\u20AC'),
    ];

    [TestMethod]
    public void The_special_ranges_map_to_their_codes()
    {
        foreach ((byte code, char character) in s_specialRanges)
        {
            Assert.IsTrue(PdfDocEncoding.TryGetCode(character, out byte actual), "U+" + ((int)character).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(code, actual);
        }
    }

    [TestMethod]
    public void Printable_ascii_and_latin_1_map_to_themselves_except_the_soft_hyphen_and_the_no_break_space()
    {
        for (int value = 0x20; value <= 0x7E; value++)
        {
            Assert.IsTrue(PdfDocEncoding.TryGetCode((char)value, out byte code));
            Assert.AreEqual((byte)value, code);
        }

        for (int value = 0xA1; value <= 0xFF; value++)
        {
            bool found = PdfDocEncoding.TryGetCode((char)value, out byte code);
            Assert.AreEqual(value != 0xAD, found, "U+00" + value.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
            if (found)
            {
                Assert.AreEqual((byte)value, code);
            }
        }

        Assert.IsFalse(PdfDocEncoding.TryGetCode('\u00A0', out _));
    }

    [TestMethod]
    public void Tab_line_feed_and_carriage_return_map_to_themselves()
    {
        foreach (char character in "\t\n\r")
        {
            Assert.IsTrue(PdfDocEncoding.TryGetCode(character, out byte code));
            Assert.AreEqual((byte)character, code);
        }
    }

    [TestMethod]
    public void Undefined_codes_and_characters_outside_the_table_have_no_byte()
    {
        // Controls without a code, DEL, and the characters of the tables that are not in PDFDocEncoding.
        string[] samples = ["\0", "\u0001", "\b", "\u000B", "\u000C", "\u000E", "\u0017", "\u007F", "\u0080", "\u009F", "\u00AD", "\u00A0", "\u0100", "\u2028", "\u3042", "\u65E5", "\uD83D", "\uDE00", "\uFFFD"];

        foreach (string sample in samples)
        {
            Assert.IsFalse(PdfDocEncoding.TryGetCode(sample[0], out byte code), "U+" + ((int)sample[0]).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(0, code);
        }
    }

    [TestMethod]
    public void TryEncode_writes_one_byte_per_character_and_reports_failure_with_minus_one()
    {
        byte[] destination = new byte[8];

        Assert.AreEqual(5, PdfDocEncoding.TryEncode("caf\u00E9\u20AC", destination));
        Assert.AreEqual("636166E9A0", Convert.ToHexString(destination.AsSpan(0, 5)));
        Assert.AreEqual(0, PdfDocEncoding.TryEncode(string.Empty, destination));
        Assert.AreEqual(-1, PdfDocEncoding.TryEncode("ab\u65E5", destination));
        Assert.AreEqual(-1, PdfDocEncoding.TryEncode("\U0001F600", destination));
        Assert.ThrowsExactly<ArgumentException>(() => PdfDocEncoding.TryEncode("abcdefghi", destination));
    }
}
