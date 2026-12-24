// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Text;

/// <summary>The runs of a line in the order in which it is read (spec 29 TR-SVG-010).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SVG-010")]
public sealed class SvgTextOrderTests
{
    // The clusters of a right-to-left run of two glyphs: the glyph on the left is that of the second character.
    private static readonly GlyphCluster[] s_reversed = [new(1, 1), new(0, 1)];

    [TestMethod]
    [DataRow(new[] { 0, 0, 0 }, new[] { 0, 1, 2 })]
    [DataRow(new[] { 1, 1, 1 }, new[] { 2, 1, 0 })]
    [DataRow(new[] { 0, 1, 1, 0 }, new[] { 0, 2, 1, 3 })]
    [DataRow(new[] { 0, 1, 2, 1, 0 }, new[] { 0, 3, 2, 1, 4 })]
    [DataRow(new[] { 1, 2, 2, 1 }, new[] { 3, 1, 2, 0 })]
    [DataRow(new[] { 2, 3, 3, 2, 1 }, new[] { 4, 0, 2, 1, 3 })]
    [DataRow(new[] { 0, 1, 0, 1, 0 }, new[] { 0, 1, 2, 3, 4 })]
    public void TheLevels_GiveTheOrderOfTheText(int[] levels, int[] expected)
    {
        CollectionAssert.AreEqual(expected, SvgTextOrder.Order(levels));
    }

    [TestMethod]
    public void EveryLine_ComesBackFromTheReorderingForDisplay()
    {
        var random = new Random(4711);
        for (int i = 0; i < 2000; i++)
        {
            int[] logical = [.. Enumerable.Range(0, 1 + random.Next(12)).Select(_ => random.Next(5))];
            int[] visual = Display(logical);

            int[] order = SvgTextOrder.Order([.. visual.Select(run => logical[run])]);

            CollectionAssert.AreEqual(Enumerable.Range(0, logical.Length).ToArray(), order.Select(place => visual[place]).ToArray(), string.Join(' ', logical));
        }
    }

    [TestMethod]
    public void RunsOfOneColor_AreWrittenInReadingOrder_WhereTheyStood()
    {
        XElement[] texts = Texts(SvgTextScene.Emit(Line(gap: 0f)));

        Assert.AreEqual("AB C BA", string.Join(' ', texts.Select(static t => t.Value)));
        Assert.AreEqual("130 120 100", string.Join(' ', texts.Select(FirstX)));
    }

    [TestMethod]
    public void InkThatLiesOnOtherInkOfAnotherColor_StaysInDrawingOrder_WithTheTextOverIt()
    {
        // The runs overlap by more than rounding and have two colors, so the one on the right has to stay on top.
        int run = 0;
        string svg = SvgTextScene.Emit(
            Line(gap: -0.3f),
            draw: (DisplayListBuilder builder, GlyphRunId id, PaintId black) =>
                builder.DrawGlyphRun(id, run++ == 1 ? builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))) : black));

        XElement[] texts = Texts(svg);
        Assert.AreEqual("AB C BA", string.Join(' ', texts.Select(static t => t.Value)));
        Assert.IsTrue(texts.All(static t => (string?)t.Attribute("fill-opacity") == "0"), "The text is not seen; the outlines under it are.");
        Assert.IsLessThan(svg.IndexOf("<text", StringComparison.Ordinal), svg.IndexOf("#ff0000", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheNextLine_IsALineOfItsOwn()
    {
        GlyphRun[] first = Line(gap: 0f);
        GlyphRun[] second = [.. first.Select(static run => At(run, run.Origin.X, 90f))];

        XElement[] texts = Texts(SvgTextScene.Emit([.. first, .. second]));

        Assert.AreEqual("AB C BA AB C BA", string.Join(' ', texts.Select(static t => t.Value)));
    }

    // "AB" "C" "BA" of a right-to-left line, with a run of level 2 in the middle: from left to right the last run comes first.
    private static GlyphRun[] Line(float gap)
    {
        PowerSharp.Text.Fonts.FontFace face = SvgTextScene.Face();
        return
        [
            At(SvgTextScene.Run(face, "BA", [1, 2], s_reversed, bidiLevel: 1), 100f, 50f),
            At(SvgTextScene.Run(face, "C", [3], bidiLevel: 2), 120f + gap, 50f),
            At(SvgTextScene.Run(face, "AB", [2, 1], s_reversed, bidiLevel: 1), 130f + (2f * gap), 50f),
        ];
    }

    private static GlyphRun At(GlyphRun run, float x, float y)
    {
        return GlyphRun.Create(
            run.Face, run.EmSize, run.GlyphIds.ToArray(), run.Positions, new PointF(x, y), run.Orientation, run.BidiLevel, run.Language, run.SourceText, run.Clusters.ToArray(), new VerticalGlyphForm[run.GlyphCount], run.SyntheticStyle);
    }

    private static string FirstX(XElement text)
    {
        // The position of the leftmost glyph, wherever the element says it.
        string x = text.DescendantsAndSelf().Attributes("x").First().Value;
        return Regex.Split(x, "[ ,]").Select(static v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).Min().ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static XElement[] Texts(string svg)
    {
        return [.. XDocument.Parse("<r xmlns:xlink=\"x\">" + svg + "</r>").Descendants().Where(static e => e.Name.LocalName == "text")];
    }

    // Rule L2 of Unicode Standard Annex #9.
    private static int[] Display(int[] levels)
    {
        int[] order = [.. Enumerable.Range(0, levels.Length)];
        for (int level = levels.Max(); level >= 1; level--)
        {
            for (int start = 0; start < order.Length; start++)
            {
                int end = start;
                while (end < order.Length && levels[order[end]] >= level)
                {
                    end++;
                }

                Array.Reverse(order, start, end - start);
                start = end;
            }
        }

        return order;
    }
}
