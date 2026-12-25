// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>Vision renders draw their marks with the overlay hook and take their boxes from the scene metrics (T24.21.07, FR-SCN-525).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-525")]
[Requirement("FR-AIX-060")]
public sealed class VisionOverlayContractTests
{
    /// <summary>The box of a mark has the pixels that the visual bounds touch, line and shadow included, at the scale of the image, also in a crop.</summary>
    [TestMethod]
    [DataRow(null)]
    [DataRow(640)]
    [DataRow(-1)]
    public void Bounds_AreThoseOfTheMetricsTimesTheScale(int? longEdge)
    {
        using TestSceneEnvironment scene = Deck();
        ScenePage page = scene.BuildSlide(0);
        var options = new VisionRenderOptions();
        options = longEdge switch
        {
            null => options,
            < 0 => options with { Crop = page.Metrics.Elements[1].Ref },
            { } edge => options with { MaxLongEdge = edge },
        };

        VisionImage image = scene.Render(options);

        double down = image.Height / (double)image.Region.Height;
        Assert.IsNotEmpty(image.Marks.Entries);
        foreach (MarkMapEntry entry in image.Marks.Entries)
        {
            RectangleF bounds = page.Metrics.Find(entry.Ref)!.VisualBounds;

            // The bounds are whole pixels around the exact ones.
            Assert.AreEqual((bounds.Left - image.Region.X) * image.Scale, entry.Bounds.X + 0.5, 0.51, entry.Ref.ToString());
            Assert.AreEqual((bounds.Top - image.Region.Y) * down, entry.Bounds.Y + 0.5, 0.51, entry.Ref.ToString());
            Assert.AreEqual((bounds.Right - image.Region.X) * image.Scale, entry.Bounds.Right - 0.5, 0.51, entry.Ref.ToString());
            Assert.AreEqual((bounds.Bottom - image.Region.Y) * down, entry.Bounds.Bottom - 0.5, 0.51, entry.Ref.ToString());
        }
    }

    /// <summary>The page has the commands it has without marks, and after them one isolated layer in an artifact, which holds all of the marks.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Marks_AreInTheLayerOfTheOverlayOnly(bool hasOutlines)
    {
        using TestSceneEnvironment scene = Deck();
        var overlay = new MarkOverlay(null);
        using RenderSession plain = scene.NewSession();
        using RenderSession marked = scene.NewSession(new RenderOptions { Overlay = overlay });
        Slide slide = scene.Presentation.Slides[0];
        var page = new PageRef(ScenePageKind.Slide, 0, ElementRef.Of(slide));
        var options = new VisionRenderOptions { MarkOutlines = hasOutlines };

        ScenePage without = plain.BuildPage(page);
        (ScenePage with, _, IReadOnlyList<MarkMapEntry> entries) = VisionRenderer.BuildPage(marked, slide, page, options, overlay, default);

        Assert.IsTrue(entries.All(static entry => entry.Badge is not null));
        Opcode[] content = [.. without.DisplayList.Commands.ToArray().Select(static command => command.Opcode)];
        Opcode[] all = [.. with.DisplayList.Commands.ToArray().Select(static command => command.Opcode)];
        CollectionAssert.AreEqual(content, all[..content.Length]);
        CollectionAssert.AreEqual(new[] { Opcode.BeginArtifact, Opcode.PushLayer, Opcode.DrawList, Opcode.PopLayer, Opcode.EndArtifact }, all[content.Length..]);
        string text = TestSceneEnvironment.Text(with);
        foreach (string line in TestSceneEnvironment.Text(without).Split('\n').Where(static line => line.Length > 0))
        {
            StringAssert.Contains(text, line, StringComparison.Ordinal);
        }

        Assert.AreEqual(MetricsSerializer.ToText(without.Metrics), MetricsSerializer.ToText(with.Metrics));
    }

    /// <summary>The parts of a chart are placed by the metrics of the chart, so they are where an animation has moved it.</summary>
    [TestMethod]
    public void ThePartsOfAChart_AreWhereItsMetricsAre()
    {
        using var deck = new ChartTestDeck();
        ChartFrame frame = deck.Slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Text.FitTestDeck.Bounds(100, 50, 400, 300), new NewChartData([new("First", [1, 2, 3])]));
        using var session = RenderSession.Create(deck.Presentation, null, deck.Fonts);
        SceneMetrics metrics = session.BuildPage(new PageRef(ScenePageKind.Slide, 0, ElementRef.Of(deck.Slide))).Metrics;
        ElementMetrics chart = metrics.Find(ElementRef.Of(frame))!;
        var moved = new SceneMetrics([chart with { VisualBounds = new RectangleF(300, 150, 200, 150) }], new SizeF(960, 540));

        ChartPart[] parts = [.. ChartMarkProvider.Find(deck.Slide, metrics, session, 24, default)];
        ChartPart[] after = [.. ChartMarkProvider.Find(deck.Slide, moved, session, 24, default)];

        Assert.IsNotEmpty(parts);
        Assert.HasCount(parts.Length, after);
        for (int i = 0; i < parts.Length; i++)
        {
            Assert.AreEqual(300 + ((parts[i].Bounds.X - 100) / 2), after[i].Bounds.X, 0.01);
            Assert.AreEqual(150 + ((parts[i].Bounds.Y - 50) / 2), after[i].Bounds.Y, 0.01);
            Assert.AreEqual(parts[i].Bounds.Width / 2, after[i].Bounds.Width, 0.01);
            Assert.AreEqual(parts[i].Bounds.Height / 2, after[i].Bounds.Height, 0.01);
        }
    }

    // A box with a wide line, one with a shadow, and one that is turned.
    private static TestSceneEnvironment Deck()
    {
        var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        AutoShape line = VisionScene.AddBox(slide, "line", 50, 60, 200, 100);
        line.Format.Line = new Formatting.LineProperties(fill: Formatting.Fill.Solid(Primitives.Colors.ColorSpec.FromSrgb(0, 0, 0)), width: Primitives.Length.FromPoints(12));
        _ = VisionScene.AddBox(slide, "plain", 400.3, 100.7, 150, 80, 0, 128, 0);
        AutoShape turned = VisionScene.AddBox(slide, "turned", 600, 300, 200, 60, 0, 0, 255);
        turned.Transform = turned.Transform! with { Rotation = Primitives.Angle.FromDegrees(30) };
        return scene;
    }
}
