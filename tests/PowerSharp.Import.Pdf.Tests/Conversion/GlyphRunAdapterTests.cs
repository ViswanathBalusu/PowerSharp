// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Tests.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="GlyphRunAdapter"/> (T31.15.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-IMP-006")]
public sealed partial class GlyphRunAdapterTests
{
    private const string Type3 =
        "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1000 1000] /FontMatrix [.001 0 0 .001 0 0] /FirstChar 65 /LastChar 65 /Widths [1000] /Encoding << /Differences [65 /a] >> /CharProcs << /a 6 0 R >> >>";

    private static ListRun Text(string content, string resources = "", params (string, byte[]?)[] objects)
    {
        return new ListRun(TextRun.Open(content, resources, null, objects));
    }

    private static GlyphRun Run(ListRun run)
    {
        return (GlyphRun)run.List.Resources.GlyphRuns.AsSpan()[0];
    }

    [TestMethod]
    [DataRow(0, "DrawGlyphRun run1 fill")]
    [DataRow(1, "DrawGlyphRun run1 stroke")]
    [DataRow(2, "DrawGlyphRun run1 fill|DrawGlyphRun run1 stroke")]
    [DataRow(3, "")]
    [DataRow(4, "DrawGlyphRun run1 fill")]
    [DataRow(5, "DrawGlyphRun run1 stroke")]
    [DataRow(6, "DrawGlyphRun run1 fill|DrawGlyphRun run1 stroke")]
    [DataRow(7, "")]
    public void EachMode_DrawsItsParts(int mode, string expected)
    {
        using ListRun run = Text($"BT /F 10 Tf {mode} Tr (AB) Tj ET");
        Assert.AreEqual(expected, string.Join('|', Draws().Matches(run.Text()).Select(static match => match.Value)));
    }

    [TestMethod]
    public void ARun_HasThePlacesAndTheTextOfTheGlyphs()
    {
        using ListRun run = Text("BT /F 10 Tf 1 Tc 20 30 Td (ABC) Tj ET");
        GlyphRun glyphs = Run(run);
        Assert.AreEqual("ABC", glyphs.SourceText);
        Assert.AreEqual((20f, 70f, 10f), (glyphs.Origin.X, glyphs.Origin.Y, glyphs.EmSize));
        Assert.AreEqual("6 7 8", string.Join(' ', glyphs.Positions.Advances.ToArray()));
        Assert.AreEqual("0+1 1+1 2+1", string.Join(' ', glyphs.Clusters.ToArray().Select(static cluster => $"{cluster.Start}+{cluster.Length}")));
        Assert.IsFalse(run.Text().Contains("PushTransform", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("0 1 -1 0 50 20 Tm", "[0 -1 1 0 0 0]")]
    [DataRow("1 0 0 -1 50 20 Tm", "[1 0 0 -1 0 0]")]
    [DataRow("1 0 .5 1 50 20 Tm", "[1 0 -0.5 1 0 0]")]
    public void TextThatIsNotUpright_HasATransform(string matrix, string expected)
    {
        using ListRun run = Text($"BT /F 10 Tf {matrix} (AB) Tj ET");
        StringAssert.Contains(run.Text(), "PushTransform " + expected, StringComparison.Ordinal);
        Assert.AreEqual(10f, Run(run).EmSize);
        Assert.AreEqual("5 6", string.Join(' ', Run(run).Positions.Advances.ToArray()));
    }

    [TestMethod]
    public void WideText_KeepsItsWidth()
    {
        using ListRun run = Text("BT /F 10 Tf 200 Tz (AB) Tj ET");
        StringAssert.Contains(run.Text(), "PushTransform [2 0 0 1 0 0]", StringComparison.Ordinal);
        Assert.AreEqual("5 6", string.Join(' ', Run(run).Positions.Advances.ToArray()));
    }

    [TestMethod]
    public void Type3Glyphs_AreSubListsThatAreShared()
    {
        using ListRun run = Text(
            "1 0 0 rg BT /T 20 Tf 10 10 Td (AA) Tj ET BT 0 1 -1 0 160 10 Tm /T 20 Tf (A) Tj ET BT /T 20 Tf 3 Tr 180 80 Td (A) Tj ET", "",
            ("null", null), ("<< >>", "1000 0 0 0 1000 1000 d1 0 0 1000 500 re f"u8.ToArray()), ("null", null), (Type3, null));
        Assert.AreEqual("FF0000 FFFFFF FF0000 FFFFFF FF0000 FFFFFF", run.Pixels((15, 15), (15, 25), (45, 15), (55, 15), (155, 15), (145, 15)));
        Assert.AreEqual(3, run.List.CommandCount);
        Assert.AreEqual(1, run.List.Resources.SubLists.Count);
    }

    [GeneratedRegex("DrawGlyphRun run1 (fill|stroke)", RegexOptions.CultureInvariant)]
    private static partial Regex Draws();
}
