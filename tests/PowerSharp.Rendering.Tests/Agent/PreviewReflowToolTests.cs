// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Reflow;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>The tool <c>previewReflow</c> (T40.18.04): pictures of the resized copy with marks on what moved, a report of its schema, and a deck that stays as it was.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-122")]
[Requirement("RR-ENH-002")]
[Requirement("FR-ENH-903")]
public sealed class PreviewReflowToolTests
{
    private static readonly SlideSizeJson s_narrow = SlideSizeJson.FromSides(LengthJson.FromLength(Length.FromPoints(480)), LengthJson.FromLength(Length.FromPoints(720)));

    [TestMethod]
    [DataRow(SlideResizeMode.Reflow)]
    [DataRow(SlideResizeMode.Fit)]
    public void ThePreview_ShowsTheResizedDeck_AndLeavesTheDeckAlone(SlideResizeMode mode)
    {
        using FitTestDeck deck = Deck(out _, out _);
        byte[] before = Save(deck.Presentation);
        long version = deck.Presentation.Version;

        PreviewReflowResult result = Run(deck, s_narrow, mode);

        Assert.IsNull(result.ErrorCode, result.ErrorMessage);
        Assert.AreEqual(version, deck.Presentation.Version);
        CollectionAssert.AreEqual(before, Save(deck.Presentation));
        Assert.HasCount(2, result.Images);
        Assert.AreEqual(2.0 / 3, (double)result.Images[0].Width / result.Images[0].Height, 0.01);

        // The picture is the one that the resized deck gives.
        ApplyResult applied = deck.Presentation.Apply([new ResizeSlidesOperation { Size = s_narrow, Mode = mode }], new ApplyOptions { Layout = RenderingLayoutServices.Create(deck.Fonts) });
        Assert.AreEqual(ApplyStatus.Applied, applied.Status);
        VisionImage expected = VisionRenderer.Render(deck.Presentation.Slides[1], new VisionRenderOptions { Marks = false }, deck.Fonts, default);
        VisionImage plain = Run(Deck(out _, out _), s_narrow, mode, options: new VisionRenderOptions { Marks = false }).Images[1];
        Assert.IsTrue(expected.Data.Span.SequenceEqual(plain.Data.Span), "The preview is not what the operation gives.");
    }

    [TestMethod]
    public void TheMarks_AreOnTheShapesThatMoved()
    {
        using FitTestDeck deck = Deck(out AutoShape stays, out AutoShape moves);

        PreviewReflowResult result = Run(deck, s_narrow, SlideResizeMode.Reflow, [ElementRef.Of(deck.Slide).ToString()]);

        VisionImage image = result.Images.Single();
        Assert.HasCount(1, image.Marks!.Entries, result.Report);
        Assert.AreEqual(ElementRef.Of(moves), image.Marks.Entries.Single().Ref);
        Assert.AreEqual(1, image.Marks.Entries[0].Mark);
        using var report = JsonDocument.Parse(result.Report!);
        JsonElement slide = report.RootElement.GetProperty("slides").EnumerateArray().Single();
        Assert.AreEqual(ElementRef.Of(moves).ToString(), slide.GetProperty("moved").EnumerateArray().Single().GetString());
        Assert.AreNotEqual(ElementRef.Of(stays), ElementRef.Of(moves));
        Assert.AreEqual(1, slide.GetProperty("number").GetInt32());
        Assert.AreEqual(0, slide.GetProperty("image").GetInt32());
        Assert.AreEqual("reflow", report.RootElement.GetProperty("mode").GetString());
        Assert.AreEqual(Length.FromPoints(480).Emu, report.RootElement.GetProperty("widthEmu").GetInt64());

        // No picture has a mark when the size stays.
        PreviewReflowResult same = Run(deck, SlideSizeJson.FromSides(LengthJson.FromLength(deck.Presentation.SlideSize.Width), LengthJson.FromLength(deck.Presentation.SlideSize.Height)), SlideResizeMode.Reflow);
        Assert.IsTrue(same.Images.All(static picture => picture.Marks!.Entries.Count == 0));
    }

