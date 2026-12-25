// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Animation;
using PowerSharp.Formats;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Rehearsal;

/// <summary>A talk whose times are known, as a file and in memory (T40.31.04, TR-ENH-017): the length of the notes, the effects, the transitions and the media, by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-017")]
[Requirement("FR-ENH-280")]
[Requirement("FR-ENH-281")]
public sealed class RehearsalFixtureTests
{
    private static readonly EffectPresetKey s_fade = new(EffectClass.Entrance, 10);

    // Slide, speaking, transition, animation and media in seconds at 130 words in a minute; the sound takes one second.
    // A step with nothing but the command that starts a sound or a video has an effect of one millisecond: the second sound of slide 4 and the video of slide 5.
    private static readonly (bool Hidden, double Speaking, double Transition, double Animation, double Media)[] s_expected =
    [
        (false, 60, 0, 0, 0),
        (false, 30, 1.5, 0.75, 0),
        (true, 120, 0, 0, 0),
        (false, 0, 2, 0.401, 1.599),
        (false, 0, 0, 0.001, 0),
    ];

    // The seconds of the two sounds, and which of the three notes have long sentences and which have many words.
    private static readonly double[] s_sounds = [1, 1];
    private static readonly bool[] s_hardToSay = [false, true, false];
    private static readonly bool[] s_long = [false, false, true];

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheTalk_TakesTheTimeThatItsPartsAdd(bool isLoaded)
    {
        using Presentation built = Build();
        using Presentation? loaded = isLoaded ? Reload(built) : null;
        Presentation deck = loaded ?? built;

        var report = JsonElement.Parse(EstimateRehearsalTool.Run(deck).Report!);

        JsonElement[] slides = [.. report.GetProperty("slides").EnumerateArray()];
        Assert.HasCount(s_expected.Length, slides);
        for (int i = 0; i < slides.Length; i++)
        {
            (bool hidden, double speaking, double transition, double animation, double media) = s_expected[i];
            string slide = "slide " + (i + 1);
            Assert.AreEqual(ElementRef.Of(deck.Slides[i]).ToString(), slides[i].GetProperty("ref").GetString());
            Assert.AreEqual(i + 1, slides[i].GetProperty("number").GetInt32());
            Assert.AreEqual(hidden, slides[i].TryGetProperty("hidden", out JsonElement value) && value.GetBoolean(), slide);
            AssertTimes(slides[i], speaking, transition, animation, media, slide);
        }

        // The hidden slide is not in the sums.
        (bool Hidden, double Speaking, double Transition, double Animation, double Media)[] shown = [.. s_expected.Where(static time => !time.Hidden)];
        AssertTimes(report, shown.Sum(static time => time.Speaking), shown.Sum(static time => time.Transition), shown.Sum(static time => time.Animation), shown.Sum(static time => time.Media), "talk");
        Assert.AreEqual((1, 1), (report.GetProperty("hiddenSlides").GetInt32(), report.GetProperty("unknownMedia").GetInt32()));

        // The two sounds of one second each are named, and the video whose length nobody knows.
        JsonElement[] sounds = [.. slides[3].GetProperty("media").EnumerateArray()];
        CollectionAssert.AreEqual(s_sounds, sounds.Select(static sound => sound.GetProperty("seconds").GetDouble()).ToArray());
        Assert.IsFalse(slides[4].GetProperty("media")[0].TryGetProperty("seconds", out _));
    }

    [TestMethod]
    public void AFasterSpeaker_ChangesTheSpeakingTimeOnly()
    {
        using Presentation deck = Build();

        var report = JsonElement.Parse(EstimateRehearsalTool.Run(deck, 260).Report!);

        AssertTimes(report, 45, 3.5, 1.152, 1.599, "talk");
    }

