// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>The encodings of ISO 32000-2 Annex D and the meaning of glyph names (T31.11.02).</summary>
[TestClass]
[Requirement("FR-IMP-184")]
[Requirement("FR-IMP-185")]
public sealed class EncodingTests
{
    [TestMethod]
    [DataRow("StandardEncoding", 0, 149)]
    [DataRow("MacRomanEncoding", 1, 208)]
    [DataRow("WinAnsiEncoding", 2, 218)]
    [DataRow("PDFDocEncoding", 3, 229)]
    public void LatinEncodings_HaveTheEntriesOfTheAnnex(string name, int column, int count)
    {
        SimpleEncoding encoding = Encodings.Find(new PdfName(System.Text.Encoding.ASCII.GetBytes(name)))!;
        string?[] expected = new string?[256];
        int entries = 0;
        foreach (string[] fields in ReadTable("Latin"))
        {
            foreach (string code in fields[column + 1].Split(',').Where(c => c != "-"))
            {
                expected[System.Convert.ToInt32(code, 8)] = fields[0];
                entries++;
            }
        }

        // Note 3 of the table: the unused codes of WinAnsiEncoding above octal 40 are bullets.
        if (name == "WinAnsiEncoding")
        {
            for (int code = 33; code < 256; code++)
            {
                expected[code] ??= "bullet";
            }
        }

        Assert.AreEqual(count, entries);
        for (int code = 0; code < 256; code++)
        {
            Assert.AreEqual(expected[code], encoding[code], code.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [DataRow("MacExpert", 165)]
    [DataRow("Symbol", 189)]
    [DataRow("ZapfDingbats", 188)]
    public void OtherEncodings_HaveTheEntriesOfTheAnnex(string name, int count)
    {
        SimpleEncoding encoding = name == "MacExpert" ? Encodings.MacExpert : name == "Symbol" ? Encodings.Symbol : Encodings.ZapfDingbats;
        string?[] expected = new string?[256];
        int entries = 0;
        foreach (string[] fields in ReadTable(name))
        {
            foreach (string code in fields[1].Split(','))
            {
                expected[System.Convert.ToInt32(code, 8)] = fields[0];
                entries++;
            }
        }

        CollectionAssert.AreEqual(expected, encoding.Names.ToArray());
        Assert.IsGreaterThanOrEqualTo(count, entries);
    }

    // A sample of the annex, typed here: code, and the names in the four Latin encodings.
    [TestMethod]
    [DataRow(0x41, "A", "A", "A", "A")]
    [DataRow(0x27, "quoteright", "quotesingle", "quotesingle", "quotesingle")]
    [DataRow(0x60, "quoteleft", "grave", "grave", "grave")]
    [DataRow(0x80, null, "Adieresis", "Euro", "bullet")]
    [DataRow(0xA0, null, "dagger", "space", "Euro")]
    [DataRow(0xAD, "guilsinglright", null, "hyphen", null)]
    [DataRow(0xE1, "AE", "periodcentered", "aacute", "aacute")]
    [DataRow(0xFB, "germandbls", "ring", "ucircumflex", "ucircumflex")]
    [DataRow(0x81, null, "Aring", "bullet", "dagger")]
    public void Samples(int code, string? standard, string? mac, string? win, string? pdf)
    {
        Assert.AreEqual(standard, Encodings.Standard[code]);
        Assert.AreEqual(mac, Encodings.MacRoman[code]);
        Assert.AreEqual(win, Encodings.WinAnsi[code]);
        Assert.AreEqual(pdf, Encodings.PdfDoc[code]);
    }

    [TestMethod]
    public void PdfDocEncoding_HasTheCharactersOfTextStrings()
    {
        for (int code = 0x18; code < 256; code++)
        {
            if (Encodings.PdfDoc[code] is { } name)
            {
                Assert.AreEqual(PdfTextString.PdfDocCharacter((byte)code).ToString(), GlyphNames.ToUnicode(name), name);
            }
        }
    }

    [TestMethod]
    public void Differences_NumberTheNames()
    {
        var context = new PdfOpenContext();
        using var document = PdfTestDocument.Open("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [] /Count 0 >>", "200");
        PdfArray array = context.Parse("[ /zero 65 /alpha /beta (skipped) /gamma 3 0 R /delta 255 /last /beyond -1 /before /first 1e9 /far ]").AsArray()!;

        SimpleEncoding encoding = Encodings.WinAnsi.Apply(array, document.Store);

        Assert.AreEqual("first", encoding[0]);
        Assert.AreEqual("alpha", encoding[65]);
        Assert.AreEqual("beta", encoding[66]);
        Assert.AreEqual("gamma", encoding[67]);
        Assert.AreEqual("D", encoding[68]);
        Assert.AreEqual("delta", encoding[200]);
        Assert.AreEqual("last", encoding[255]);
        Assert.IsTrue(encoding.IsDifference(66));
        Assert.IsFalse(encoding.IsDifference(68));
        Assert.AreEqual("A", Encodings.WinAnsi[65]);
    }

    // The examples of the Adobe Glyph List Specification and further cases of its rules.
    [TestMethod]
    [DataRow("Lcommaaccent_uni20AC0308_u1040C.alternate", "\u013B\u20AC\u0308\U0001040C")]
    [DataRow("A", "A")]
    [DataRow("f_f_i", "ffi")]
    [DataRow("ffi", "\uFB03")]
    [DataRow("a.sc", "a")]
    [DataRow("uni0041", "A")]
    [DataRow("uni00410042", "AB")]
    [DataRow("u0041", "A")]
    [DataRow("u1F600", "\U0001F600")]
    [DataRow("u10FFFF", "\U0010FFFF")]
    [DataRow("dalethatafpatah", "\u05D3\u05B2")]
    [DataRow("foo_A", "A")]
    [DataRow("uni004", null)]
    [DataRow("uni00e9", null)]
    [DataRow("uniD800", null)]
    [DataRow("uD800", null)]
    [DataRow("u110000", null)]
    [DataRow("u041", null)]
    [DataRow("foo", null)]
    [DataRow(".notdef", null)]
    [DataRow("", null)]
    [DataRow(null, null)]
    [DataRow("a1", null)]
    public void GlyphNames_FollowTheSpecification(string? name, string? text)
    {
        Assert.AreEqual(text, GlyphNames.ToUnicode(name));
    }

    [TestMethod]
    public void GlyphNames_OfZapfDingbats_HaveTheirOwnList()
    {
        Assert.AreEqual("\u2701", GlyphNames.ToUnicode("a1", isZapfDingbats: true));
        Assert.AreEqual(" ", GlyphNames.ToUnicode("space", isZapfDingbats: true));
    }

    private static string[][] ReadTable(string section)
    {
        string path = FontTestDocument.RepositoryPath("eng", "adobe", "encodings.txt");
        return
        [
            .. File.ReadLines(path)
                .SkipWhile(l => l != $"[{section}]")
                .Skip(1)
                .TakeWhile(l => l.Length == 0 || l[0] != '[')
                .Where(l => l.Length > 0 && l[0] != '#')
                .Select(l => l.Split(' ')),
        ];
    }
}
