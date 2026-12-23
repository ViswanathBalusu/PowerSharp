// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Why a shape looks as it does (T20.18.08, FR-ANI-428).</summary>
[TestClass]
public sealed class ExplainTests
{
    private static AnimationExplanation Explain(string effects, int step, double time)
    {
        AnimationExplanation explanation = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(effects))).Explain(TimelineDeck.Box, new TimelinePosition(step, TimeSpan.FromMilliseconds(time)));
        Validate(explanation);
        return explanation;
    }

    private static void Validate(AnimationExplanation explanation)
    {
        Assert.IsTrue(AgentSchemas.TryGetText("animation-explanation", out string? schema));
        using var document = JsonDocument.Parse(explanation.ToJson());
        Assert.AreEqual(string.Empty, string.Join("; ", JsonSchemaValidator.Create(JsonElement.Parse(schema)).Validate(document.RootElement).Violations));
    }

    [TestMethod]
    public void HiddenBeforeItsEntrance()
    {
        AnimationExplanation explanation = Explain(TimelineDeck.FadeIn(10), 0, 0);

        Assert.IsTrue(explanation.IsAnimated);
        Assert.IsFalse(explanation.IsVisible);
        Assert.IsEmpty(explanation.Behaviors);
        InitialStateExplanation initial = explanation.InitialStates.Single();
        Assert.AreEqual((AnimatedPart.Shape, false, InitialVisibilityRule.HiddenBeforeEntrance), (initial.Part, initial.IsVisible, initial.Rule));
        Assert.IsNotNull(initial.TimeNodeId);
        StringAssert.Contains(initial.Effect!.ToString(), "10");
    }

    [TestMethod]
    public void Moved()
    {
        AnimationExplanation explanation = Explain(TimelineDeck.Effect(10, TimelineDeck.Move(1000), "emph", 0, delay: 100), 1, 350);

        BehaviorExplanation move = explanation.Behaviors.Single();
        Assert.AreEqual((0, 1, true, TimeNodeFill.Hold), (move.CompositionStep, move.BeginStep, move.IsRunning, move.Fill));
        Assert.AreEqual((TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(1100)), (move.Begin, move.End!.Value));
        Assert.AreEqual(0.25, move.Progress, 1e-12);
        AnimatedValueChange change = move.Changes.Single();
        Assert.AreEqual(("offset", "0, 0"), (change.Property, change.Before));
        StringAssert.StartsWith(change.After, "0.1");
        Assert.AreEqual(InitialVisibilityRule.NotChanged, explanation.InitialStates.Single().Rule);
    }

    [TestMethod]
    public void FadedOut()
    {
        AnimationExplanation explanation = Explain(TimelineDeck.FadeOut(10, 500), 1, 5000);

        Assert.IsFalse(explanation.IsVisible);
        BehaviorExplanation hide = explanation.Behaviors.Single();
        Assert.AreEqual((false, "visible", "true", "false"), (hide.IsRunning, hide.Changes.Single().Property, hide.Changes.Single().Before, hide.Changes.Single().After));
        Assert.AreEqual(TimeSpan.FromMilliseconds(499), hide.Begin);
        Assert.AreEqual(InitialVisibilityRule.VisibleBeforeExit, explanation.InitialStates.Single().Rule);
    }

    [TestMethod]
    public void Dimmed()
    {
        string dim = "<p:animClr clrSpc=\"rgb\"><p:cBhvr><p:cTn dur=\"1\" fill=\"hold\" display=\"0\" masterRel=\"nextClick\" afterEffect=\"1\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>ppt_c</p:attrName></p:attrNameLst></p:cBhvr>"
            + "<p:to><a:srgbClr val=\"808080\"/></p:to></p:animClr>";
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(
            TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Visibility("visible") + TimelineDeck.Filter("fade", 500), subNodes: dim)),
            TimelineDeck.Click(TimelineDeck.FadeIn(11, shape: TimelineDeck.Button))));

        Assert.IsNull(timeline.At(1, 5000).Colors);
        AnimationExplanation explanation = timeline.Explain(TimelineDeck.Box, new TimelinePosition(2, TimeSpan.FromSeconds(1)));
        Validate(explanation);
        BehaviorExplanation last = explanation.Behaviors[^1];
        Assert.AreEqual(("dimColor", null, "#808080FF"), (last.Changes.Single().Property, last.Changes.Single().Before, last.Changes.Single().After));
        Assert.AreEqual(2, last.BeginStep);
        StringAssert.Contains(last.Effect!.ToString(), "10");
        Assert.AreEqual(1, explanation.Behaviors[0].CompositionStep + 1);
    }

    [TestMethod]
    public void ShapeWithoutEffects_SaysSo()
    {
        AnimationExplanation explanation = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10)))).Explain(TimelineDeck.Button, default);

        Validate(explanation);
        Assert.AreEqual((false, true, 0, 0), (explanation.IsAnimated, explanation.IsVisible, explanation.InitialStates.Count, explanation.Behaviors.Count));
    }

    [TestMethod]
    public void ToJson_IsStable()
    {
        const string Expected = "{\"shapeId\":2,\"step\":0,\"offset\":\"00:00:00\",\"isAnimated\":true,\"isVisible\":true,\"initialStates\":[{\"part\":\"Shape\",\"textStart\":null,\"textLength\":null,\"isVisible\":true,\"rule\":\"NotChanged\",\"timeNodeId\":null,\"effect\":null}],\"behaviors\":[]}";

        Assert.AreEqual(Expected, Explain(TimelineDeck.Effect(10, TimelineDeck.Move(100), "emph", 0), 0, 0).ToJson());
    }
}
