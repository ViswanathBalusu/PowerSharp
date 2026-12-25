// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Reflow;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Reflow;

/// <summary>The mode <c>reflow</c> of the operation <c>resizeSlides</c> with the layout services of the package (T40.18.04): the same pass as <see cref="ReflowPassTests"/> tests.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-121")]
[Requirement("FR-ENH-120")]
public sealed class ReflowOperationTests
{
    private const string Reflow = """{ "ops": [ { "op": "resizeSlides", "size": { "width": "480pt", "height": "720pt" }, "mode": "reflow" } ] }""";
    private static readonly SlideSize s_narrow = new(Length.FromPoints(480), Length.FromPoints(720), SlideSizePreset.Custom);

    [TestMethod]
    public void TheOperation_IsThePass_AndWarnsAboutShapesThatStandBadly()
    {
        using FitTestDeck deck = Deck();

        // The same deck, with the same identifiers.
        using var typed = Presentation.Load(new MemoryStream(Save(deck.Presentation)));
        using var applied = Presentation.Load(new MemoryStream(Save(deck.Presentation)));

        ApplyResult result = Apply(applied, deck.Fonts);
        ReflowReport report = ReflowPass.Reflow(typed, s_narrow, deck.Fonts);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        CollectionAssert.AreEqual(Save(typed), Save(applied));
        OperationDiagnostic warning = result.Operations[0].Diagnostics.Single();
        Assert.AreEqual("PSA4007", warning.Code);
        Assert.AreEqual(report.Unplaced.Single().Shape.ToString(), warning.Ref);
        Assert.AreEqual(report.Unplaced.Single().Describe(), warning.Message);
        Assert.AreEqual("/ops/0", warning.JsonPointer);
        CollectionAssert.Contains(result.Operations[0].Changed.ToArray(), ElementRef.Of(applied.Slides[0]));
    }

    [TestMethod]
    public void ADryRunAndAFailedBatch_ChangeNothing_AndTheDryRunWarns()
    {
        using FitTestDeck deck = Deck();
        byte[] before = Save(deck.Presentation);
        long version = deck.Presentation.Version;

        ApplyResult dry = Apply(deck, dryRun: true);
        ApplyResult failed = Apply(deck, json: Reflow.Replace(" ] }", """, { "op": "setFirstSlideNumber", "value": 10000 } ] }""", StringComparison.Ordinal));

        Assert.AreEqual(ApplyStatus.Applied, dry.Status, string.Join("; ", dry.Errors));
        Assert.AreEqual("PSA4007", dry.Operations[0].Diagnostics.Single().Code);
        Assert.AreEqual(ApplyStatus.Rejected, failed.Status);
        Assert.AreEqual(version, deck.Presentation.Version);
        CollectionAssert.AreEqual(before, Save(deck.Presentation));
    }

    [TestMethod]
    public void TheSecondTime_ChangesNoPage()
    {
        using FitTestDeck deck = Deck();
        _ = Apply(deck);
        byte[] once = Save(deck.Presentation);

        ApplyResult again = Apply(deck);

        Assert.AreEqual("deck", again.Operations[0].Changed.Single().ToString());
        Assert.IsEmpty(again.Operations[0].Diagnostics);
        CollectionAssert.AreEqual(once, Save(deck.Presentation));
    }

    // Without fonts of its own the call takes those of the system, which give other line breaks on each computer; a box without text does not depend on them.
    [TestMethod]
    public void TheTypedCall_MovesAndReports()
    {
        using var presentation = Presentation.Create();
        presentation.SetSlideSize(new SlideSize(Length.FromPoints(960), Length.FromPoints(720), SlideSizePreset.Custom));
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(PowerSharp.Shapes.Geometry.PresetShape.Rectangle, FitTestDeck.Bounds(800, 600, 100, 60));

        ReflowReport report = presentation.ReflowSlides(s_narrow);

        Assert.AreEqual(s_narrow, presentation.SlideSize);
        Assert.IsEmpty(report.Unplaced);

        // As far from the right edge as before.
        ShapeFrame frame = box.GetEffectiveFrame().Value;
        Assert.AreEqual(60, 480 - (frame.Offset.X + frame.Extent.Width).ToPoints(), 0.01);
        NotSupportedException error = Assert.ThrowsExactly<NotSupportedException>(() => presentation.ResizeSlides(s_narrow, SlideResizeMode.Reflow));
        Assert.Contains("ReflowSlides", error.Message);
    }

    // The box follows its text: at the new width it gets a second line, which is below the slide.
    private static FitTestDeck Deck()
    {
        var deck = new FitTestDeck();
        deck.Presentation.SetSlideSize(new SlideSize(Length.FromPoints(960), Length.FromPoints(720), SlideSizePreset.Custom));
        TextBody body = deck.AddTextBox("aaaa aaaa aaaa aaaa aaaa aaaa aaaa aaaa", 800, 24, new Autofit.Shape());
        ((AutoShape)body.Owner!).Transform = new DeclaredTransform(new Point2D(Length.FromPoints(80), Length.FromPoints(696)), new Size2D(Length.FromPoints(800), Length.FromPoints(24)), null, null, null);
        return deck;
    }

    private static ApplyResult Apply(FitTestDeck deck, bool dryRun = false, string json = Reflow)
    {
        return Apply(deck.Presentation, deck.Fonts, dryRun, json);
    }

    private static ApplyResult Apply(Presentation presentation, PowerSharp.Text.Fonts.IFontProvider fonts, bool dryRun = false, string json = Reflow)
    {
        RequestReadResult read = RequestReader.Read(json, OperationRegistry.Core, null);
        Assert.IsNotNull(read.Request, string.Join("; ", read.Errors));
        return presentation.Apply(read.Request.Operations, new ApplyOptions(DryRun: dryRun) { Layout = RenderingLayoutServices.Create(fonts) });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }
}
