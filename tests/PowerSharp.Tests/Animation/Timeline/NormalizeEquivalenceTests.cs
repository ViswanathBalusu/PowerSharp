// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary><see cref="SlideTiming.Normalize"/> changes the structure of a timing and not what a viewer sees (T20.19.07, FR-ANI-153).</summary>
[TestClass]
public sealed class NormalizeEquivalenceTests
{
    private static readonly double[] s_parts = [0, 0.25, 0.5, 0.75, 1];

    // The states at five moments of each step. Seeds come from the IDs of the nodes, which do not change.
    private static List<SlideAnimationState> States(Slide slide)
    {
        var timeline = SlideTimeline.Compile(slide);
        List<SlideAnimationState> states = [];
        for (int step = 0; step <= timeline.ClickCount; step++)
        {
            double duration = timeline.GetStepDuration(step).Milliseconds ?? 10_000;
            states.AddRange(s_parts.Select(part => timeline.Evaluate(new TimelinePosition(step, TimeSpan.FromMilliseconds(duration * part)))));
        }

        return states;
    }

    private static string Compare(Slide slide)
    {
        List<SlideAnimationState> before = States(slide);
        if (!slide.Timing!.Normalize())
        {
            return "is not accepted";
        }

        List<SlideAnimationState> after = States(slide);
        if (before.Count != after.Count)
        {
            return $"{before.Count} and {after.Count} states";
        }

        int different = Enumerable.Range(0, before.Count).FirstOrDefault(i => !before[i].LooksLike(after[i]), -1);
        return different < 0 ? string.Empty : $"differs at {before[different].Position}";
    }

    private static string Group(int delay, params string[] effects)
    {
        return TimelineDeck.After(delay, effects);
    }

    [TestMethod]
    [DataRow("nested")]
    [DataRow("mixed")]
    [DataRow("together")]
    [DataRow("delayed")]
    [DataRow("direct")]
    public void Normalize_OfOtherStructures_LooksTheSame(string structure)
    {
        string fade = TimelineDeck.FadeIn(10, 400, delay: 30);
        string move = TimelineDeck.Effect(11, TimelineDeck.Move(700), "emph", 0);
        string other = TimelineDeck.FadeIn(12, 300, shape: TimelineDeck.Button);
        string groups = structure switch
        {
            "nested" => Group(0, Group(200, Group(50, fade, other))),
            "mixed" => Group(0, fade, Group(500, move), Group(900, other)),
            "together" => Group(0, Group(100, fade), Group(100, other)),
            "delayed" => Group(0, Group(300, TimelineDeck.Effect(11, TimelineDeck.Move(700), "emph", 0, attributes: "repeatCount=\"3000\" autoRev=\"1\"")), Group(3000, fade)),
            _ => fade + other,
        };
        Slide slide = TimelineDeck.Load(TimelineDeck.Timing(TimelineDeck.ClickGroups(groups), TimelineDeck.Click(TimelineDeck.FadeOut(13, 250))), expectedCodes: "PS2010");
        Assert.IsFalse(slide.Timing!.IsCanonical);

        Assert.AreEqual(string.Empty, Compare(slide));
        Assert.IsTrue(slide.Timing.IsCanonical);
    }

    [TestMethod]
    [DataRow("team-authored/animations-chart-builds")]
    [DataRow("team-authored/animations-effects")]
    [DataRow("team-authored/animations-emphasis")]
    [DataRow("team-authored/animations-entrance")]
    [DataRow("team-authored/animations-exit")]
    [DataRow("team-authored/animations-paragraphs")]
    [DataRow("team-authored/animations-paths")]
    [DataRow("team-authored/animations-playback")]
    [DataRow("team-authored/animations-repeats")]
    [DataRow("team-authored/animations-sequences")]
    [DataRow("team-authored/animations-shape-edits")]
    [DataRow("team-authored/animations-structures")]
    public void Normalize_OfFiles_LooksTheSame(string id)
    {
        using Presentation presentation = BuildDeck.Load(id);
        string[] problems = [.. presentation.Slides.Where(static slide => slide.Timing is { IsCanonical: false }).Select(static slide => slide.Name + " " + Compare(slide)).Where(static text => !text.EndsWith(' '))];

        Assert.AreEqual(string.Empty, string.Join("\n", problems));
    }
}
