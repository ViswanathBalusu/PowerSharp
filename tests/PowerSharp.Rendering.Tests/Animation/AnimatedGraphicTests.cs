// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>Parts of charts and diagrams at the steps of builds that the library itself makes (RR-ANI-009).</summary>
[TestClass]
[Requirement("RR-ANI-009")]
public sealed class AnimatedGraphicTests
{
    private static readonly EffectPresetKey s_fade = EffectPresets.Resolve(EffectType.Fade);

    [TestMethod]
    public void ChartBySeries_BringsTheGridAndThenOneSeriesAfterAnother()
    {
        using ChartTestDeck deck = NewChart(out Chart chart);
        _ = deck.Slide.GetOrCreateTiming().MainSequence.AddEffects(chart.Frame, ChartBuildKind.Series, s_fade, EffectTrigger.OnClick);
        ScenePage all = deck.Build();
        int texts = ChartTestDeck.Texts(all).Length;

        // The colors of the two series are looked for, wherever their columns are.
        AssertStep(0, first: false, second: false, texts: 0);
        AssertStep(1, first: false, second: false, texts);
        AssertStep(2, first: true, second: false, texts);
        AssertStep(3, first: true, second: true, texts);

        void AssertStep(int step, bool first, bool second, int texts)
        {
            ScenePage page = deck.Build(At(deck.Slide, step));
            using RasterImage image = AnimatedSceneProbe.Draw(page);
            Assert.AreEqual(first, Count(image, 250) > 100, $"step {step}");
            Assert.AreEqual(second, Count(image, 200) > 100, $"step {step}");
            Assert.HasCount(texts, ChartTestDeck.Texts(page), $"step {step}");
        }
    }

    [TestMethod]
    public void ChartAtItsLastStep_LooksAsDeclared()
    {
        using ChartTestDeck deck = NewChart(out Chart chart);
        _ = deck.Slide.GetOrCreateTiming().MainSequence.AddEffects(chart.Frame, ChartBuildKind.SeriesElement, s_fade, EffectTrigger.OnClick);

        Assert.AreEqual(TestSceneEnvironment.Text(deck.Build()), TestSceneEnvironment.Text(deck.Build(At(deck.Slide, 7))));
    }

    [TestMethod]
    public void ChartByCategory_ShowsTheColumnsOfItsCategoriesInTheirPlace()
    {
        using ChartTestDeck deck = NewChart(out Chart chart);
        _ = deck.Slide.GetOrCreateTiming().MainSequence.AddEffects(chart.Frame, ChartBuildKind.Category, s_fade, EffectTrigger.OnClick);
        using RasterImage all = AnimatedSceneProbe.Draw(deck.Build());

        // The heights are 1, 2 and 3 parts, so that the first two categories have half of the area.
        using RasterImage half = AnimatedSceneProbe.Draw(deck.Build(At(deck.Slide, 3)));
        // A blended edge of a column is not counted, which is one row or column of pixels.
        Assert.AreEqual(Count(all, 250) / 2.0, Count(half, 250), Count(all, 250) * 0.01);
        for (int y = 0; y < all.Height; y++)
        {
            for (int x = 0; x < all.Width; x++)
            {
                if (half.At(x, y).Red == 250 && half.At(x, y).Blue == 0)
                {
                    Assert.AreEqual(all.At(x, y), half.At(x, y));
                }
            }
        }
    }

    [TestMethod]
    public void SeriesThatFadesIn_IsDrawnInALayerOverTheRest()
    {
        using ChartTestDeck deck = NewChart(out Chart chart);
        _ = deck.Slide.GetOrCreateTiming().MainSequence.AddEffects(chart.Frame, ChartBuildKind.Series, s_fade, EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromSeconds(1) });

        ScenePage page = deck.Build(At(deck.Slide, 2, 500));

        // Half of the color (250, 0, 0) over white.
        using RasterImage image = AnimatedSceneProbe.Draw(page);
        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.PushLayer));
        Assert.AreEqual(0, Count(image, 250));
        Assert.IsGreaterThan(100, Pixels(image).Count(static pixel => Math.Abs(pixel.Red - 252) <= 1 && Math.Abs(pixel.Blue - 128) <= 2));
    }

    [TestMethod]
    public void DiagramOneByOne_BringsOneNodeAfterAnother()
    {
        using var deck = new SmartArtTestDeck();
        _ = deck.Slide.GetOrCreateTiming().MainSequence.AddEffects(deck.Frame, DiagramBuildKind.One, s_fade, EffectTrigger.OnClick);

        Assert.IsEmpty(Nodes(0));
        Assert.AreEqual("Alpha", Nodes(1).Single());
        Assert.Contains("Alpha", Nodes(2));
        Assert.DoesNotContain("Gamma", Nodes(2));
        Assert.AreEqual(TestSceneEnvironment.Text(deck.Build()), TestSceneEnvironment.Text(deck.Build(At(deck.Slide, SlideTimeline.Compile(deck.Slide).ClickCount))));

        string[] Nodes(int step)
        {
            return [.. AnimatedSceneProbe.Texts(deck.Build(At(deck.Slide, step))).Select(static run => run.Text)];
        }
    }

    private static ChartTestDeck NewChart(out Chart chart)
    {
        var deck = new ChartTestDeck();
        chart = deck.AddColumns(series: 2);
        chart.Series[0].Format.Fill = ChartTestDeck.Solid(250);
        chart.Series[1].Format.Fill = ChartTestDeck.Solid(200);
        return deck;
    }

    private static RenderOptions At(Slide slide, int step, double milliseconds = 60_000)
    {
        return new RenderOptions { AnimationState = SlideTimeline.Compile(slide).Evaluate(new TimelinePosition(step, TimeSpan.FromMilliseconds(milliseconds))) };
    }

    private static IEnumerable<(byte Red, byte Green, byte Blue)> Pixels(RasterImage image)
    {
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                yield return image.At(x, y);
            }
        }
    }

    private static int Count(RasterImage image, byte red)
    {
        return Pixels(image).Count(pixel => pixel == (red, 0, 0));
    }
}
