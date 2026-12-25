// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>SmartArt node text in text extraction: one line per node in pre-order, indented by level (spec 18 FR-SMA-240).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-240")]
public sealed class SmartArtTextTests
{
    [TestMethod]
    public void NodesAreIndentedLinesInPreOrder()
    {
        using Presentation presentation = Deck();

        SlideText slide = PresentationText.Extract(presentation).Slides[0];

        Assert.AreEqual("Plan\n  Scope\nBuild", slide.Text);
        Assert.Contains("Plan\n  Scope\nBuild", PresentationText.Extract(presentation).ToPlainText());
    }

    [TestMethod]
    public void ReadingOrderHasTheSameLines()
    {
        using Presentation presentation = Deck();

        SlideText slide = PresentationText.Extract(presentation, new TextExtractionOptions(TextArrangement.ReadingOrder)).Slides[0];

        Assert.AreEqual("Plan\n  Scope\nBuild", slide.Text);
    }

    [TestMethod]
    public void WithoutSmartArtThereIsNoText()
    {
        using Presentation presentation = Deck();

        Assert.AreEqual(string.Empty, PresentationText.Extract(presentation, new TextExtractionOptions(IncludeSmartArt: false)).Slides[0].Text);
    }

    [TestMethod]
    public void SavedDeckGivesTheSameLines()
    {
        using Presentation presentation = Deck();
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        stream.Position = 0;

        Assert.Contains("Plan\n  Scope\nBuild", PresentationText.Extract(stream).Slides[0].Text);
    }

    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        SmartArtDiagram diagram = slide.Shapes.Shapes.AddSmartArt(default, SmartArtLayout.BasicBlockList).Diagram;
        diagram.SetNodes([new SmartArtNodeSpec("Plan") { Children = [new SmartArtNodeSpec("Scope")] }, new SmartArtNodeSpec("Build")]);
        return presentation;
    }
}
