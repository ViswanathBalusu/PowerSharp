// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="BackgroundDetector"/> (T31.19.03). The page is 200 by 100 points.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-274")]
[Requirement("SR-IMP-002")]
public sealed class BackgroundDetectorTests
{
    [TestMethod]
    [DataRow("", "FFFFFF", false, "an empty page")]
    [DataRow("1 0 0 rg 0 0 200 100 re f", "FF0000", true, "the whole page")]
    [DataRow("1 g 0 0 200 100 re f", "FFFFFF", true, "white")]
    [DataRow("0 0 1 rg -50 -50 900 900 re f 1 0 0 rg 0 0 200 100 re f", "0000FF", true, "larger than the page, and the first of two")]
    [DataRow("1 0 0 rg 0 0 196 100 re f", "FF0000", true, "98% of the page")]
    [DataRow("1 0 0 rg 0 0 194 100 re f", "FFFFFF", false, "97% of the page")]
    [DataRow("0 0 200 100 re W n 1 0 0 rg 0 0 200 100 re f", "FF0000", true, "a clip of the page")]
    [DataRow("0 0 194 100 re W n 1 0 0 rg 0 0 200 100 re f", "FFFFFF", false, "a clip that leaves 97%")]
    [DataRow("0 0 m 400 0 l 0 400 l W n 1 0 0 rg 0 0 200 100 re f", "FFFFFF", false, "a clip that is not a rectangle")]
    [DataRow("0 0 5 5 re n 1 0 0 rg 0 0 200 100 re f", "FF0000", true, "after a path that paints nothing")]
    [DataRow("0 g 0 0 5 5 re f 1 0 0 rg 0 0 200 100 re f", "FFFFFF", false, "not the first mark")]
    [DataRow("1 0 0 rg 0 0 200 100 re B", "FFFFFF", false, "with a line")]
    [DataRow("/G gs 1 0 0 rg 0 0 200 100 re f", "FFFFFF", false, "transparent")]
    [DataRow("/M gs 1 0 0 rg 0 0 200 100 re f", "FFFFFF", false, "blended")]
    [DataRow("1 0 0 rg 0 0 m 200 0 l 200 100 l f", "FFFFFF", false, "a triangle")]
    public void TheFirstMark_IsTheBackgroundWhenItCoversThePage(string content, string color, bool hasMark, string name)
    {
        using var run = new PdfContentRun(content, "/ExtGState << /G << /ca 0.5 >> /M << /BM /Multiply >> >>");
        PageBackground background = BackgroundDetector.Detect(run.Page.Marks, new PdfRectangle(0, 0, 200, 100));
        Assert.AreEqual(color, $"{background.Color.R:X2}{background.Color.G:X2}{background.Color.B:X2}", name);
        Assert.AreEqual(hasMark, background.Mark is not null, name);
        Assert.IsTrue(!hasMark || ReferenceEquals(background.Mark, run.Page.Marks[0]), name);
    }

    [TestMethod]
    [DataRow("1 0 0 rg 0 0 200 100 re f 0 g 0 0 9 9 re f", true, "FF0000", 1)]
    [DataRow("1 0 0 rg 0 0 200 100 re f 0 g 0 0 9 9 re f", false, "FFFFFF", 2)]
    [DataRow("0 g 0 0 9 9 re f", true, "FFFFFF", 1)]
    public void TheSlide_HasTheColorAsItsBackground(string content, bool detects, string color, int shapes)
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, PdfPagesFile.Create(content), new PdfImportOptions { DetectBackground = detects });
        Assert.HasCount(shapes, result.Slides[0].Shapes.Shapes);

        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        file.Position = 0;
        using var archive = new ZipArchive(file);
        using var reader = new StreamReader(archive.GetEntry("ppt/slides/slide1.xml")!.Open());
        string background = Regex.Match(reader.ReadToEnd(), "<p:bg>.*?</p:bg>").Value.Replace(" />", "/>", System.StringComparison.Ordinal);
        Assert.AreEqual($"<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"{color}\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>", background);
    }
}
