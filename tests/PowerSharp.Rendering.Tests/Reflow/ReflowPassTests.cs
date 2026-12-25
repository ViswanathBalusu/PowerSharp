// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Reflow;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Reflow;

/// <summary>Text and badly placed shapes after a reflow (T40.18.03, FR-ENH-121). In the font of <see cref="FitTestDeck"/> a character is 10 points wide and a line 24 points high.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-121")]
public sealed class ReflowPassTests
{
    private static readonly SlideSize s_narrow = new(Length.FromPoints(480), Length.FromPoints(720), SlideSizePreset.Custom);
    private static readonly SlideSize s_wide = new(Length.FromPoints(960), Length.FromPoints(720), SlideSizePreset.Custom);

    // The text is 390 points wide. It fits into 800 points, and the 320 points that are left need a second line.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TextThatDoesNotFitAnyMore_GetsNormalAutofit(bool hasAutofit)
    {
        using FitTestDeck deck = Deck();
        TextBody body = Text(deck, 80, 100, 800, 24, hasAutofit ? new Autofit.Normal() : new Autofit.None());

        ReflowReport report = ReflowPass.Reflow(deck.Presentation, s_narrow, deck.Fonts);

        Assert.AreEqual(320, ((AutoShape)body.Owner!).GetEffectiveFrame().Value.Extent.Width.ToPoints(), 0.01);
        Autofit.Normal autofit = Assert.IsInstanceOfType<Autofit.Normal>(body.Properties.Autofit);
        Assert.IsLessThan(1.0, autofit.FontScale!.Value.ToFraction());
        Assert.AreEqual(1, report.RefittedBodies);
        Assert.IsEmpty(report.Unplaced);
    }

    [TestMethod]
    public void TextWithMoreRoom_IsNoLongerShrunk()
    {
        using FitTestDeck deck = Deck();
        deck.Presentation.SetSlideSize(s_narrow);
        TextBody body = Text(deck, 80, 100, 320, 24, new Autofit.Normal(Ratio.FromPercent(62.5)));

        _ = ReflowPass.Reflow(deck.Presentation, s_wide, deck.Fonts);

        Assert.AreEqual(Ratio.One, ((Autofit.Normal)body.Properties.Autofit!).FontScale ?? Ratio.One);
    }

    [TestMethod]
    public void TextThatFits_OrNeverFitted_KeepsWhatItHas()
    {
        using FitTestDeck deck = Deck();
        TextBody fits = Text(deck, 80, 100, 800, 100, new Autofit.None());
        TextBody never = Text(deck, 80, 300, 800, 10, new Autofit.None());

        ReflowReport report = ReflowPass.Reflow(deck.Presentation, s_narrow, deck.Fonts);

        Assert.IsInstanceOfType<Autofit.None>(fits.Properties.Autofit);
        Assert.IsInstanceOfType<Autofit.None>(never.Properties.Autofit);
        Assert.AreEqual(0, report.RefittedBodies);
    }

    // The box grows to two lines, and the second one is below the slide.
    [TestMethod]
    public void AShapeThatIsForcedOffTheSlide_IsReported()
    {
        using FitTestDeck deck = Deck();
        TextBody body = Text(deck, 80, 696, 800, 24, new Autofit.Shape());

        ReflowReport report = ReflowPass.Reflow(deck.Presentation, s_narrow, deck.Fonts);

        Assert.HasCount(1, report.Unplaced);
        UnplacedShape shape = report.Unplaced[0];
        Assert.AreEqual(ElementRef.Of((AutoShape)body.Owner!), shape.Shape);
        Assert.IsNull(shape.Placeholder);
        Assert.AreEqual(0.5, shape.Share, 0.01);
        Assert.IsFalse(shape.WasSoBefore);
        OperationDiagnostic warning = report.ToWarnings("/ops/0")[0];
        Assert.AreEqual("PSA4007", warning.Code);
        Assert.AreEqual("/ops/0", warning.JsonPointer);
        Assert.AreEqual(shape.Shape.ToString(), warning.Ref);
        Assert.AreEqual("The shape lies outside the slide with 50% of its area.", warning.Message);
    }

    [TestMethod]
    public void AShapeOverAPlaceholder_IsReported_WhenMoreThanATenthIsOverIt()
    {
        using FitTestDeck deck = Deck();
        Slide slide = deck.Presentation.Slides.Add(deck.Presentation.Layouts[0]);
        Shape placeholder = slide.Shapes.Shapes.First(static shape => shape.Placeholder is not null);
        foreach (Shape other in slide.Shapes.Shapes.Where(shape => shape != placeholder).ToArray())
        {
            slide.Shapes.Shapes.Remove(other);
        }

        placeholder.Transform = new DeclaredTransform(new Point2D(Length.FromPoints(80), Length.FromPoints(100)), new Size2D(Length.FromPoints(800), Length.FromPoints(100)), null, null, null);
        AutoShape over = slide.Shapes.Shapes.AddTextBox(FitTestDeck.Bounds(80, 180, 800, 100), string.Empty);
        over.TextBody!.Properties.Autofit = new Autofit.None();
        AutoShape touches = slide.Shapes.Shapes.AddTextBox(FitTestDeck.Bounds(80, 191, 800, 100), string.Empty);
        touches.TextBody!.Properties.Autofit = new Autofit.None();

        ReflowReport report = ReflowPass.Reflow(deck.Presentation, s_narrow, deck.Fonts);

        Assert.HasCount(1, report.Unplaced);
        Assert.AreEqual(new UnplacedShape(ElementRef.Of(over), ElementRef.Of(placeholder), 0.2, true), report.Unplaced[0] with { Share = Math.Round(report.Unplaced[0].Share, 3) });
        Assert.AreEqual("The shape covers the placeholder " + ElementRef.Of(placeholder) + " with 20% of its area, as before the resize.", report.Unplaced[0].Describe());
    }

    [TestMethod]
    public void Undo_TakesTheTextBackToo()
    {
        using FitTestDeck deck = Deck();
        TextBody body = Text(deck, 80, 100, 800, 24, new Autofit.None());
        PresentationHistory history = deck.Presentation.EnableHistory(HistoryOptions.Default);

        _ = ReflowPass.Reflow(deck.Presentation, s_narrow, deck.Fonts);
        Assert.HasCount(1, history.ChangeSets);
        _ = history.Undo();

        Assert.IsInstanceOfType<Autofit.None>(body.Properties.Autofit);
        Assert.AreEqual(s_wide, deck.Presentation.SlideSize);
    }

    [TestMethod]
    public void ACancelledReflow_ChangesNothing()
    {
        using FitTestDeck deck = Deck();
        _ = Text(deck, 80, 100, 800, 24, new Autofit.None());

        Assert.ThrowsExactly<OperationCanceledException>(() => ReflowPass.Reflow(deck.Presentation, s_narrow, deck.Fonts, new CancellationToken(canceled: true)));

        Assert.AreEqual(s_wide, deck.Presentation.SlideSize);
    }

    private static FitTestDeck Deck()
    {
        var deck = new FitTestDeck();
        deck.Presentation.SetSlideSize(s_wide);
        return deck;
    }

    private static TextBody Text(FitTestDeck deck, double x, double y, double width, double height, Autofit autofit)
    {
        TextBody body = deck.AddTextBox("aaaaaaaaa bbbbbbbbb ccccccccc ddddddddd", width, height, autofit);
        ((AutoShape)body.Owner!).Transform = new DeclaredTransform(new Point2D(Length.FromPoints(x), Length.FromPoints(y)), new Size2D(Length.FromPoints(width), Length.FromPoints(height)), null, null, null);
        return body;
    }
}
