// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>T27.11.02 and T27.11.03: ActualText spans and glyphs without a text.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ActualTextPlannerTests
{
    [TestMethod]
    [Requirement("FR-PDF-190")]
    public void GlyphWithTwoTexts_GetsASpanForTheSecond()
    {
        // Glyph 1 is A first and the Greek Alpha later, as fonts share such glyphs.
        GlyphRun run = TextFiles.Run([1, 2, 1], "AB\u0391");
        byte[] file = TextFiles.Write(TextFiles.Page(run));
        string content = TextFiles.Content(file);
        Assert.Contains("[<00010002>] TJ\nET\n/Span <</ActualText(\\376\\377\\003\\221)>> BDC\nBT\n", Escape(content));
        Assert.AreEqual("AB\u0391", Text(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-190")]
    public void CapitalOfALowerCaseLetter_LeavesTheCapitalInTheCMap()
    {
        // Synthesized small capitals: glyph 1 is A and stands for a first, then for itself. A reader that ignores ActualText must still find A for A.
        GlyphRun run = TextFiles.Run([1, 1], "aA");
        PageText page = TextFiles.Extract(TextFiles.Write(TextFiles.Page(run)));

        Assert.AreEqual("aA", page.Text.Replace("\n", string.Empty, StringComparison.Ordinal));
        Assert.AreEqual("A|A", string.Join('|', page.Codes.Select(static code => code.Text)));
    }

    [TestMethod]
    [Requirement("FR-PDF-190")]
    public void SmallCapitalsAlone_GiveTheirLettersInTheCMapToo()
    {
        PageText page = TextFiles.Extract(TextFiles.Write(TextFiles.Page(TextFiles.Run([1, 2], "ab"))));

        Assert.AreEqual("ab", page.Text.Trim());
        Assert.AreEqual("a|b", string.Join('|', page.Codes.Select(static code => code.Text)));
    }

    [TestMethod]
    [Requirement("FR-PDF-193")]
    public void RightToLeftRun_HasItsTextInLogicalOrder()
    {
        // Glyphs in visual order: the last character is leftmost.
        GlyphRun run = TextFiles.Run([3, 2, 1], "\u05D0\u05D1\u05D2", bidiLevel: 1);
        byte[] file = TextFiles.Write(TextFiles.Page(run));
        Assert.AreEqual("\u05D0\u05D1\u05D2", Text(file));
        Assert.AreEqual("\u05D2|\u05D1|\u05D0", string.Join('|', TextFiles.Extract(file).Codes.Select(static code => code.Text)));
    }

    [TestMethod]
    public void Span_EnclosesWholeTextObjectsInsideAStructureTag()
    {
        GlyphRun run = TextFiles.Run([1, 2], "X", clusters: [new(0, 1), new(0, 1)]);
        string content = TextFiles.Content(TextFiles.Write(TextFiles.Page(run)));
        int open = content.IndexOf("BDC", StringComparison.Ordinal);
        int begin = content.IndexOf("BT\n", StringComparison.Ordinal);
        int end = content.IndexOf("ET\nEMC", StringComparison.Ordinal);
        Assert.IsTrue(open >= 0 && open < begin && begin < end, content);
    }

    [TestMethod]
    [Requirement("FR-PDF-191")]
    public void GlyphWithoutText_HasAMapping()
    {
        // The second glyph has no text of its own; the font knows it as B. Glyph 7 has no character, so it is U+FFFD.
        GlyphRun run = TextFiles.Run([1, 2, 7], "A", clusters: [new(0, 1), new(1, 0), new(1, 0)]);
        byte[] file = TextFiles.Write(TextFiles.Page(run), identification: new XmpIdentification { PdfAPart = 2, PdfAConformance = "U" });
        PageText page = TextFiles.Extract(file);
        Assert.AreEqual("A|B|\uFFFD", string.Join('|', page.Codes.Select(static code => code.Text)));
        Assert.AreEqual("A", page.Text.Trim());
    }

    [TestMethod]
    [Requirement("FR-PDF-191")]
    public void LevelU_GivesEveryGlyphOfAClusterAText()
    {
        GlyphRun run = TextFiles.Run([1, 7], "X", clusters: [new(0, 1), new(0, 1)]);
        PageText page = TextFiles.Extract(TextFiles.Write(TextFiles.Page(run), identification: new XmpIdentification { PdfAPart = 2, PdfAConformance = "U" }));
        Assert.IsTrue(page.Codes.All(static code => code.Text.Length > 0));
        Assert.AreEqual("X", page.Text.Trim());
    }

    private static string Text(byte[] file)
    {
        return TextFiles.Extract(file).Text.Replace("\n", string.Empty, StringComparison.Ordinal);
    }

    // The string in octal, whichever of the two forms of a string the writer chose.
    private static string Escape(string content)
    {
        return content.Replace("<FEFF0391>", "(\\376\\377\\003\\221)", StringComparison.OrdinalIgnoreCase);
    }
}
