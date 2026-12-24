// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The performance rules PSL3501 to PSL3503 (T35.18.01 to T35.18.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-NFR-015")]
public sealed class PerformanceRulesTests
{
    private static readonly Rect2D s_box = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(1), Length.FromInches(1));

    [TestMethod]
    [Requirement("FR-NFR-300")]
    public void Psl3501_ManyShapes_AreReportedWithTheMeasuredValues()
    {
        using Presentation deck = NewDeck();
        ShapeTree tree = deck.Slides[0].Shapes;
        for (int i = 0; i < 2_000; i++)
        {
            _ = tree.Shapes.AddAutoShape(PresetShape.Rectangle, s_box);
        }

        Assert.IsEmpty(Run(deck, "PSL3501"));

        // Members of a group count, and so does the group. A hidden shape does not.
        tree.Shapes.AddAutoShape(PresetShape.Rectangle, s_box).IsHidden = true;
        Assert.IsEmpty(Run(deck, "PSL3501"));
        _ = tree.Group([tree.Shapes[0], tree.Shapes[1]]);

        LintFinding finding = Assert.ContainsSingle(Run(deck, "PSL3501"));
        Assert.AreEqual(ElementRef.Of(deck.Slides[0]), finding.Ref);
        Assert.AreEqual(2_001, Number(finding, "shapes"));
        Assert.AreEqual(8_000, Number(finding, "pathPoints"));
        Assert.AreEqual(0, Number(finding, "largeEffects"));
        Assert.Contains("2001", finding.Message.Replace(",", string.Empty, StringComparison.Ordinal));
        Assert.IsEmpty(finding.SuggestedOps);
    }

    [TestMethod]
    [Requirement("FR-NFR-300")]
    public void Psl3501_ALongPath_IsReported()
    {
        using Presentation deck = NewDeck();
        AutoShape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, s_box);
        GeometryPoint point = new(GeometryValue.Of(1), GeometryValue.Of(2));
        var commands = new List<PathCommand> { new MoveToCommand(point), new CubicBezierToCommand(point, point, point), new QuadraticBezierToCommand(point, point) };
        commands.AddRange(Enumerable.Repeat(new LineToCommand(point), 94));
        shape.Geometry = new CustomGeometry([], [], [], [], null, [new GeometryPath(100, 100, PathFillMode.Normal, true, true, commands)]);
        LintOptions options = Only("PSL3501", ("maxPathPoints", 99));

        LintFinding finding = Assert.ContainsSingle(new DeckLinter().Lint(deck, options).Findings);

        Assert.AreEqual(100, Number(finding, "pathPoints"));
        Assert.IsEmpty(Run(deck, "PSL3501"));
        Assert.IsEmpty(new DeckLinter().Lint(deck, Only("PSL3501", ("maxPathPoints", 100))).Findings);
    }

    [TestMethod]
    [Requirement("FR-NFR-300")]
    public void Psl3501_EffectsWithALargeRadius_AreReported()
    {
        using Presentation deck = NewDeck();
        for (int i = 0; i < 21; i++)
        {
            AutoShape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, s_box);
            shape.Format.Effects = new EffectList { Blur = new Blur(Length.FromPoints(20)), SoftEdge = new SoftEdge(Length.FromPoints(i == 0 ? 20 : 21)) };
        }

        Assert.IsEmpty(Run(deck, "PSL3501"));
        ((AutoShape)deck.Slides[0].Shapes.Shapes[0]).Format.Effects = new EffectList { Blur = new Blur(Length.FromPoints(30)) };

        Assert.AreEqual(21, Number(Assert.ContainsSingle(Run(deck, "PSL3501")), "largeEffects"));
    }

    [TestMethod]
    [Requirement("FR-NFR-301")]
    public void Psl3502_APictureWithFarTooManyPixels_IsReportedWithItsResolution()
    {
        using Presentation deck = NewDeck();
        PictureFrame picture = AddPicture(deck, 4_000, 2_000, 4);

        LintFinding finding = Assert.ContainsSingle(Run(deck, "PSL3502"));

        Assert.AreEqual(ElementRef.Of(picture), finding.Ref);
        Assert.AreEqual(1_000, Number(finding, "dpi"));
        Assert.AreEqual(8, Number(finding, "megapixels"));
        Assert.AreEqual(ElementRef.Of(picture).ToString(), ((CompressImagesOperation)finding.SuggestedOps.Single()).Scope!.Single());

        // Half of the width is cropped away, so the visible half is shown at half the resolution.
        picture.Fill = picture.Fill with { SourceRect = new RelativeRect(new Ratio(25_000), Ratio.Zero, new Ratio(25_000), Ratio.Zero) };
        Assert.IsEmpty(Run(deck, "PSL3502"));
    }

    [TestMethod]
    [Requirement("FR-NFR-301")]
    [DataRow(4_000, 2_000, 8, DisplayName = "500 DPI")]
    [DataRow(2_000, 1_900, 1, DisplayName = "3.8 megapixels")]
    public void Psl3502_AnOrdinaryPicture_IsNotReported(int width, int height, int inches)
    {
        using Presentation deck = NewDeck();
        _ = AddPicture(deck, width, height, inches);

        Assert.IsEmpty(Run(deck, "PSL3502"));
    }

    [TestMethod]
    [Requirement("FR-NFR-302")]
    public void Psl3503_ALargeDeck_IsReported()
    {
        using Presentation deck = NewDeck();
        AddNoise(deck, 1_500_000, 1);
        Assert.IsEmpty(Run(deck, "PSL3503"));

        LintFinding finding = Assert.ContainsSingle(new DeckLinter().Lint(deck, Only("PSL3503", ("maxFileMegabytes", 1))).Findings);

        Assert.AreEqual(ElementRef.Deck, finding.Ref);
        Assert.AreEqual(1.5, Number(finding, "imageMegabytes"));
        Assert.AreEqual(0, Number(finding, "mediaMegabytes"));
        Assert.AreEqual(1.5, Number(finding, "fileMegabytes"), 0.1);
    }

    [TestMethod]
    [Requirement("FR-NFR-302")]
    public void Psl3503_MuchMedia_IsReported()
    {
        using Presentation deck = MediaOps.Deck();
        byte[] film = Noise(700_000, 2);
        _ = deck.Slides[0].Shapes.Shapes.AddVideo(film, s_box, "video/mp4");
        Assert.IsEmpty(Run(deck, "PSL3503"));

        LintFinding finding = Assert.ContainsSingle(new DeckLinter().Lint(deck, Only("PSL3503", ("maxMediaMegabytes", 0.5))).Findings);

        Assert.AreEqual(0.7, Number(finding, "mediaMegabytes"));
    }

    [TestMethod]
    [Requirement("FR-NFR-302")]
    public void DeckSizeEstimate_IsWithinFivePercentOfTheSavedFile()
    {
        using Presentation created = NewDeck();
        AddNoise(created, 800_000, 3);
        for (int i = 0; i < 30; i++)
        {
            Slide slide = created.Slides.Add(created.Masters[0].Layouts[1]);
            _ = slide.Shapes.Shapes.AddTextBox(s_box, "Some text on slide " + i + " about the plan of the year and its costs.");
        }

        byte[] file = Check(created);

        using Presentation loaded = ObjectDecks.Load(file);
        _ = Check(loaded);
        loaded.Slides.RemoveAt(5);
        _ = loaded.Slides.Add(loaded.Masters[0].Layouts[1]);
        AddNoise(loaded, 300_000, 4);
        _ = Check(loaded);

        // The first slide has the first picture.
        loaded.Slides.RemoveAt(0);
        _ = Check(loaded);

        using Presentation film = MediaOps.Deck();
        _ = film.Slides[0].Shapes.Shapes.AddVideo(Noise(500_000, 5), s_box, "video/mp4");
        _ = Check(film);

        static byte[] Check(Presentation deck)
        {
            long estimate = DeckSizeEstimate.Of(deck).FileBytes;
            byte[] saved = ObjectDecks.Save(deck);
            Assert.AreEqual(1, estimate / (double)saved.Length, 0.05, "Estimated " + estimate + ", saved " + saved.Length);
            return saved;
        }
    }

    private static Presentation NewDeck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        slide.Shapes.Shapes.Clear();
        return presentation;
    }

    private static PictureFrame AddPicture(Presentation deck, int width, int height, int inches)
    {
        PictureFrame picture = deck.Slides[0].Shapes.Shapes.AddPicture(deck.Images.Add(PictureDeck.Png(width, height)).Reference);
        picture.Transform = new DeclaredTransform(default(Point2D), new Size2D(Length.FromInches(inches), Length.FromInches(inches * (double)height / width)), null, null, null);
        return picture;
    }

    private static void AddNoise(Presentation deck, int bytes, int seed)
    {
        byte[] image = [.. PictureDeck.Png(100, 100), .. Noise(bytes, seed)];
        _ = deck.Slides[^1].Shapes.Shapes.AddPicture(deck.Images.Add(image).Reference);
    }

    // Data that no compression makes smaller.
    private static byte[] Noise(int bytes, int seed)
    {
        byte[] data = new byte[bytes];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static LintOptions Only(string rule, params (string Name, double Value)[] thresholds)
    {
        return new LintOptions { OnlyEnabledRules = true }.WithRule(rule, new LintRuleSettings { Enabled = true, Thresholds = thresholds.ToDictionary(static item => item.Name, static item => item.Value) });
    }

    private static IReadOnlyList<LintFinding> Run(Presentation deck, string rule)
    {
        return new DeckLinter().Lint(deck, Only(rule)).Findings;
    }

    private static double Number(LintFinding finding, string name)
    {
        return finding.Values.Single(value => value.Name == name).Number!.Value;
    }
}
