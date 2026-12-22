// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>T27.16.02: the marked-content sequences of tags and artifacts.</summary>
[TestClass]
public sealed class MarkedContentWriterTests
{
    private static string Content(params Action<DisplayListBuilder>[] pages)
    {
        return ExportedPdf.ContentStreams(TaggedPdf.Export(TaggedPdf.Settings, pages))[0];
    }

    private static string Marks(string content)
    {
        return string.Join(' ', content.Split('\n').Where(static line => line is "f" or "EMC" || line.EndsWith("BDC", StringComparison.Ordinal))
            .Select(static line => line.Replace(" BDC", "", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-PDF-062")]
    [Requirement("SR-PDF-029")]
    public void Tag_IsASequenceWithAnMcid()
    {
        string content = Content(page =>
        {
            TaggedPdf.Tag(page, StructureRole.H1, () => TaggedPdf.Rect(page, 10));
            TaggedPdf.Tag(page, StructureRole.P, () =>
            {
                TaggedPdf.Rect(page, 20);
                TaggedPdf.Rect(page, 30);
            });
        });
        Assert.AreEqual("/H1 <</MCID 0>> f EMC /P <</MCID 1>> f f EMC", Marks(content));
    }

    [TestMethod]
    [Requirement("FR-PDF-063")]
    [Requirement("SR-PDF-030")]
    [DataRow(ArtifactKind.Background, "Background")]
    [DataRow(ArtifactKind.Pagination, "Pagination")]
    [DataRow(ArtifactKind.Layout, "Layout")]
    public void Artifact_NamesItsType(ArtifactKind kind, string type)
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, page => TaggedPdf.Tag(page, StructureRole.Sect, () =>
        {
            page.BeginArtifact(kind);
            TaggedPdf.Rect(page, 10);
            page.EndArtifact();
        }));
        Assert.AreEqual("/Artifact <</Type/" + type + ">> f EMC", Marks(ExportedPdf.ContentStreams(file)[0]));
        Assert.AreEqual("Document(Sect)", TaggedPdf.Tree(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-340")]
    public void TagInAnArtifact_IsNotPartOfTheStructure()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, page =>
        {
            page.BeginArtifact(ArtifactKind.Pagination);
            TaggedPdf.Rect(page, 10);
            TaggedPdf.Tag(page, StructureRole.P, () => TaggedPdf.Rect(page, 20));
            page.BeginArtifact(ArtifactKind.Layout);
            TaggedPdf.Rect(page, 30);
            page.EndArtifact();
            page.EndArtifact();
        });
        Assert.AreEqual("/Artifact <</Type/Pagination>> f f f EMC", Marks(ExportedPdf.ContentStreams(file)[0]));
        Assert.AreEqual("Document", TaggedPdf.Tree(file));
    }

    [TestMethod]
    public void ArtifactInATag_DividesItsContent()
    {
        string content = Content(page => TaggedPdf.Tag(page, StructureRole.Figure, () =>
        {
            TaggedPdf.Rect(page, 10);
            page.BeginArtifact(ArtifactKind.Layout);
            TaggedPdf.Rect(page, 20);
            page.EndArtifact();
            TaggedPdf.Rect(page, 30);
        }));
        Assert.AreEqual("/Figure <</MCID 0>> f EMC /Artifact <</Type/Layout>> f EMC /Figure <</MCID 1>> f EMC", Marks(content));
    }

    [TestMethod]
    [Requirement("FR-PDF-340")]
    public void ContentWithoutATag_IsALayoutArtifact()
    {
        var sink = new CollectingDiagnosticsSink();
        PdfDocumentWriterSettings accessible = TaggedPdf.Settings with
        {
            Diagnostics = new DiagnosticsReporter(sink),
            Xmp = new XmpMetadata { Identification = new XmpIdentification { PdfUaPart = 1 } },
            Information = new PdfInformation { Title = "Untagged" },
        };
        byte[] file = TaggedPdf.Export(
            accessible,
            page =>
            {
                TaggedPdf.Rect(page, 10);
                TaggedPdf.Tag(page, StructureRole.P, () => TaggedPdf.Rect(page, 20));
                TaggedPdf.Rect(page, 30);
            },
            page => TaggedPdf.Tag(page, StructureRole.P, () => TaggedPdf.Rect(page, 20)));
        Assert.AreEqual("/Artifact <</Type/Layout>> f EMC /P <</MCID 0>> f EMC /Artifact <</Type/Layout>> f EMC", Marks(ExportedPdf.ContentStreams(file)[0]));
        Diagnostic diagnostic = sink.Diagnostics.Single(static item => item.Code.ToString() == "PS2730");
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(0, diagnostic.Location!.PageIndex);

        // Without an accessibility standard the content is marked all the same, but it is not worth a warning.
        sink = new CollectingDiagnosticsSink();
        file = TaggedPdf.Export(TaggedPdf.Settings with { Diagnostics = new DiagnosticsReporter(sink) }, static page => TaggedPdf.Rect(page, 10));
        Assert.AreEqual("/Artifact <</Type/Layout>> f EMC", Marks(ExportedPdf.ContentStreams(file)[0]));
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PDF-062")]
    public void WithoutTagging_NothingIsMarked()
    {
        byte[] file = TaggedPdf.Export(ExportedPdf.PlainClassic, page => TaggedPdf.Tag(page, StructureRole.P, () => TaggedPdf.Rect(page, 10)));
        string text = ExportedPdf.Latin1(file);
        Assert.DoesNotContain("BDC", text);
        Assert.DoesNotContain("/StructTreeRoot", text);
        Assert.DoesNotContain("/MarkInfo", text);
        Assert.DoesNotContain("/StructParents", text);
    }

    [TestMethod]
    public void PageBackground_IsNotInTheTree()
    {
        DisplayListBuilder builder = new(new SizeF(200, 100), background: new ColorF(1, 1, 0, 1));
        TaggedPdf.Tag(builder, StructureRole.P, () => TaggedPdf.Rect(builder, 10));
        byte[] file = ExportedPdf.Export([builder.Build()], TaggedPdf.Settings);
        Assert.AreEqual("/Artifact <</Type/Background/BBox[0 0 200 100]>> f EMC /P <</MCID 0>> f EMC", Marks(ExportedPdf.ContentStreams(file)[0]));
    }

    [TestMethod]
    [Requirement("SR-PDF-029")]
    public void Span_HasItsTextAndLanguageInThePropertyList()
    {
        string content = Content(page => TaggedPdf.Tag(page, new StructureTag(StructureRole.Span, actualText: "Text", language: "fr-FR"), () =>
        {
            TaggedPdf.Rect(page, 10);
            page.BeginArtifact(ArtifactKind.Layout);
            TaggedPdf.Rect(page, 20);
            page.EndArtifact();
            TaggedPdf.Rect(page, 30);
        }));
        Assert.Contains("/Span <</MCID 0/ActualText(Text)/Lang(fr-FR)>> BDC", content);
        Assert.Contains("/Span <</MCID 1/ActualText()/Lang(fr-FR)>> BDC", content);
    }

    [TestMethod]
    [Requirement("FR-PDF-065")]
    public void Sequences_AreBalancedAndOutsideOfTextObjects()
    {
        using Presentation deck = TestDeck.Create(2);
        (byte[] file, _) = TestDeck.Export(deck);
        foreach (string content in ExportedPdf.ContentStreams(file))
        {
            int depth = 0;
            bool inText = false;
            foreach (string token in content.Split((char[])[' ', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                switch (token)
                {
                    case "BT":
                        inText = true;
                        break;
                    case "ET":
                        inText = false;
                        break;
                    case "BDC" or "BMC":
                        Assert.IsFalse(inText);
                        depth++;
                        break;
                    case "EMC":
                        Assert.IsFalse(inText);
                        depth--;
                        Assert.IsGreaterThanOrEqualTo(0, depth);
                        break;
                    case "f" or "S" or "B" or "Tj" or "TJ" or "Do":
                        Assert.IsGreaterThan(0, depth, "Unmarked content in " + content);
                        break;
                    default:
                        break;
                }
            }

            Assert.AreEqual(0, depth);
        }
    }

    [TestMethod]
    public void Deck_HasASectionForEverySlide()
    {
        using Presentation deck = TestDeck.Create(2);
        (byte[] file, PdfExportResult result) = TestDeck.Export(deck);
        Assert.AreEqual("Document(Sect(P[0] Figure[1]) Sect(P[0] Figure[1]))", TaggedPdf.Tree(file));
        Assert.AreEqual(7, result.Statistics.StructureElements);
        Assert.IsEmpty(PdfExportTests.Adjusted(result, "Tagged"));

        (file, result) = TestDeck.Export(deck, TestDeck.Plain with { Accessibility = new PdfAccessibilityOptions { Tagged = false } });
        Assert.DoesNotContain("/StructTreeRoot", ExportedPdf.Latin1(file));
        Assert.AreEqual(0, result.Statistics.StructureElements);
    }
}
