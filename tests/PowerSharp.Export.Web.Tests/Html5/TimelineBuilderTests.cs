// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json.Nodes;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>The steps, triggers and tracks of slides (T30.15.02, T30.15.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TimelineBuilderTests
{
    private static JsonNode Export(Presentation deck, out WebExportResult result)
    {
        return Html5Deck.ReadData(Html5Deck.Export(deck, null, out result));
    }

    private static string NameOf(Presentation deck, int slide, int shape)
    {
        return string.Create(CultureInfo.InvariantCulture, $"a{slide + 1}-{deck.Slides[slide].Shapes.Shapes[shape].Id}");
    }

    [TestMethod]
    [Requirement("FR-WEB-162")]
    public void Triggers_PutEffectsInStepsWithDelays()
    {
        using Presentation deck = Html5Deck.Create(3);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn, EffectTrigger.AfterPrevious);
        _ = Html5Deck.Add(deck, 0, 1, Html5Deck.s_fadeIn);
        _ = Html5Deck.Add(deck, 0, 2, Html5Deck.s_fadeIn, EffectTrigger.WithPrevious, delay: 200);
        _ = Html5Deck.Add(deck, 0, 1, Html5Deck.s_fadeOut, EffectTrigger.AfterPrevious);

        JsonNode data = Export(deck, out WebExportResult result);
        JsonArray steps = data["slides"]![0]!["steps"]!.AsArray();
        string[] seen = [.. steps.SelectMany(static (step, index) => step!["effects"]!.AsArray().Select(effect =>
            string.Create(CultureInfo.InvariantCulture, $"{index} {effect!["target"]} {effect["class"]} {effect["delayMs"]}+{effect["durationMs"]}")))];
        CollectionAssert.AreEqual(
            (string[])
            [
                "0 " + NameOf(deck, 0, 0) + " entrance 0+500",
                "1 " + NameOf(deck, 0, 1) + " entrance 0+500",
                "1 " + NameOf(deck, 0, 2) + " entrance 200+500",
                "1 " + NameOf(deck, 0, 1) + " exit 700+500",
            ],
            seen,
            string.Join("; ", seen));
        Assert.HasCount(2, steps);
        Assert.AreEqual(0, HtmlDeck.CountOf(result, "PS3011"));
    }

    [TestMethod]
    [Requirement("FR-WEB-163")]
    public void AFlight_MovesFromBelowTheSlide()
    {
        using Presentation deck = Html5Deck.Create(1);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_flyIn);

        JsonNode effect = Html5Deck.EffectOf(Export(deck, out _), 0, 1);

        // The shape is at y = 100; it starts with its top at the lower edge of the slide, which is 540 high.
        string track = Html5Deck.TrackOf(effect, "transform");
        Assert.StartsWith("0:translate(0px, 440px)", track, track);
        Assert.EndsWith("1:translate(0px, 0px)", track, track);
        Assert.AreEqual("0:visible", Html5Deck.TrackOf(effect, "visibility"));
    }

    [TestMethod]
    [Requirement("FR-WEB-166")]
    public void AShapeThatIsClicked_IsATriggerWithAButton()
    {
        using Presentation deck = Html5Deck.Create(2);
        Slide slide = deck.Slides[0];
        slide.Shapes.Shapes[0].Name = "Open <b>";
        InteractiveSequence sequence = slide.GetOrCreateTiming().AddInteractiveSequence(slide.Shapes.Shapes[0]);
        _ = sequence.AddEffect(slide.Shapes.Shapes[1], Html5Deck.s_fadeIn, EffectTrigger.OnClick);
        _ = sequence.AddEffect(slide.Shapes.Shapes[1], Html5Deck.s_fadeOut, EffectTrigger.OnClick);

        string page = Html5Deck.Export(deck);
        JsonArray triggers = Html5Deck.ReadData(page)["slides"]![0]!["triggers"]!.AsArray();

        string id = "a1-t" + slide.Shapes.Shapes[0].Id.ToString(CultureInfo.InvariantCulture);
        CollectionAssert.AreEqual((string[])[id + " entrance", id + " exit"], triggers.Select(static item => item!["target"] + " " + item["effects"]![0]!["class"]).ToArray());
        string button = System.Text.RegularExpressions.Regex.Match(page, "<button[^>]*ps-trigger[^>]*>").Value;
        foreach (string attribute in (string[])["type=\"button\"", "id=\"" + id + "\"", "aria-label=\"Open &lt;b&gt;\"", " hidden"])
        {
            Assert.Contains(attribute, button);
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-167")]
    public void AfterEffects_HideOrDimTheTarget()
    {
        using Presentation deck = Html5Deck.Create(3);
        Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn).AfterAnimation = AfterAnimation.HideAfterAnimation;
        Html5Deck.Add(deck, 0, 1, Html5Deck.s_fadeIn).AfterAnimation = AfterAnimation.HideOnNextClick;
        Html5Deck.Add(deck, 0, 2, Html5Deck.s_fadeIn).AfterAnimation = AfterAnimation.Dim(ColorSpec.FromSrgb(1, 2, 3));
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_spin);

        JsonNode data = Export(deck, out _);
        Assert.AreEqual("hide", Html5Deck.EffectOf(data, 0, 1)["after"]!.GetValue<string>());
        Assert.IsNull(Html5Deck.EffectOf(data, 0, 2)["after"]);
        JsonNode[] third = [.. data["slides"]![0]!["steps"]![3]!["effects"]!.AsArray()!];
        Assert.IsTrue(third.Any(effect => effect["target"]!.GetValue<string>() == NameOf(deck, 0, 1) && Html5Deck.TrackOf(effect, "visibility") == "0:hidden"), data.ToJsonString());
        JsonNode[] fourth = [.. data["slides"]![0]!["steps"]![4]!["effects"]!.AsArray()!];
        Assert.IsTrue(fourth.Any(static effect => Html5Deck.TrackOf(effect, "fill").Contains("rgb(1, 2, 3)", StringComparison.Ordinal) || Html5Deck.TrackOf(effect, "fill").Contains("#010203", StringComparison.Ordinal)), data.ToJsonString());
    }

    [TestMethod]
    [Requirement("FR-WEB-167")]
    public void Repeats_AreInTheTracks_AndEndlessOnesInThePlayer()
    {
        using Presentation deck = Html5Deck.Create(2);
        AnimationEffect twice = Html5Deck.Add(deck, 0, 0, Html5Deck.s_spin, ms: 1000);
        twice.Timing.Repeat = EffectRepeat.Count(2);
        twice.Timing.AutoReverse = true;
        AnimationEffect endless = Html5Deck.Add(deck, 0, 1, Html5Deck.s_spin, ms: 1000);
        endless.Timing.Repeat = EffectRepeat.UntilEndOfSlide;

        JsonNode data = Export(deck, out _);
        JsonNode first = Html5Deck.EffectOf(data, 0, 1);
        Assert.AreEqual("2 True 4000", string.Create(CultureInfo.InvariantCulture, $"{first["repeat"]} {first["autoReverse"]!.GetValue<bool>()} {first["durationMs"]}"));
        Assert.Contains("rotate(360deg)", Html5Deck.TrackOf(first, "transform"));
        JsonNode second = Html5Deck.EffectOf(data, 0, 2);
        Assert.IsNull(second["repeat"]);
        Assert.AreEqual("1000", second["durationMs"]!.ToJsonString());
    }

    [TestMethod]
    [Requirement("FR-WEB-165")]
    public void ATextByLetters_HasALayerForEach()
    {
        using Presentation deck = HtmlDeck.Create(["ABD"]);
        _ = deck.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(deck.Slides[0].Shapes.Shapes[0], Html5Deck.s_fadeIn, EffectTrigger.OnClick, new EffectOptions
        {
            Duration = TimeSpan.FromMilliseconds(500),
            TextIteration = new TextIteration(IterationUnit.Letter, false, Ratio.FromPercent(10)),
        });

        string page = Html5Deck.Export(deck);
        JsonNode[] effects = [.. Html5Deck.ReadData(page)["slides"]![0]!["steps"]![1]!["effects"]!.AsArray()!];
        string name = NameOf(deck, 0, 0);
        CollectionAssert.IsSubsetOf((string[])[name + "-t0-1 0", name + "-t1-1 50", name + "-t2-1 100"], effects.Select(static effect => effect["target"] + " " + effect["delayMs"]).ToArray());
        Assert.Contains("data-layer=\"" + name + "-t1-1\"", page);
    }

    // FR-WEB-164: what a page cannot show is a fade, and the export says which effects those are.
    [TestMethod]
    [Requirement("FR-WEB-164")]
    [DataRow(EffectType.Dissolve, true)]
    [DataRow(EffectType.RandomBars, true)]
    [DataRow(EffectType.Wipe, false)]
    [DataRow(EffectType.Box, false)]
    [DataRow(EffectType.Wheel, false)]
    [DataRow(EffectType.GrowAndTurn, false)]
    public void AFilterWithoutAPath_IsAFade(EffectType type, bool fallsBack)
    {
        using Presentation deck = Html5Deck.Create(1);
        _ = Html5Deck.Add(deck, 0, 0, EffectPresets.Resolve(type, effectClass: EffectClass.Entrance));

        JsonNode effect = Html5Deck.EffectOf(Export(deck, out WebExportResult result), 0, 1);

        Assert.AreEqual(fallsBack ? 1 : 0, HtmlDeck.CountOf(result, "PS3011"));
        if (fallsBack)
        {
            Assert.AreEqual("0:0 1:1", Html5Deck.TrackOf(effect, "opacity"));
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-168")]
    [Requirement("FR-WEB-183")]
    public void ATransitionWithoutACounterpart_IsAFade()
    {
        using Presentation deck = Html5Deck.Create(1, 1);
        deck.Slides[0].GetOrCreateTransition().Set(TransitionKind.Morph);
        deck.Slides[1].GetOrCreateTransition().Set(TransitionKind.Vortex);

        JsonNode data = Export(deck, out WebExportResult result);

        Assert.AreEqual("fade fade", data["slides"]![0]!["transition"]!["type"] + " " + data["slides"]![1]!["transition"]!["type"]);
        Assert.AreEqual(2, HtmlDeck.CountOf(result, "PS3012"));
    }

    // RR-WEB-002: at any time the tracks have the values of the engine.
    [TestMethod]
    [Requirement("RR-WEB-002")]
    [DataRow(EffectType.Fly, EffectClass.Entrance)]
    [DataRow(EffectType.Bounce, EffectClass.Entrance)]
    [DataRow(EffectType.Boomerang, EffectClass.Entrance)]
    [DataRow(EffectType.Teeter, EffectClass.Emphasis)]
    [DataRow(EffectType.PathHeart, EffectClass.MotionPath)]
    public void Tracks_HaveTheValuesOfTheEngine(EffectType type, EffectClass effectClass)
    {
        using Presentation deck = Html5Deck.Create(1);
        _ = Html5Deck.Add(deck, 0, 0, EffectPresets.Resolve(type, effectClass: effectClass), ms: 1000);
        JsonNode effect = Html5Deck.EffectOf(Export(deck, out _), 0, 1);
        double length = effect["durationMs"]!.GetValue<double>();
        var frames = effect["tracks"]!.AsArray().Single(static track => track!["property"]!.GetValue<string>() == "transform")!["keyframes"]!.AsArray()
            .Select(static frame => (T: frame!["t"]!.GetValue<double>(), Numbers: Numbers(frame["v"]!.GetValue<string>()))).ToList();
        var timeline = SlideTimeline.Compile(deck.Slides[0]);
        uint shape = deck.Slides[0].Shapes.Shapes[0].Id;

        // The frames of a page at 60 Hz.
        for (int i = 1; i * 1000 / 60.0 < length; i++)
        {
            double t = i * 1000 / 60.0 / length;
            int next = frames.FindIndex(frame => frame.T >= t);
            double part = (t - frames[next - 1].T) / (frames[next].T - frames[next - 1].T);
            double[] shown = [.. frames[next].Numbers.Select((value, k) => frames[next - 1].Numbers[k] + (part * (value - frames[next - 1].Numbers[k])))];
            AnimatedState state = timeline.Evaluate(new TimelinePosition(1, TimeSpan.FromMilliseconds(t * length))).Shapes[shape];
            bool isFull = shown.Length > 2;

            // The middle of the shape is at (150, 130).
            Assert.AreEqual(state.Offset.X * 960, shown[0] - (isFull ? 150 : 0), 1, $"x at {t}");
            Assert.AreEqual(state.Offset.Y * 540, shown[1] - (isFull ? 130 : 0), 1, $"y at {t}");
            Assert.AreEqual(state.Rotation.Degrees, isFull ? shown[2] : 0, 1, $"turn at {t}");
            Assert.AreEqual(state.ScaleX, isFull ? shown[3] : 1, 0.03, $"width at {t}");
        }
    }

    private static double[] Numbers(string transform)
    {
        return [.. System.Text.RegularExpressions.Regex.Matches(transform, "-?[0-9.]+(?=px|deg|[,)])").Select(static match => double.Parse(match.Value, CultureInfo.InvariantCulture))];
    }
}
