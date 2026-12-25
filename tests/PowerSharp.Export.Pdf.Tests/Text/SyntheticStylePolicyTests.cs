// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>T27.10.06: how synthetic styles are drawn, and that the text extracts in each mode.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SyntheticStylePolicyTests
{
    [TestMethod]
    [Requirement("FR-PDF-205")]
    public void Choose_FollowsTheOptionForSyntheticStylesOnly()
    {
        SyntheticStyle bold = new(0.03f, 0f);
        SyntheticStyle oblique = new(0f, 0.2f);
        foreach (SyntheticStyleRendering option in new[] { SyntheticStyleRendering.TextOperators, SyntheticStyleRendering.Outlines, SyntheticStyleRendering.Raster })
        {
            Assert.AreEqual(PdfTextRendering.TextOperators, SyntheticStylePolicy.Choose(default, option));
        }

        foreach (SyntheticStyle style in new[] { bold, oblique })
        {
            Assert.AreEqual(PdfTextRendering.TextOperators, SyntheticStylePolicy.Choose(style, SyntheticStyleRendering.TextOperators));
            Assert.AreEqual(PdfTextRendering.Outline, SyntheticStylePolicy.Choose(style, SyntheticStyleRendering.Outlines));
            Assert.AreEqual(PdfTextRendering.Raster, SyntheticStylePolicy.Choose(style, SyntheticStyleRendering.Raster));
        }
    }

    [TestMethod]
    [DataRow(SyntheticStyleRendering.TextOperators, 2, 0)]
    [DataRow(SyntheticStyleRendering.Outlines, 0, 0)]
    [DataRow(SyntheticStyleRendering.Raster, 2, 1)]
    [Requirement("FR-PDF-205")]
    public void EveryMode_Extracts(SyntheticStyleRendering option, int shown, int images)
    {
        GlyphRun run = TextFiles.Run([1, 2], "AB", style: new SyntheticStyle(0.03f, 0.2f));
        byte[] file = TextFiles.Write(TextFiles.Page(run), new PdfFontOptions { SyntheticStyles = option });
        PageText page = TextFiles.Extract(file);
        Assert.AreEqual("AB", page.Text.Trim());
        Assert.HasCount(shown, page.Codes);
        Assert.IsTrue(page.Codes.All(code => code.Mode == (option == SyntheticStyleRendering.Raster ? 3 : 2)));

        // The picture has a soft mask, which is an image too.
        Assert.HasCount(images * 2, PdfTextExtractor.Images(file));
    }
}
