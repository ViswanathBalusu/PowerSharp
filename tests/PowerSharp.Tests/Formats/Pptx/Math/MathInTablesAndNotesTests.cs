// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>Math in table cells and on notes pages (T19.04.05, SR-MTH-004, SR-MTH-005).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-004")]
[Requirement("SR-MTH-005")]
public sealed class MathInTablesAndNotesTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ATableWithMath_IsWrappedWhole_WithLinearText(bool hasService)
    {
        using Presentation deck = MathDeck.Load(Frame(MathDeck.Zone), out _);
        Assert.HasCount(1, MathDeck.Items(deck));
        deck.Slides[0].Name = "changed";
        FakeMathSnapshots? service = hasService ? new FakeMathSnapshots(FakeMathSnapshots.Png) : null;

        XElement block = MathDeck.Blocks(MathDeck.Save(deck, FakeMathSnapshots.Options(null, service))).Single();

        MathDeck.AssertSame(MathDeck.Parse(Frame(MathDeck.Zone)), block.Elements().First().Elements().Single());
        MathDeck.AssertSame(MathDeck.Parse(Frame("<a:r><a:t>a/b</a:t></a:r>")), MathDeck.Fallback(block));
    }

    [TestMethod]
    public void AnUneditedTableInABlock_ComesBackAsItWas()
    {
        // PowerPoint 16.0 (build 20625) keeps an empty fallback of a table.
        string source = MathDeck.Block(Frame(MathDeck.Zone), string.Empty);
        using Presentation deck = MathDeck.Load(source, out _);
        deck.Slides[0].Name = "changed";

        MathDeck.AssertSame(MathDeck.Parse(source), MathDeck.Blocks(MathDeck.Save(deck)).Single());
    }

    [TestMethod]
    public void ChangedMathInATable_GetsAFallback()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Block(Frame(MathDeck.Zone), string.Empty), out _);
        MathDeck.Edit(MathDeck.Items(deck).Single());

        XElement block = MathDeck.Blocks(MathDeck.Save(deck)).Single();

        MathDeck.AssertSame(MathDeck.Parse(Frame("<a:r><a:t>c/b</a:t></a:r>")), MathDeck.Fallback(block));
    }

    [TestMethod]
    public void MathInNotes_IsWrapped_WithLinearText_AndReadBack()
    {
        using Presentation deck = MathDeck.Load(MathDeck.Shape("<a:r><a:t>x</a:t></a:r>"), out _);
        NotesSlide notes = deck.Slides[0].EnsureNotes();
        notes.Text = "See ";
        notes.NotesText!.Paragraphs[0].InsertItem(1, MathItem.FromLatex("\\frac{a}{b}"));
        var service = new FakeMathSnapshots(FakeMathSnapshots.Png);

        byte[] package = MathDeck.Save(deck, FakeMathSnapshots.Options(MathFallbackPolicy.Picture, service));

        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        string part = zip.Entries.Single(static entry => entry.FullName.StartsWith("ppt/notesSlides/notesSlide", StringComparison.Ordinal)).FullName;
        XElement block = XDocument.Parse(MathDeck.PartText(package, part)).Descendants(XName.Get("AlternateContent", MathDeck.Mc)).Single();
        Assert.HasCount(1, block.Elements().First().Descendants(XName.Get("m", OmmlReadHarness.A14)));
        StringAssert.EndsWith(string.Concat(MathDeck.Fallback(block).Descendants(MathDeck.A("t")).Select(static text => text.Value)), "a/b");
        Assert.IsEmpty(service.Requests);
        using Presentation read = MathDeck.Load(package, out _);
        Assert.HasCount(1, read.Slides[0].Notes!.NotesText!.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<MathItem>());
    }

    // A table of two cells: the text, then plain text.
    private static string Frame(string paragraph)
    {
        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"3\" name=\"Tab\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"635000\" y=\"1905000\"/><a:ext cx=\"5080000\" cy=\"762000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr/>"
            + "<a:tblGrid><a:gridCol w=\"2540000\"/><a:gridCol w=\"2540000\"/></a:tblGrid><a:tr h=\"762000\"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p>" + paragraph
            + "</a:p></a:txBody><a:tcPr/></a:tc><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>cell</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
    }
}
