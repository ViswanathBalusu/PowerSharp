// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-051")]
public sealed class LayoutMeasurementTests
{
    [TestMethod]
    public void Overflow_IsTheHeightOfTheLinesThatDoNotFit()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("aaaaaaaaaaaaaaa aaaaaaaaaaaaaaa", width: 200, height: 24);

        SlideMeasurement slide = deck.Measurement.MeasureSlide(deck.Slide, default);

        Assert.IsTrue(slide.TryFind(ElementRef.Of(box), out ElementMeasurement? element));
        Assert.AreEqual(2, element.Text!.LineCount);
        Assert.AreEqual(24, element.Text.OverflowPoints, 0.1);
        Assert.AreEqual(100f, element.GeometryBounds.X, 0.1f);
        Assert.AreEqual(200f, element.GeometryBounds.Width, 0.1f);
        Assert.AreEqual(20, element.Text.Runs.Single().FontSizePoints, 0.01);
    }

    [TestMethod]
    public void Backgrounds_AreThePixelsBehindTheText()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("aaaa", width: 200, height: 40);
        box.Format.Fill = LayoutLintDeck.Solid(0, 128, 0);

        SlideMeasurement slide = deck.Measurement.MeasureSlide(deck.Slide, default);

        Assert.IsTrue(slide.TryFind(ElementRef.Of(box), out ElementMeasurement? element));
        TextRunMeasurement run = element.Text!.Runs.Single();
        Assert.IsTrue(run.Backgrounds.All(static color => System.Math.Abs(color.G - (128 / 255f)) < 0.01f && color.R < 0.01f));
    }

    [TestMethod]
    public void ASlide_IsMeasuredOnceForEachVersion()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("a");

        SlideMeasurement first = deck.Measurement.MeasureSlide(deck.Slide, default);
        Assert.AreSame(first, deck.Measurement.MeasureSlide(deck.Slide, default));

        _ = deck.Box("b", y: 300);
        Assert.HasCount(2, deck.Measurement.MeasureSlide(deck.Slide, default).Elements);
    }

    [TestMethod]
    [Requirement("NFR-AGT-001")]
    public void ASlide_ThatDidNotChange_IsNotMeasuredAgain()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("aaaa");
        Slide other = deck.Presentation.Slides.Add(deck.Slide.Layout!);
        SlideMeasurement first = deck.Measurement.MeasureSlide(deck.Slide, default);
        SlideMeasurement second = deck.Measurement.MeasureSlide(other, default);

        // A change of the other slide.
        _ = deck.Box("b", y: 300);
        Assert.AreSame(second, deck.Measurement.MeasureSlide(other, default));
        Assert.AreNotSame(first, deck.Measurement.MeasureSlide(deck.Slide, default));

        // A change of what all slides show.
        deck.Presentation.Masters[0].Name = "Other";
        Assert.AreNotSame(second, deck.Measurement.MeasureSlide(other, default));
        Assert.IsTrue(deck.Measurement.MeasureSlide(deck.Slide, default).TryFind(ElementRef.Of(box), out _));
    }
}
