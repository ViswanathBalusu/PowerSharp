// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>The scenes that the layout rules read (T24.21.03, FR-SCN-524).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-524")]
[Requirement("FR-AIX-051")]
public sealed class SceneLintContextTests
{
    [TestMethod]
    public void Psl3820_ReportsTheOverflowOfTheMetrics()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("aaaaaaaaaaaaaaa aaaaaaaaaaaaaaa", width: 200, height: 24);

        LintFinding finding = deck.Findings("PSL3820").Single();
        TextMetrics text = Metrics(deck, box).Text!;

        Assert.AreEqual((double)text.OverflowPoints, Value(finding, "points"), 0.05);
        Assert.AreEqual(text.OverflowLines, Value(finding, "lines"));
    }

    [TestMethod]
    public void Psl3821_ReportsTheBoundsOfTheMetrics()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("a", x: -30, width: 200);

        LintFinding finding = deck.Findings("PSL3821").Single();

        Assert.AreEqual(-Metrics(deck, box).GeometryBounds.Left, Value(finding, "points"), 0.05);
        Assert.IsTrue(deck.Measurement.MeasureSlide(deck.Slide, default).TryFind(ElementRef.Of(box), out ElementMeasurement? measured));
        Assert.AreEqual((double)Metrics(deck, box).OffPageFraction, measured.OffPageFraction);
        Assert.AreEqual(Metrics(deck, box).VisualBounds, measured.VisualBounds);
    }

    /// <summary>All rules of a run read one scene of each slide and one session.</summary>
    [TestMethod]
    public void ARun_BuildsEachSlideOnce()
    {
        using var deck = new LayoutLintDeck();
        _ = deck.Box("aaaaaaaaaaaaaaa aaaaaaaaaaaaaaa");
        Slide second = deck.Presentation.Slides.Add(deck.Slide.Layout!);
        _ = second.Shapes.Shapes.AddTextBox(FitTestDeck.Bounds(-20, 50, 100, 20), "aaaa");
        DeckLinter linter = new(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(deck.Measurement)).Build());

        LintReport report = linter.Lint(deck.Presentation);

        Assert.IsTrue(report.Findings.Any(static finding => finding.RuleId == "PSL3820"));
        Assert.AreEqual(2, deck.Measurement.Scenes.BuiltPages);
        Assert.AreEqual(1, deck.Measurement.Scenes.Sessions);

        _ = linter.Lint(deck.Presentation);
        Assert.AreEqual(2, deck.Measurement.Scenes.BuiltPages);
    }

    [TestMethod]
    public void AnEdit_ForgetsTheEditedSlideOnly()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("aaaa");
        Slide other = deck.Presentation.Slides.Add(deck.Slide.Layout!);
        SceneLintContext scenes = deck.Measurement.Scenes;
        SceneLintSlide edited = scenes.GetSlide(deck.Slide, default);
        SceneLintSlide kept = scenes.GetSlide(other, default);

        box.Name = "Other";

        Assert.AreSame(kept, scenes.GetSlide(other, default));
        Assert.AreNotSame(edited, scenes.GetSlide(deck.Slide, default));
        Assert.AreEqual(3, scenes.BuiltPages);
    }

    /// <summary>A picture in a group that is drawn at twice its size has half of the resolution that its own frame says. The half of the image that is cropped away does not count.</summary>
    [TestMethod]
    [Requirement("FR-IMG-682")]
    public void APicture_IsMeasuredAsLargeAsItIsDrawn()
    {
        using var deck = new CompressionDeck();
        PictureFrame frame = deck.Picture(deck.Add(CompressionDeck.Png(400, 200)), CompressionDeck.Inch, CompressionDeck.Inch, new RelativeRect(Ratio.FromPercent(50), Ratio.Zero, Ratio.Zero, Ratio.Zero));
        Slide slide = Stretch(frame, 2 * CompressionDeck.Inch, 2 * CompressionDeck.Inch);
        using var measurement = new LayoutMeasurement();

        PictureMeasurement picture = measurement.Scenes.GetSlide(slide, default).Pictures[ElementRef.Of(frame)];

        Assert.AreEqual(144, picture.Destination.Width, 0.01);
        Assert.AreEqual(144, picture.Destination.Height, 0.01);
        Assert.AreEqual((200, 200), (picture.SourcePixelWidth, picture.SourcePixelHeight));
        StringAssert.Contains(Findings(deck, measurement, "PSL3827").Single().Message, "100 pixels per inch", System.StringComparison.Ordinal);
        Assert.IsEmpty(Findings(deck, null, "PSL3827"));
    }

    /// <summary>A crop cannot make up for a group that is wider than its content, so none is suggested.</summary>
    [TestMethod]
    [Requirement("FR-IMG-682")]
    public void APictureThatItsGroupDistorts_HasNoCropAsItsFix()
    {
        using var deck = new CompressionDeck();
        PictureFrame frame = deck.Picture(deck.Add(CompressionDeck.Png(400, 400)), CompressionDeck.Inch, CompressionDeck.Inch);
        _ = Stretch(frame, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        using var measurement = new LayoutMeasurement();

        LintFinding finding = Findings(deck, measurement, "PSL3826").Single();

        StringAssert.Contains(finding.Message, "100 percent", System.StringComparison.Ordinal);
        Assert.IsEmpty(finding.SuggestedOps);
    }

    // Puts a picture into a group with a shape of the same frame and gives the group another size, which scales what is in it.
    private static Slide Stretch(PictureFrame frame, long width, long height)
    {
        Slide slide = frame.FindAncestor<Slide>()!;
        AutoShape other = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, frame.GetSlideBounds(BoundsKind.Frame));
        GroupShape group = slide.Shapes.Group([frame, other]);
        group.DeclaredGroupTransform = group.DeclaredGroupTransform! with { Extent = new Size2D(new Length(width), new Length(height)) };
        return slide;
    }

    private static double Value(LintFinding finding, string name)
    {
        return finding.Values.Single(value => value.Name == name).Number!.Value;
    }

    private static ElementMetrics Metrics(LayoutLintDeck deck, Shape shape)
    {
        return deck.Measurement.Scenes.GetSlide(deck.Slide, default).Metrics.Find(ElementRef.Of(shape))!;
    }

    private static LintFinding[] Findings(CompressionDeck deck, LayoutMeasurement? measurement, string rule)
    {
        LintRuleRegistry registry = new LintRuleRegistryBuilder().Add(new RenderingLintModule(measurement)).Build();
        return [.. new DeckLinter(registry).Lint(deck.Presentation).Findings.Where(finding => finding.RuleId == rule)];
    }
}
