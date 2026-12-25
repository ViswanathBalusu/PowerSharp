// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Export.Pdf.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>T27.11.01: the ToUnicode CMaps.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ToUnicodeBuilderTests
{
    [TestMethod]
    [Requirement("FR-PDF-189")]
    public void Write_IsTheCMapOfTheStandard()
    {
        string cmap = Encoding.ASCII.GetString(ToUnicodeBuilder.Write(new SortedDictionary<ushort, string>
        {
            [1] = "A",
            [2] = "B",
            [3] = "C",
            [7] = "ffi",
            [9] = "\U0001F600",
            [10] = "\U0001F601",
        }).Span);
        Assert.AreEqual(
            """
            /CIDInit /ProcSet findresource begin
            12 dict begin
            begincmap
            /CIDSystemInfo <</Registry(Adobe)/Ordering(UCS)/Supplement 0>> def
            /CMapName /Adobe-Identity-UCS def
            /CMapType 2 def
            1 begincodespacerange
            <0000> <FFFF>
            endcodespacerange
            2 beginbfrange
            <0001> <0003> <0041>
            <0009> <000A> <D83DDE00>
            endbfrange
            1 beginbfchar
            <0007> <006600660069>
            endbfchar
            endcmap
            CMapName currentdict /CMap defineresource pop
            end
            end

            """.ReplaceLineEndings("\n"),
            cmap);
    }

    [TestMethod]
    [Requirement("FR-PDF-189")]
    public void Write_SplitsBlocksAndRanges()
    {
        // Every other code: 250 single entries make blocks of 100, 100 and 50.
        var single = new SortedDictionary<ushort, string>(Enumerable.Range(0, 250).ToDictionary(static i => (ushort)(i * 2), static i => ((char)(0x4E00 + i)).ToString()));
        string cmap = Encoding.ASCII.GetString(ToUnicodeBuilder.Write(single).Span);
        Assert.AreEqual(2, cmap.Split("100 beginbfchar").Length - 1);
        Assert.AreEqual(1, cmap.Split("50 beginbfchar").Length - 1);
        CollectionAssert.AreEquivalent(single.ToDictionary(static e => (int)e.Key, static e => e.Value), PdfTextExtractor.ReadMap(Encoding.ASCII.GetBytes(cmap)));

        // A range ends where the high byte of the code or of the value changes (ISO 32000-2 section 9.10.3): at code 0x100 and at the value U+4F00.
        var range = new SortedDictionary<ushort, string>(Enumerable.Range(0xF0, 300).ToDictionary(static i => (ushort)i, static i => ((char)(0x4E80 + i)).ToString()));
        string ranges = Encoding.ASCII.GetString(ToUnicodeBuilder.Write(range).Span);
        CollectionAssert.AreEquivalent(range.ToDictionary(static e => (int)e.Key, static e => e.Value), PdfTextExtractor.ReadMap(Encoding.ASCII.GetBytes(ranges)));
        Assert.Contains("<00F0> <00FF> <4F70>", ranges);
        Assert.Contains("<0100> <017F> <4F80>", ranges);
        Assert.Contains("<0180> <01FF> <5000>", ranges);
    }

    [TestMethod]
    public void Ligature_MapsToItsCharacters()
    {
        // Glyph 3 stands for "ffi", which needs no span.
        GlyphRun run = TextFiles.Run([1, 3, 2], "AffiB", clusters: [new(0, 1), new(1, 3), new(4, 1)]);
        byte[] file = TextFiles.Write(TextFiles.Page(run));
        Assert.DoesNotContain("ActualText", TextFiles.Content(file));
        PageText page = TextFiles.Extract(file);
        Assert.AreEqual("AffiB", page.Text.Trim());
        Assert.AreEqual("A|ffi|B", string.Join('|', page.Codes.Select(static code => code.Text)));
    }

    [TestMethod]
    public void SupplementaryCharacters_AreSurrogatePairs()
    {
        GlyphRun run = TextFiles.Run([1, 2], "\U0001F600\U0001F680", clusters: [new(0, 2), new(2, 2)]);
        Assert.AreEqual("\U0001F600\U0001F680", TextFiles.Extract(TextFiles.Write(TextFiles.Page(run))).Text.Trim());
    }

    [TestMethod]
    public void MultiGlyphCluster_GivesWayToAGlyphWithItsOwnText()
    {
        // First two glyphs share the cluster "X"; later glyph 1 alone is A. Glyph 1 must map to A, and X comes from the span.
        GlyphRun run = TextFiles.Run([1, 2, 1], "XA", clusters: [new(0, 1), new(0, 1), new(1, 1)]);
        PageText page = TextFiles.Extract(TextFiles.Write(TextFiles.Page(run)));
        Assert.AreEqual("XA", page.Text.Replace("\n", string.Empty, StringComparison.Ordinal));
        Assert.AreEqual("A", page.Codes[^1].Text);
    }
}