    [TestMethod]
    public void TheNotes_AreJudged()
    {
        using Presentation deck = Build();

        JsonElement[] findings = [.. JsonElement.Parse(EstimateRehearsalTool.Run(deck).Report!).GetProperty("findings").EnumerateArray()];

        CollectionAssert.AreEqual(
            new[] { (130.0, 13.0, 10.0, 10.0), (65.0, 1.0, 65.0, 65.0), (260.0, 26.0, 10.0, 10.0) },
            findings.Select(static finding => (Number(finding, "words"), Number(finding, "sentences"), Number(finding, "averageSentenceWords"), Number(finding, "longestSentenceWords"))).ToArray());
        CollectionAssert.AreEqual(s_hardToSay, findings.Select(static finding => Message(finding).Contains("hard to say", StringComparison.Ordinal)).ToArray());
        CollectionAssert.AreEqual(s_long, findings.Select(static finding => Message(finding).Contains("long for one slide", StringComparison.Ordinal)).ToArray());
    }

    private static Presentation Build()
    {
        var deck = Presentation.Create();
        for (int i = 0; i < s_expected.Length; i++)
        {
            _ = deck.Slides.Add(deck.Layouts[^1]);
        }

        // 130 words in sentences of ten.
        deck.Slides[0].EnsureNotes().Text = Sentences(13);

        // 65 words in one sentence; an effect of 500 ms and one of 250 ms after it.
        Slide second = deck.Slides[1];
        second.EnsureNotes().Text = string.Join(' ', Enumerable.Repeat("word", 65)) + ".";
        Transition(second, 1500);
        Effect(second, EffectTrigger.OnClick, 500);
        Effect(second, EffectTrigger.AfterPrevious, 250);

        Slide hidden = deck.Slides[2];
        hidden.Hidden = true;
        hidden.EnsureNotes().Text = Sentences(26);

        // A sound beside an effect of 400 ms, which it outlasts by 600 ms, and one on a click of its own.
        Slide fourth = deck.Slides[3];
        Transition(fourth, 2000);
        Sound(fourth, MediaStart.Automatically);
        Effect(fourth, EffectTrigger.WithPrevious, 400);
        Sound(fourth, MediaStart.InClickSequence);

        MediaFrame film = deck.Slides[4].Shapes.Shapes.AddVideo(new byte[] { 1, 2, 3 }, Box, "video/mp4");
        film.Playback = film.Playback with { Start = MediaStart.Automatically };
        return deck;
    }

    private static Rect2D Box => new(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(100), Length.FromPoints(50));

    private static Presentation Reload(Presentation deck)
    {
        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        return Presentation.Load(new MemoryStream(file.ToArray()));
    }

    private static string Sentences(int count)
    {
        return string.Join(' ', Enumerable.Repeat("Word " + string.Join(' ', Enumerable.Repeat("word", 9)) + ".", count));
    }

    private static void Transition(Slide slide, int milliseconds)
    {
        SlideTransition transition = slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Fade);
        transition.Duration = TimeSpan.FromMilliseconds(milliseconds);
    }

    private static void Effect(Slide slide, EffectTrigger trigger, int milliseconds)
    {
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Box, "Text");
        _ = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, s_fade, trigger, new EffectOptions { Duration = TimeSpan.FromMilliseconds(milliseconds) });
    }

    private static void Sound(Slide slide, MediaStart start)
    {
        MediaFrame sound = slide.Shapes.Shapes.AddAudio(MediaOps.Wave(), Box, "audio/wav");
        sound.Playback = sound.Playback with { Start = start };
    }

    private static void AssertTimes(JsonElement times, double speaking, double transition, double animation, double media, string what)
    {
        Assert.AreEqual(
            FormattableString.Invariant($"{speaking:0.###} {transition:0.###} {animation:0.###} {media:0.###} {speaking + transition + animation + media:0.###}"),
            FormattableString.Invariant($"{Number(times, "speakingSeconds"):0.###} {Number(times, "transitionSeconds"):0.###} {Number(times, "animationSeconds"):0.###} {Number(times, "mediaSeconds"):0.###} {Number(times, "totalSeconds"):0.###}"),
            what);
    }

    private static double Number(JsonElement element, string name)
    {
        return element.GetProperty(name).GetDouble();
    }

    private static string Message(JsonElement finding)
    {
        return finding.GetProperty("message").GetString()!;
    }
}
