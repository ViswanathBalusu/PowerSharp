// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Opc;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Writer;

/// <summary>Tests of <see cref="PartChangeTracker"/> (T32.07.01, FR-SEC-161).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-161")]
public sealed class PartChangeTrackerTests
{
    private static readonly SaveOptions s_options = new() { Statistics = StatisticsPolicy.Preserve };

    private static readonly string[] s_slide1 = ["/ppt/slides/_rels/slide1.xml.rels", "/ppt/slides/slide1.xml"];

    private static MemoryStream TwoSlides()
    {
        using var presentation = Presentation.Create();
        for (int i = 0; i < 2; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
            _ = slide.Shapes.Shapes.AddTextBox(default, "text");
        }

        var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        return saved;
    }

    [TestMethod]
    public void WithoutAnEdit_NothingIsChanged()
    {
        using var presentation = Presentation.Load(TwoSlides());

        PartChangeTracker tracker = PptxPresentationSaver.PlanChanges(presentation, s_options)!;

        Assert.IsEmpty(tracker.Changed);
        Assert.IsTrue(tracker.IsUnchanged(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.IsTrue(tracker.IsUnchanged(PartName.PackageRelationships));
        Assert.IsFalse(tracker.IsUnchanged(PartName.Parse("/ppt/slides/slide9.xml")));
    }

    [TestMethod]
    public void ATextEdit_ChangesThatSlideAndItsRelationshipsOnly()
    {
        using var presentation = Presentation.Load(TwoSlides());
        ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Runs.First().Text = "changed";

        PartChangeTracker tracker = PptxPresentationSaver.PlanChanges(presentation, s_options)!;

        CollectionAssert.AreEquivalent(s_slide1,
            tracker.Changed.Select(static part => part.Value).ToArray());
    }
}
