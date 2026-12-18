// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>
/// Tests of the widths of a CIDFont (T27.09.04, FR-PDF-187, FR-PDF-210): the scaling of advances to thousandths of an em, the choice of
/// <c>/DW</c>, the two compact forms of <c>/W</c>, and the split of a font whose <c>/W</c> would exceed the 8,191 elements of PDF/A-1.
/// </summary>
/// <remarks>
/// The expected entries are worked out by hand from the widths given in each test and from the rules of section 6.9, never from the builder.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class WidthArrayBuilderTests
{
    private const int PdfA1Limit = 8191;

    private static ushort[] Glyphs(params int[] ids)
    {
        return [.. ids.Select(static id => (ushort)id)];
    }

    // The glyph IDs first to last, inclusive.
    private static int[] Run(int first, int last)
    {
        return [.. Enumerable.Range(first, last - first + 1)];
    }

    private static string Text(WidthArray widths)
    {
        using MemoryStream stream = new();
        PdfObjectWriter objects = new(new CountingOutput(stream));
        PdfValueWriter values = objects.BeginObject(1);
        values.BeginDictionary();
        WidthArrayBuilder.Write(values, widths);
        values.EndDictionary();
        objects.EndObject();
        objects.Output.Flush();
        string body = Encoding.Latin1.GetString(stream.ToArray());
        string spaced = DelimiterPattern().Replace(body, " $0 ");
        string flat = string.Join(' ', spaced.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));

        // The entries between the delimiters of the dictionary.
        int start = flat.IndexOf("<< ", StringComparison.Ordinal) + 3;
        return flat[start..flat.LastIndexOf(" >>", StringComparison.Ordinal)];
    }

    [GeneratedRegex("<<|>>|\\[|\\]|/", RegexOptions.CultureInvariant)]
    private static partial Regex DelimiterPattern();

    // ------------------------------------------------------------------ scaling

    [TestMethod]
    [Requirement("FR-PDF-187")]
    [DataRow(500, 1000, 500)]
    [DataRow(0, 1000, 0)]
    [DataRow(1024, 2048, 500)]
    [DataRow(683, 2048, 333)]
    [DataRow(1366, 2048, 667)]
    [DataRow(128, 2048, 63)]
    [DataRow(1, 2, 500)]
    [DataRow(1, 3000, 0)]
    [DataRow(2, 3000, 1)]
    [DataRow(3000, 3000, 1000)]
    public void ScaleToGlyphSpace_RoundsHalvesAwayFromZero(int advance, int unitsPerEm, int expected)
    {
        // 683 * 1000 / 2048 = 333.496; 1366 * 1000 / 2048 = 666.992; 128 * 1000 / 2048 = 62.5 exactly, which rounds up; 1 * 1000 / 3000 = 0.33.
        Assert.AreEqual(expected, WidthArrayBuilder.ScaleToGlyphSpace(advance, unitsPerEm));
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void ScaleToGlyphSpace_RoundsNegativeHalvesAwayFromZero()
    {
        Assert.AreEqual(-63, WidthArrayBuilder.ScaleToGlyphSpace(-128, 2048));
        Assert.AreEqual(-333, WidthArrayBuilder.ScaleToGlyphSpace(-683, 2048));
    }

    // ------------------------------------------------------------------ /DW

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void DefaultWidth_IsTheMostFrequentWidth()
    {
        Assert.AreEqual(600, WidthArrayBuilder.ChooseDefaultWidth([500, 600, 600, 700, 600, 500]));
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void DefaultWidth_OfATie_IsTheSmallestWidth()
    {
        Assert.AreEqual(250, WidthArrayBuilder.ChooseDefaultWidth([700, 250, 250, 700, 1000]));
        Assert.AreEqual(333, WidthArrayBuilder.ChooseDefaultWidth([667, 333]));
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void DefaultWidth_OfNoGlyph_IsTheDefaultOfTheFormat()
    {
        Assert.AreEqual(1000, WidthArrayBuilder.ChooseDefaultWidth([]));
        WidthArray none = WidthArrayBuilder.Build([], []);
        Assert.AreEqual(1000, none.DefaultWidth);
        Assert.IsEmpty(none.Segments);
    }

    // ------------------------------------------------------------------ the compact forms

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void Build_WritesConsecutiveCidsInTheArrayForm_AndOmitsTheGlyphsWithTheDefaultWidth()
    {
        // 250 occurs twice and is the default: the glyphs 10 and 13 are left out and the glyphs 11 and 12 follow each other.
        WidthArray widths = WidthArrayBuilder.Build(Glyphs(10, 11, 12, 13), [250, 500, 600, 250]);

        Assert.AreEqual(250, widths.DefaultWidth);
        Assert.HasCount(1, widths.Segments);
        Assert.AreEqual(WidthSegment.Array(11, [500, 600]), widths.Segments[0]);
        Assert.AreEqual("/ DW 250 / W [ 11 [ 500 600 ] ]", Text(widths));
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void Build_StartsANewArrayWhereTheCidsAreNotConsecutive()
    {
        // 300 is the default (three glyphs); the others are two pairs with a gap between CID 2 and CID 4.
        WidthArray widths = WidthArrayBuilder.Build(Glyphs(1, 2, 4, 5, 50, 51, 52), [400, 450, 500, 550, 300, 300, 300]);

        Assert.AreEqual(300, widths.DefaultWidth);
        CollectionAssert.AreEqual(new[] { WidthSegment.Array(1, [400, 450]), WidthSegment.Array(4, [500, 550]) }, widths.Segments.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void Build_WritesARunOfThreeOrMoreEqualWidthsInTheRangeForm()
    {
        // Six glyphs of width 300 make it the default; CIDs 20 to 24 share the width 700, five times.
        WidthArray widths = WidthArrayBuilder.Build(Glyphs(20, 21, 22, 23, 24, 100, 102, 104, 106, 108, 110), [700, 700, 700, 700, 700, 300, 300, 300, 300, 300, 300]);

        Assert.AreEqual(300, widths.DefaultWidth);
        Assert.HasCount(1, widths.Segments);
        Assert.AreEqual(WidthSegment.Range(20, 24, 700), widths.Segments[0]);
        Assert.AreEqual("/ DW 300 / W [ 20 24 700 ]", Text(widths));
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void Build_KeepsARunOfTwoEqualWidthsInTheArray()
    {
        // A range costs three elements and two widths cost two inside the array.
        WidthArray widths = WidthArrayBuilder.Build(Glyphs(30, 31, 100, 102, 104), [800, 800, 300, 300, 300]);

        Assert.HasCount(1, widths.Segments);
        Assert.AreEqual(WidthSegment.Array(30, [800, 800]), widths.Segments[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void Build_MixesBothFormsInOneGroupOfConsecutiveCids()
    {
        // CIDs 40 to 46: 100, then 700 three times, 900, then 650 and 650; the default 300 occurs six times elsewhere.
        WidthArray widths = WidthArrayBuilder.Build(
            Glyphs(40, 41, 42, 43, 44, 45, 46, 100, 102, 104, 106, 108, 110),
            [100, 700, 700, 700, 900, 650, 650, 300, 300, 300, 300, 300, 300]);

        CollectionAssert.AreEqual(
            new[] { WidthSegment.Array(40, [100]), WidthSegment.Range(41, 43, 700), WidthSegment.Array(44, [900, 650, 650]) },
            widths.Segments.ToArray());
        Assert.AreEqual("/ DW 300 / W [ 40 [ 100 ] 41 43 700 44 [ 900 650 650 ] ]", Text(widths));
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void Build_TakesTheRunOfADefaultWidthOutOfTheRange()
    {
        // 400 is the default: its run of four equal widths is not listed at all, and the neighbours stay separate entries.
        WidthArray widths = WidthArrayBuilder.Build(Glyphs(1, 2, 3, 4, 5, 6), [500, 400, 400, 400, 400, 600]);

        CollectionAssert.AreEqual(new[] { WidthSegment.Array(1, [500]), WidthSegment.Array(6, [600]) }, widths.Segments.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void Build_WritesNoWidthsWhenEveryGlyphHasTheDefaultWidth()
    {
        WidthArray widths = WidthArrayBuilder.Build(Glyphs(3, 9, 12), [600, 600, 600]);

        Assert.IsEmpty(widths.Segments);
        Assert.AreEqual(0, widths.ElementCount);
        Assert.AreEqual("/ DW 600", Text(widths));
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void ElementCount_CountsEveryNumberAndEveryNestedArray()
    {
        // "1 [ 400 450 ]" is 2 + 2 elements, "4 [ 500 ]" is 2 + 1 and "20 24 700" is 3.
        WidthArray widths = WidthArrayBuilder.Build(Glyphs(1, 2, 4, 20, 21, 22, 23, 24, 100, 102, 104, 106, 108, 110, 112), [400, 450, 500, 700, 700, 700, 700, 700, 300, 300, 300, 300, 300, 300, 300]);

        Assert.AreEqual(4 + 3 + 3, widths.ElementCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-187")]
    public void Build_RejectsGlyphsThatAreNotStrictlyAscending_AndSpansOfDifferentLengths()
    {
        Assert.Throws<ArgumentException>(() => WidthArrayBuilder.Build(Glyphs(2, 1), [500, 500]));
        Assert.Throws<ArgumentException>(() => WidthArrayBuilder.Build(Glyphs(2, 2), [500, 500]));
        Assert.Throws<ArgumentException>(() => WidthArrayBuilder.Build(Glyphs(2, 3), [500]));
    }

    // ------------------------------------------------------------------ the PDF/A-1 split

    // Widths that fall in descending order, so the last glyph of a run is the smallest, the default, and is left out: the others are consecutive
    // glyphs with distinct widths, one array of (count - 1) widths, which makes 2 + (count - 1) elements.
    private static (ushort[] Glyphs, int[] Widths) Descending(int count)
    {
        ushort[] glyphs = [.. Enumerable.Range(0, count).Select(static i => (ushort)i)];
        int[] widths = [.. Enumerable.Range(0, count).Select(i => 20000 - i)];
        return (glyphs, widths);
    }

    [TestMethod]
    [Requirement("FR-PDF-210")]
    public void Partition_KeepsAFontThatFitsExactlyInOneRun()
    {
        // 8,190 glyphs: the last one is the default, the other 8,189 form one array: 2 + 8,189 = 8,191 elements, the limit of PDF/A-1.
        (ushort[] glyphs, int[] widths) = Descending(8190);

        Assert.AreEqual(PdfA1Limit, WidthArrayBuilder.Build(glyphs, widths).ElementCount);
        IReadOnlyList<GlyphGroup> groups = WidthArrayBuilder.Partition(glyphs, widths);

        Assert.HasCount(1, groups);
        Assert.AreEqual(new GlyphGroup(0, 8190), groups[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-210")]
    public void Partition_SplitsAFontOneElementOverTheLimit()
    {
        // 8,191 glyphs make 2 + 8,190 = 8,192 elements.
        (ushort[] glyphs, int[] widths) = Descending(8191);

        Assert.AreEqual(PdfA1Limit + 1, WidthArrayBuilder.Build(glyphs, widths).ElementCount);
        IReadOnlyList<GlyphGroup> groups = WidthArrayBuilder.Partition(glyphs, widths);

        Assert.HasCount(2, groups);
        AssertValidSplit(groups, glyphs, widths, PdfA1Limit);
        Assert.AreEqual(8190, groups[0].Length, "the first run is as long as the limit allows");
    }

    [TestMethod]
    [Requirement("FR-PDF-210")]
    public void Partition_CountsIsolatedGlyphsAsThreeElementsEach()
    {
        // Every other glyph, distinct widths: "c [ w ]" is three elements, and the smallest width is the default. n glyphs make 3 * (n - 1) elements,
        // which fits for n = 2,731 (8,190) and not for n = 2,732 (8,193).
        (ushort[] fitting, int[] fittingWidths) = Sparse(2731);
        (ushort[] over, int[] overWidths) = Sparse(2732);

        Assert.AreEqual(8190, WidthArrayBuilder.Build(fitting, fittingWidths).ElementCount);
        Assert.HasCount(1, WidthArrayBuilder.Partition(fitting, fittingWidths));
        Assert.AreEqual(8193, WidthArrayBuilder.Build(over, overWidths).ElementCount);
        IReadOnlyList<GlyphGroup> groups = WidthArrayBuilder.Partition(over, overWidths);

        Assert.HasCount(2, groups);
        AssertValidSplit(groups, over, overWidths, PdfA1Limit);

        static (ushort[] Glyphs, int[] Widths) Sparse(int count)
        {
            ushort[] glyphs = [.. Enumerable.Range(0, count).Select(static i => (ushort)(2 * i))];
            int[] widths = [.. Enumerable.Range(0, count).Select(static i => 20000 - i)];
            return (glyphs, widths);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-210")]
    public void Partition_WithASmallLimit_GivesTheLongestRunsThatFit()
    {
        // Descending widths: a run of k glyphs has 2 + (k - 1) = k + 1 elements, so with the limit 10 each run holds 9 glyphs; 20 glyphs make 9, 9 and 2.
        (ushort[] glyphs, int[] widths) = Descending(20);

        IReadOnlyList<GlyphGroup> groups = WidthArrayBuilder.Partition(glyphs, widths, maxElements: 10);

        CollectionAssert.AreEqual(new[] { new GlyphGroup(0, 9), new GlyphGroup(9, 9), new GlyphGroup(18, 2) }, groups.ToArray());
        AssertValidSplit(groups, glyphs, widths, 10);
    }

    [TestMethod]
    [Requirement("FR-PDF-210")]
    public void Partition_GivesEachRunItsOwnDefaultWidth()
    {
        // 300 is the default of the whole font (ten glyphs); the first run (15 glyphs) keeps it, and the last run holds only distinct widths.
        ushort[] glyphs = [.. Enumerable.Range(0, 20).Select(static i => (ushort)i)];
        int[] widths = [.. Enumerable.Range(0, 20).Select(static i => i < 10 ? 300 : 1000 + (i * 10))];

        IReadOnlyList<GlyphGroup> groups = WidthArrayBuilder.Partition(glyphs, widths, maxElements: 7);

        AssertValidSplit(groups, glyphs, widths, 7);
        Assert.IsGreaterThan(1, groups.Count);
        WidthArray last = WidthArrayBuilder.Build(glyphs.AsSpan(groups[^1].Start, groups[^1].Length), widths.AsSpan(groups[^1].Start, groups[^1].Length));
        Assert.AreNotEqual(300, last.DefaultWidth, "the last run holds none of the glyphs of width 300");
    }

    [TestMethod]
    [Requirement("FR-PDF-210")]
    public void Partition_OfNoGlyph_IsOneEmptyRun()
    {
        IReadOnlyList<GlyphGroup> groups = WidthArrayBuilder.Partition([], []);

        Assert.HasCount(1, groups);
        Assert.AreEqual(new GlyphGroup(0, 0), groups[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-210")]
    public void Partition_RejectsALimitBelowThreeElements()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WidthArrayBuilder.Partition(Glyphs(1), [500], maxElements: 2));
    }

    // The runs are in order, cover every glyph exactly once, are not empty, and each one's own /W stays within the limit.
    private static void AssertValidSplit(IReadOnlyList<GlyphGroup> groups, ushort[] glyphs, int[] widths, int limit)
    {
        int covered = 0;
        foreach (GlyphGroup group in groups)
        {
            Assert.AreEqual(covered, group.Start, "the runs are contiguous and disjoint");
            Assert.IsGreaterThan(0, group.Length);
            WidthArray array = WidthArrayBuilder.Build(glyphs.AsSpan(group.Start, group.Length), widths.AsSpan(group.Start, group.Length));
            Assert.IsLessThanOrEqualTo(limit, array.ElementCount);
            covered += group.Length;
        }

        Assert.AreEqual(glyphs.Length, covered, "every glyph is in a run");
    }
}
