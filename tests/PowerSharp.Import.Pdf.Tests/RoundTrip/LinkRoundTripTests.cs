// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.RoundTrip;

/// <summary>Tests that links keep their targets when the presentation is saved and loaded (T31.19.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-260")]
[Requirement("SR-IMP-016")]
[Requirement("SR-IMP-017")]
public sealed partial class LinkRoundTripTests
{
    private static string Link(int x, string target)
    {
        return $"<< /Subtype /Link /Rect [{x} 10 {x + 10} 20] {target} >>";
    }

    [TestMethod]
    public void EveryKindOfLink_IsThereAfterReload()
    {
        string annotations = "/Annots [" + string.Concat(
            Link(0, "/A << /S /URI /URI (https://example.com/a?b=c&d) >>"),
            Link(20, "/Dest [12 0 R /Fit]"),
            Link(40, "/A << /S /GoTo /D [14 0 R /Fit] >>"),
            Link(60, "/A << /S /Named /N /NextPage >>"),
            Link(80, "/A << /S /Named /N /PrevPage >>"),
            Link(100, "/A << /S /Named /N /FirstPage >>"),
            Link(120, "/A << /S /Named /N /LastPage >>"),
            Link(140, "/A << /S /URI /URI (file:///c:/x) >>")) + "]";
        byte[] pdf = PdfPagesFile.Create(string.Empty, [("0 g 0 0 5 5 re f", annotations), (string.Empty, string.Empty), (string.Empty, string.Empty)]);

        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, pdf, new PdfImportOptions { Pages = PageSelection.Parse("1-2") });
        Assert.AreEqual((1, 1), (result.Report.DiagnosticCounts["PS3115"], result.Report.DiagnosticCounts["PS3121"]), "Page 3 is not imported, and file: is not allowed.");
        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);

        file.Position = 0;
        using (var archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true))
        {
            string slide = Read(archive, "ppt/slides/slide1.xml");
            string relationships = Read(archive, "ppt/slides/_rels/slide1.xml.rels");
            string[] links = [.. Clicks().Matches(slide).Select(static match => match.Value)];
            Assert.HasCount(6, links);
            string external = Relationship(relationships, links[0]);
            Assert.Contains("TargetMode=\"External\"", external);
            Assert.Contains("Target=\"https://example.com/a?b=c&amp;d\"", external);
            Assert.DoesNotContain("action=", links[0]);
            Assert.Contains("action=\"ppaction://hlinksldjump\"", links[1]);
            Assert.Contains("slide2.xml\"", Relationship(relationships, links[1]));
            string[] jumps = ["nextslide", "previousslide", "firstslide", "lastslide"];
            for (int i = 0; i < jumps.Length; i++)
            {
                Assert.Contains($"action=\"ppaction://hlinkshowjump?jump={jumps[i]}\"", links[2 + i]);
                Assert.Contains("r:id=\"\"", links[2 + i]);
            }

            string shape = Regex.Match(slide, "<p:sp><p:nvSpPr><p:cNvPr id=\"\\d+\" name=\"Link .*?</p:sp>").Value;
            Assert.Contains("prst=\"rect\"", shape);
            Assert.Contains("<a:alpha val=\"0\"/>", shape);
            Assert.Contains("<a:ln><a:noFill/></a:ln>", shape);
        }

        file.Position = 0;
        using var loaded = Presentation.Load(file);
        Shape[] shapes = [.. loaded.Slides[0].Shapes.Shapes.Skip(1)];
        Assert.IsTrue(shapes.All(static shape => shape.Name == "Link " + shape.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.AreEqual("https://example.com/a?b=c&d", shapes[0].ClickAction!.Url);
        Assert.AreSame(loaded.Slides[1], shapes[1].ClickAction!.TargetSlide);
        Assert.AreEqual(Hyperlink.NextSlide, shapes[2].ClickAction);
        Assert.AreEqual(Hyperlink.PreviousSlide, shapes[3].ClickAction);
        Assert.AreEqual(Hyperlink.FirstSlide, shapes[4].ClickAction);
        Assert.AreEqual(Hyperlink.LastSlide, shapes[5].ClickAction);
        Assert.AreEqual((Length.FromPoints(20), Length.FromPoints(80)), (shapes[1].Transform!.Offset!.Value.X, shapes[1].Transform!.Offset!.Value.Y));
    }

    // The slides exist before the pages are converted, so a link back and a link forward are the same.
    [TestMethod]
    public void Links_FollowThePagesInAnyOrder()
    {
        byte[] pdf = PdfPagesFile.Create(
            string.Empty, [(string.Empty, "/Annots [" + Link(0, "/Dest [12 0 R /Fit]") + "]"), (string.Empty, "/Annots [" + Link(0, "/Dest [10 0 R /Fit]") + "]")]);
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, pdf, new PdfImportOptions { Pages = PageSelection.Parse("2,1,2") });
        Slide[] targets = [.. result.Slides.Select(static slide => slide.Shapes.Shapes.Single().ClickAction!.TargetSlide!)];
        Assert.AreSame(result.Slides[1], targets[0]);
        Assert.AreSame(result.Slides[0], targets[1]);
        Assert.AreSame(result.Slides[1], targets[2]);
    }

    [TestMethod]
    [Requirement("FR-IMP-264")]
    public void WithoutAnnotations_ThereAreNoLinks()
    {
        byte[] pdf = PdfPagesFile.Create(string.Empty, [(string.Empty, "/Annots [" + Link(0, "/A << /S /URI /URI (https://example.com/) >>") + "]")]);
        using var presentation = Presentation.Create();
        Assert.IsEmpty(PdfImporter.ImportPages(presentation, pdf, new PdfImportOptions { Annotations = PdfAnnotationPolicy.None }).Slides[0].Shapes.Shapes);
    }

    private static string Read(ZipArchive archive, string name)
    {
        using var reader = new StreamReader(archive.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd().Replace(" />", "/>", StringComparison.Ordinal);
    }

    private static string Relationship(string relationships, string link)
    {
        string id = Regex.Match(link, "r:id=\"(.*?)\"").Groups[1].Value;
        return Regex.Match(relationships, $"<Relationship [^>]*Id=\"{id}\"[^>]*>").Value;
    }

    [GeneratedRegex("<a:hlinkClick [^>]*>")]
    private static partial Regex Clicks();
}