    [TestMethod]
    public void TheReport_MatchesItsSchema_AndHasTheWarningsOfTheOperation()
    {
        using FitTestDeck deck = Deck(out _, out _);
        PowerSharp.RichText.TextBody body = deck.AddTextBox("aaaa aaaa aaaa aaaa aaaa aaaa aaaa aaaa", 800, 24, new PowerSharp.RichText.Autofit.Shape());
        ((AutoShape)body.Owner!).Transform = new DeclaredTransform(new Point2D(Length.FromPoints(80), Length.FromPoints(696)), new Size2D(Length.FromPoints(800), Length.FromPoints(24)), null, null, null);

        PreviewReflowResult result = Run(deck, s_narrow, SlideResizeMode.Reflow, [ElementRef.Of(deck.Presentation.Slides[1]).ToString()]);

        Assert.IsTrue(AgentSchemas.TryGetText(ReflowPreviewContract.SchemaName, out string? schema));
        JsonSchemaValidationResult validation = JsonSchemaValidator.Create(JsonElement.Parse(schema)).Validate(JsonElement.Parse(result.Report!));
        Assert.IsTrue(validation.IsValid, string.Join('\n', validation.Violations.Take(5)));

        // Also for a slide that is not among the pictures.
        JsonElement warning = JsonElement.Parse(result.Report!).GetProperty("warnings").EnumerateArray().Single();
        Assert.AreEqual("PSA4007", warning.GetProperty("code").GetString());
        Assert.AreEqual(ElementRef.Of((AutoShape)body.Owner!).ToString(), warning.GetProperty("ref").GetString());
    }

    [TestMethod]
    [DataRow("slide:999999", "PSA3805", "/slides/1")]
    [DataRow("deck", "PSA3805", "/slides/1")]
    [DataRow("no ref", "PSA3805", "/slides/1")]
    public void ASlideThatIsNone_IsRefused(string slide, string code, string place)
    {
        using FitTestDeck deck = Deck(out _, out _);

        PreviewReflowResult result = Run(deck, s_narrow, SlideResizeMode.Reflow, [ElementRef.Of(deck.Slide).ToString(), slide]);

        AssertError(result, code, place);
    }

    [TestMethod]
    public void ASizeOutOfRange_IsRefusedAsByTheOperation()
    {
        using FitTestDeck deck = Deck(out _, out _);

        AssertError(Run(deck, SlideSizeJson.FromSides(LengthJson.FromLength(new Length(914_399)), LengthJson.FromLength(Length.FromPoints(720))), SlideResizeMode.Reflow), "PSA3806", "/size/width");
    }

    [TestMethod]
    public void ACropOrAPosition_IsRefused()
    {
        using FitTestDeck deck = Deck(out AutoShape stays, out _);

        _ = Assert.ThrowsExactly<ArgumentException>(() => PreviewReflowTool.Run(deck.Presentation, s_narrow, SlideResizeMode.Reflow, options: new VisionRenderOptions { Crop = ElementRef.Of(stays) }));
    }

    private static PreviewReflowResult Run(FitTestDeck deck, SlideSizeJson size, SlideResizeMode mode, IReadOnlyList<string>? slides = null, VisionRenderOptions? options = null)
    {
        return PreviewReflowTool.Run(deck.Presentation, size, mode, slides, options, deck.Fonts, default);
    }

    // A narrower slide changes the place or the width of every shape, except of a vertical line near the left edge. The second slide has one of each too.
    private static FitTestDeck Deck(out AutoShape stays, out AutoShape moves)
    {
        var deck = new FitTestDeck();
        deck.Presentation.SetSlideSize(new SlideSize(Length.FromPoints(960), Length.FromPoints(720), SlideSizePreset.Custom));
        (stays, moves) = Fill(deck.Slide);
        Slide second = deck.Presentation.Slides.Add(deck.Presentation.Layouts[^1]);
        second.Shapes.Shapes.Clear();
        _ = Fill(second);
        return deck;
    }

    private static (AutoShape Stays, AutoShape Moves) Fill(Slide slide)
    {
        AutoShape line = slide.Shapes.Shapes.AddAutoShape(PresetShape.Line, FitTestDeck.Bounds(20, 40, 0, 100));
        line.Format.Line = new PowerSharp.Formatting.LineProperties(width: Length.FromPoints(2), fill: PowerSharp.Formatting.Fill.Solid(ColorSpec.FromSrgb(0x20, 0x60, 0xA0)));
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, FitTestDeck.Bounds(840, 40, 100, 100));
        box.Format.Fill = PowerSharp.Formatting.Fill.Solid(ColorSpec.FromSrgb(0x20, 0x60, 0xA0));
        return (line, box);
    }

    private static void AssertError(PreviewReflowResult result, string code, string place)
    {
        Assert.AreEqual(code, result.ErrorCode, result.ErrorMessage);
        Assert.AreEqual(place, result.JsonPointer);
        Assert.IsNotNull(result.ErrorMessage);
        Assert.IsNull(result.Report);
        Assert.IsEmpty(result.Images);
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }
}
