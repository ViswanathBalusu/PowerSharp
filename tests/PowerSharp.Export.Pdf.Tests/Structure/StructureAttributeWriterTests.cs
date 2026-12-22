// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>T27.16.03: the attributes of the structure elements.</summary>
[TestClass]
public sealed class StructureAttributeWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-335")]
    [Requirement("SR-PDF-100")]
    public void Tag_WritesItsTexts()
    {
        var tag = new StructureTag(StructureRole.Figure, alternateText: "A (red) mark", actualText: "Mark", language: "de-DE", title: "The mark", boundingBox: new RectangleF(10, 20, 30, 40));
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings with { Language = "en-US" }, page => TaggedPdf.Tag(page, tag, () => TaggedPdf.Rect(page, 10)));
        string figure = TaggedPdf.Elements(file, "Figure")[0];
        Assert.Contains("/T(The mark)", figure);
        Assert.Contains("/Alt(A \\(red\\) mark)", figure);
        Assert.Contains("/ActualText(Mark)", figure);
        Assert.Contains("/Lang(de-DE)", figure);

        // The page is 100 points high: 100 - (20 + 40) and 100 - 20.
        Assert.Contains("/A<</O/Layout/BBox[10 40 40 80]>>", figure);

        file = TaggedPdf.Export(TaggedPdf.Settings with { LayoutAttributes = false }, page => TaggedPdf.Tag(page, tag, () => TaggedPdf.Rect(page, 10)));
        Assert.DoesNotContain("/BBox", TaggedPdf.Elements(file, "Figure")[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-347")]
    public void Language_IsWrittenWhereItChanges()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings with { Language = "en-US" }, page =>
            TaggedPdf.Tag(page, new StructureTag(StructureRole.Sect, language: "en-us"), () =>
                TaggedPdf.Tag(page, new StructureTag(StructureRole.P, language: "fr-FR"), () =>
                {
                    TaggedPdf.Tag(page, new StructureTag(StructureRole.Lbl, language: "fr-FR"), () => TaggedPdf.Rect(page, 10));
                    TaggedPdf.Tag(page, new StructureTag(StructureRole.Note, language: "en-US"), () => TaggedPdf.Rect(page, 20));
                })));
        Assert.DoesNotContain("/Lang", TaggedPdf.Elements(file, "Sect")[0]);
        Assert.Contains("/Lang(fr-FR)", TaggedPdf.Elements(file, "P")[0]);
        Assert.DoesNotContain("/Lang", TaggedPdf.Elements(file, "Lbl")[0]);
        Assert.Contains("/Lang(en-US)", TaggedPdf.Elements(file, "Note")[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-347")]
    public void RunOfAnotherLanguage_HasASpan()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(TestDeck.Box(10, 10, 300, 40), "Good ");
        Paragraph paragraph = box.TextBody!.Paragraphs[0];
        Run french = paragraph.AppendRun("bonjour");
        french.Properties.Language = "fr-FR";
        (byte[] file, _) = TestDeck.Export(deck, TestDeck.Plain with { Metadata = new PdfMetadataOptions { Language = "en-US" } });
        string content = ExportedPdf.ContentStreams(file)[0];
        Assert.AreEqual(1, content.Split("/Span <</Lang(fr-FR)>> BDC").Length - 1);
        Assert.AreEqual("Document(Sect(P[0]))", TaggedPdf.Tree(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-337")]
    public void HeaderCells_HeadAColumnInTheFirstRowAndARowBelow()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, page => TaggedPdf.Tag(page, StructureRole.Table, () =>
        {
            for (int row = 0; row < 2; row++)
            {
                TaggedPdf.Tag(page, StructureRole.TR, () =>
                {
                    TaggedPdf.Tag(page, StructureRole.TH, () => TaggedPdf.Rect(page, 10));
                    TaggedPdf.Tag(page, StructureRole.TD, () => TaggedPdf.Rect(page, 20));
                });
            }
        }));
        List<string> headers = TaggedPdf.Elements(file, "TH");
        Assert.Contains("/A<</O/Table/Scope/Column>>", headers[0]);
        Assert.Contains("/A<</O/Table/Scope/Row>>", headers[1]);
        Assert.DoesNotContain("/A<<", TaggedPdf.Elements(file, "TD")[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-337")]
    [Requirement("FR-PDF-338")]
    public void TagsWithAttributes_AreFollowed()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, page =>
        {
            TaggedPdf.Tag(page, StructureRole.Table, () => TaggedPdf.Tag(page, StructureRole.TR, () =>
            {
                TaggedPdf.Tag(page, new StructureTag(StructureRole.TH, headerScope: TableHeaderScope.Both, columnSpan: 2), () => TaggedPdf.Rect(page, 10));
                TaggedPdf.Tag(page, new StructureTag(StructureRole.TD, rowSpan: 3, columnSpan: 1), () => TaggedPdf.Rect(page, 20));
            }));
            TaggedPdf.Tag(page, new StructureTag(StructureRole.L, listNumbering: ListNumbering.Circle), () => TaggedPdf.Tag(page, StructureRole.LI, () => TaggedPdf.Rect(page, 30)));
        });

        Assert.Contains("/A<</O/Table/Scope/Both/ColSpan 2>>", TaggedPdf.Elements(file, "TH")[0]);
        Assert.Contains("/A<</O/Table/RowSpan 3>>", TaggedPdf.Elements(file, "TD")[0]);
        Assert.Contains("/A<</O/List/ListNumbering/Circle>>", TaggedPdf.Elements(file, "L")[0]);
    }

    // Spec 27 section 6.11 step 6.
    [TestMethod]
    [Requirement("FR-PDF-338")]
    [DataRow("\u2022|\u2022", "Disc")]
    [DataRow("\u25CB", "Circle")]
    [DataRow("\u25A0", "Square")]
    [DataRow("\u25AA|\u25AA", "Square")]
    [DataRow("1.|2.|3.", "Decimal")]
    [DataRow("(9)|(10)", "Decimal")]
    [DataRow("7", "Decimal")]
    [DataRow("I.|II.|III.|IV.", "UpperRoman")]
    [DataRow("i)|ii)|iii)", "LowerRoman")]
    [DataRow("v.", "LowerRoman")]
    [DataRow("A.|B.|C.", "UpperAlpha")]
    [DataRow("(a)|(b)|(c)|(d)", "LowerAlpha")]
    [DataRow("h.|i.|j.", "LowerAlpha")]
    [DataRow("i.|j.", "LowerAlpha")]
    [DataRow("y.|z.|aa.|bb.", "LowerAlpha")]
    [DataRow("\u2013|\u2013", "None")]
    [DataRow("o|o", "None")]
    [DataRow("\u2022|1.", "None")]
    [DataRow("", "None")]
    public void ListNumbering_FollowsTheLabels(string labels, string expected)
    {
        Assert.AreEqual(expected, StructureAttributeWriter.GetListNumbering(labels.Split('|')).ToString());
    }

    [TestMethod]
    [Requirement("FR-PDF-338")]
    public void List_NamesTheNumberingOfItsItems()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, page => TaggedPdf.Tag(page, StructureRole.L, () =>
        {
            foreach (string label in (string[])["1.", "2."])
            {
                TaggedPdf.Tag(page, StructureRole.LI, () =>
                {
                    TaggedPdf.Tag(page, new StructureTag(StructureRole.Lbl, actualText: label), () => TaggedPdf.Rect(page, 10));
                    TaggedPdf.Tag(page, StructureRole.LBody, () => TaggedPdf.Rect(page, 20));
                });
            }
        }));
        Assert.AreEqual("Document(L(LI(Lbl[0] LBody[1]) LI(Lbl[2] LBody[3])))", TaggedPdf.Tree(file));
        Assert.Contains("/A<</O/List/ListNumbering/Decimal>>", TaggedPdf.Elements(file, "L")[0]);
    }
}
