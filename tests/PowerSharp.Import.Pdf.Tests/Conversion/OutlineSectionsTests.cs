// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of outlines that become sections (T31.22.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-110")]
[Requirement("SR-IMP-023")]
public sealed class OutlineSectionsTests
{
    private static readonly PdfImportOptions s_options = new() { OutlinesToSections = true };

    // Items are the objects from 3, one after the other; pages are the objects 10, 12, 14 and 16.
    private static byte[] File(params string[] items)
    {
        return PdfPagesFile.Create(
            "/Outlines << /First 3 0 R >> /Dests << /named [12 0 R /Fit] >>", [.. Enumerable.Repeat(("", ""), 4)],
            [.. items.Select((item, i) => ($"<< {item} {(i + 1 < items.Length ? $"/Next {4 + i} 0 R" : string.Empty)} >>", (byte[]?)null))]);
    }

    private static string Sections(Presentation presentation)
    {
        return string.Join(' ', presentation.Sections.Select(static section => $"{section.Name}:{section.Slides.Count}"));
    }

    [TestMethod]
    public void Items_StartSectionsAtTheirPages()
    {
        using var presentation = Presentation.Create();
        _ = PdfImporter.ImportPages(presentation, File("/Title (B) /Dest /named", "/Title (C) /A << /S /GoTo /D [16 0 R /Fit] >>", "/Title (none)", "/Title () /Dest [14 0 R]", "/Title (web) /A << /S /URI /D [14 0 R] >>"), s_options);
        Assert.AreEqual("Default Section:1 B:2 C:1", Sections(presentation));
    }

    [TestMethod]
    public void WithoutTheOption_ThereAreNone()
    {
        using var presentation = Presentation.Create();
        _ = PdfImporter.ImportPages(presentation, File("/Title (A) /Dest [10 0 R]"));
        Assert.IsEmpty(presentation.Sections);
    }

    [TestMethod]
    public void ItemsOutsideOfTheSelection_AreLeftOut()
    {
        using var presentation = Presentation.Create();
        byte[] file = File("/Title (A) /Dest [10 0 R]", "/Title (B) /Dest [12 0 R]", "/Title (C) /Dest [14 0 R]");
        _ = PdfImporter.ImportPages(presentation, file, s_options with { Pages = PageSelection.Parse("3,1,3") });
        Assert.AreEqual("C:1 A:2", Sections(presentation));
    }

    [TestMethod]
    public void TheFirstOfSeveralItemsOfAPage_Counts()
    {
        using var presentation = Presentation.Create();
        _ = PdfImporter.ImportPages(presentation, File("/Title (A) /Dest [10 0 R]", "/Title (A2) /Dest [10 0 R]", "/Title (A) /Dest [12 0 R]"), s_options);
        Assert.AreEqual("A:1 A:3", Sections(presentation));
    }

    [TestMethod]
    [DataRow(0, "A:4 x:2 y:1")]
    [DataRow(1, "x:1 A:4 x:1 y:1")]
    [DataRow(2, "x:2 A:4 y:1")]
    [DataRow(3, "x:2 y:1 A:4")]
    public void TheOtherSlides_StayInTheirSections(int position, string expected)
    {
        using var presentation = Presentation.Create();
        Slide[] slides = [.. Enumerable.Range(0, 3).Select(_ => presentation.Slides.Add(presentation.Masters[0].Layouts[0]))];
        _ = presentation.Sections.Add("x", slides[0]);
        _ = presentation.Sections.Add("y", slides[2]);
        _ = PdfImporter.ImportPages(presentation, File("/Title (A) /Dest [10 0 R]"), s_options with { InsertAt = position });
        Assert.AreEqual(expected, Sections(presentation));
    }
}
