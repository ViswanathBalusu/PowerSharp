// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>T27.16.04: links in the structure tree.</summary>
[TestClass]
public sealed partial class AnnotationStructureWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-237")]
    public void ALinkInAParagraph_HasItsTextAndItsAnnotation()
    {
        using Presentation deck = Deck(out AutoShape box);
        Paragraph paragraph = box.TextBody!.Paragraphs[0];
        _ = paragraph.AppendRun("before ");
        paragraph.AppendRun("the link").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/a");
        _ = paragraph.AppendRun(" after");

        byte[] file = Export(deck);

        Assert.AreEqual("Document(Sect(P[0 2](Link[{OBJR/Obj} 1])))", Normalize(TaggedPdf.Tree(file)));
        string annotation = Annotations(file).Single();
        Assert.Contains("/Contents(the link)", annotation);

        // Key 0 is the content of the page.
        Assert.Contains("/StructParent 1", annotation);
        Assert.AreEqual("0:P,Link,P 1:Link", TaggedPdf.ParentTree(file));
        Assert.Contains("/Tabs/S", Page(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-237")]
    public void ALinkOverTwoLines_IsOneElementWithTwoAnnotations()
    {
        using Presentation deck = Deck(out AutoShape box);
        box.TextBody!.Paragraphs[0].AppendRun("some words that need more than one line in this box").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/a");

        byte[] file = Export(deck);

        Assert.HasCount(1, TaggedPdf.Elements(file, "Link"));
        List<string> annotations = Annotations(file);
        Assert.IsGreaterThan(1, annotations.Count);
        foreach (string annotation in annotations)
        {
            Assert.Contains("/Contents(some words that need more than one line in this box)", annotation);
        }

        Assert.HasCount(annotations.Count, Regex.Matches(TaggedPdf.Elements(file, "Link")[0], "/OBJR"));
    }

    [TestMethod]
    [Requirement("FR-PDF-237")]
    public void AScreenTip_IsTheDescription()
    {
        using Presentation deck = Deck(out AutoShape box);
        box.TextBody!.Paragraphs[0].AppendRun("here").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/a") with { Tooltip = "The report" };

        Assert.Contains("/Contents(The report)", Annotations(Export(deck)).Single());
    }

    [TestMethod]
    [Requirement("FR-PDF-237")]
    public void ALinkWithoutText_IsAnElementAtTheEndOfThePage()
    {
        using Presentation deck = Deck(out AutoShape box);
        _ = box.TextBody!.Paragraphs[0].AppendRun("text");
        AutoShape described = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(300, 200, 50, 50));
        described.AltText = "A square";
        described.ClickAction = Hyperlink.ToUrl("https://example.com/a");
        AutoShape other = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(400, 200, 40, 50));
        other.ClickAction = Hyperlink.ToUrl("https://example.com/b");

        byte[] file = Export(deck);

        Assert.AreEqual("Document(Sect(P[0] Figure[1] Figure[2] Link[{OBJR/Obj}] Link[{OBJR/Obj}]))", Normalize(TaggedPdf.Tree(file)));

        // Without a screen tip and a text the description is that of the figure, and without one the target.
        Assert.Contains(static annotation => annotation.Contains("/Contents(A square)", StringComparison.Ordinal), Annotations(file));
        Assert.Contains(static annotation => annotation.Contains("/Contents(https://example.com/b)", StringComparison.Ordinal), Annotations(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-238")]
    public void Annots_AreInTheOrderOfTheStructure()
    {
        using Presentation deck = Deck(out AutoShape first);

        // The small shape is found first but comes last.
        AutoShape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestDeck.Box(300, 200, 5, 5));
        shape.ClickAction = Hyperlink.ToUrl("https://example.com/shape");
        first.TextBody!.Paragraphs[0].AppendRun("one ").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/1");
        first.TextBody!.Paragraphs[0].AppendRun("two").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/2");

        byte[] file = Export(deck);

        string order = string.Join(' ', Annotations(file).Select(static annotation => UriPattern().Match(annotation).Groups[1].Value));
        Assert.AreEqual("1 2 shape", order);
    }

    [TestMethod]
    [Requirement("FR-PDF-237")]
    public void WithoutTags_AnAnnotationHasNoKey()
    {
        using Presentation deck = Deck(out AutoShape box);
        box.TextBody!.Paragraphs[0].AppendRun("here").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/a");

        (byte[] file, _) = TestDeck.Export(deck, TestDeck.Plain with { Accessibility = new PdfAccessibilityOptions { Tagged = false } });

        Assert.DoesNotContain("/StructParent", ExportedPdf.Latin1(file));
        Assert.DoesNotContain("/Tabs", ExportedPdf.Latin1(file));
        Assert.Contains("/Subtype/Link", ExportedPdf.Latin1(file));
    }

    private static Presentation Deck(out AutoShape box)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        box = slide.Shapes.Shapes.AddTextBox(TestDeck.Box(10, 10, 200, 40), "");
        return presentation;
    }

    private static byte[] Export(Presentation deck)
    {
        (byte[] file, _) = TestDeck.Export(deck);
        ReachabilityCheck.AssertAllReachable(file);
        return file;
    }

    private static string Page(byte[] file)
    {
        return ExportedPdf.Latin1(file).Split("endobj").Single(static body => body.Contains("/Type/Page/", StringComparison.Ordinal));
    }

    // The annotations in the order of /Annots.
    private static List<string> Annotations(byte[] file)
    {
        string list = AnnotsPattern().Match(Page(file)).Groups[1].Value;
        return [.. NumberPattern().Matches(list).Select(match => ExportedPdf.ObjectBody(file, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)))];
    }

    private static string Normalize(string tree)
    {
        return ReferencePattern().Replace(tree, "OBJR/Obj");
    }

    [GeneratedRegex("OBJR/?Obj \\d+ 0 R")]
    private static partial Regex ReferencePattern();

    [GeneratedRegex("/Annots ?\\[([^\\]]*)\\]")]
    private static partial Regex AnnotsPattern();

    [GeneratedRegex("(\\d+) 0 R")]
    private static partial Regex NumberPattern();

    [GeneratedRegex("example.com/(\\w+)")]
    private static partial Regex UriPattern();
}
