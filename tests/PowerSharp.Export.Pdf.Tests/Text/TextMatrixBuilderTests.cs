// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using System;
using System.Linq;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>T27.10.02: the text matrices of vertical and oblique runs and of glyphs off the baseline.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextMatrixBuilderTests
{
    [TestMethod]
    [Requirement("FR-PDF-194")]
    public void VerticalRun_HasOneMatrixForEachGlyph()
    {
        GlyphRun run = TextFiles.Run([1, 2, 3], "ABC", [10f, 10f, 10f], orientation: GlyphOrientation.Vertical, forms: [VerticalGlyphForm.Upright, VerticalGlyphForm.Rotated90, VerticalGlyphForm.Upright]);
        byte[] file = TextFiles.Write(TextFiles.Page(run));
        string[] lines = TextFiles.Content(file).Split('\n');
        string[] matrices = [.. lines.Where(static line => line.EndsWith(" Tm", StringComparison.Ordinal))];

        // A turned glyph has its baseline down the page (0 1) and its up direction to the right (1 0 in text space, y up).
        Assert.HasCount(3, matrices);
        Assert.StartsWith("1 0 0 -1 ", matrices[0]);
        Assert.StartsWith("0 1 1 0 ", matrices[1]);
        Assert.StartsWith("1 0 0 -1 ", matrices[2]);
        PageText page = TextFiles.Extract(file);
        Assert.AreEqual("1|2|3", string.Join('|', page.Codes.Select(static code => code.Code)));
        Assert.AreEqual(20, page.Codes[0].Y - page.Codes[2].Y, 1e-3);
        Assert.AreEqual("ABC", page.Text.Trim());
    }

    [TestMethod]
    [Requirement("FR-PDF-199")]
    public void ObliqueRun_IsSkewed()
    {
        float angle = 12f * MathF.PI / 180f;
        string content = TextFiles.Content(TextFiles.Write(TextFiles.Page(TextFiles.Run([1, 2], "AB", style: new SyntheticStyle(0f, angle)))));

        // tan 12 degrees = 0.21256
        Assert.MatchesRegex("(?m)^1 0 0\\.2125?6?\\d* -1 50 100 Tm$", content);
    }

    [TestMethod]
    [Requirement("FR-PDF-204")]
    public void GlyphOffTheBaseline_StartsANewMatrix()
    {
        GlyphRun run = TextFiles.Run([1, 2, 3], "ABC", offsets: [default, new PointF(1f, -3f), default]);
        string content = TextFiles.Content(TextFiles.Write(TextFiles.Page(run)));
        Assert.Contains("50 100 Tm\n[<0001>] TJ\n1 0 0 -1 57 97 Tm\n[<0002>] TJ\n1 0 0 -1 62 100 Tm\n[<0003>] TJ\nET", content);
    }
}
