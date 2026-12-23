// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Effects that go through a text (T20.17.04, FR-ANI-411, FR-ANI-460, FR-ANI-461).</summary>
[TestClass]
public sealed class IterationExpanderTests
{
    private const string FirstParagraph = "<p:spTgt spid=\"4\"><p:txEl><p:pRg st=\"0\" end=\"0\"/></p:txEl></p:spTgt>";
    private const string WholeText = "<p:spTgt spid=\"4\"/>";

    // An entrance of one second.
    private static SlideTimeline Compile(string iterate, string target, out string[] codes, string? text = null, string attributes = "")
    {
        string effect = TimelineDeck.Effect(10, TimelineDeck.Visibility("visible", target: target) + TimelineDeck.Filter("fade", 1000, target: target), iterate: iterate, attributes: attributes);
        string shapes = text is null ? TimelineDeck.Shapes : TimelineDeck.Shapes.Replace("one two", text, StringComparison.Ordinal);
        var sink = new Primitives.Diagnostics.CollectingDiagnosticsSink();
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(effect)), new TimelineOptions { Diagnostics = new Primitives.Diagnostics.DiagnosticsOptions { Sink = sink } }, shapes);
        codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString())];
        return timeline;
    }

    private static string Visible(SlideTimeline timeline, double time)
    {
        return string.Join(" ", timeline.At(1, time, TimelineDeck.Text).TextRanges.Where(static range => range.IsVisible).Select(static range => $"{range.Start}+{range.Length}"));
    }

    [TestMethod]
    [DataRow("lt", "one two", "0+1 1+1 2+2 4+1 5+1 6+1", DisplayName = "letters, a space goes with the letter before it")]
    [DataRow("wd", "one two", "0+4 4+3", DisplayName = "words with the space behind them")]
    [DataRow("lt", "日本語", "0+1 1+1 2+1", DisplayName = "Chinese and Japanese letters")]
    [DataRow("lt", "a😀b", "0+1 1+2 3+1", DisplayName = "an emoji of two code units")]
    [DataRow("lt", "👩‍👩‍👧x", "0+8 8+1", DisplayName = "an emoji of a family")]
    [DataRow("lt", "e\u0301x", "0+2 2+1", DisplayName = "a letter with a combining mark")]
    public void Expand_PartsOfTheText(string unit, string text, string expected)
    {
        SlideTimeline timeline = Compile($"<p:iterate type=\"{unit}\"><p:tmPct val=\"10000\"/></p:iterate>", FirstParagraph, out string[] codes, text);

        Assert.IsEmpty(codes);
        Assert.AreEqual(string.Empty, string.Concat(timeline.At(0, 0, TimelineDeck.Text).TextRanges.Where(static range => range.IsVisible)));
        Assert.AreEqual(expected, Visible(timeline, 60_000));
    }

    [TestMethod]
    public void Expand_ByWords_StartsOneAfterAnother()
    {
        // A tenth of the second between the starts.
        SlideTimeline timeline = Compile("<p:iterate type=\"wd\"><p:tmPct val=\"10000\"/></p:iterate>", FirstParagraph, out _);

        Assert.AreEqual("0+4", Visible(timeline, 99));
        Assert.AreEqual("0+4 4+3", Visible(timeline, 100));
        TargetAnimationState state = timeline.At(1, 350, TimelineDeck.Text);
        Assert.AreEqual(0.35, state.TextRanges[0].Filter!.Progress, 1e-12);
        Assert.AreEqual(0.25, state.TextRanges[1].Filter!.Progress, 1e-12);
        Assert.IsTrue(state.IsVisible);
        Assert.AreEqual(TimeValue.FromMilliseconds(1100), timeline.GetStepDuration(1));
    }

    [TestMethod]
    public void Expand_Backwards_StartsWithTheLastPart()
    {
        SlideTimeline timeline = Compile("<p:iterate type=\"wd\" backwards=\"1\"><p:tmAbs val=\"250\"/></p:iterate>", FirstParagraph, out _);

        Assert.AreEqual("4+3", Visible(timeline, 249));
        Assert.AreEqual("0+4 4+3", Visible(timeline, 250));
        Assert.AreEqual(TimeValue.FromMilliseconds(1250), timeline.GetStepDuration(1));
    }

    [TestMethod]
    public void Expand_WholeText_GoesThroughAllParagraphs()
    {
        // The break between the paragraphs counts as one.
        Assert.AreEqual("0+4 4+3 8+5", Visible(Compile("<p:iterate type=\"wd\"><p:tmPct val=\"10000\"/></p:iterate>", WholeText, out _), 60_000));
    }

    [TestMethod]
    public void Expand_ByElement_TakesParagraphsOrTheWholeShape()
    {
        const string Both = "<p:spTgt spid=\"4\"><p:txEl><p:pRg st=\"0\" end=\"1\"/></p:txEl></p:spTgt>";
        SlideTimeline paragraphs = Compile("<p:iterate type=\"el\"><p:tmAbs val=\"200\"/></p:iterate>", Both, out _);
        SlideTimeline shape = Compile("<p:iterate type=\"el\"><p:tmAbs val=\"200\"/></p:iterate>", WholeText, out _);

        Assert.AreEqual("0+7", Visible(paragraphs, 199));
        Assert.AreEqual("0+7 8+5", Visible(paragraphs, 200));
        Assert.AreEqual(TimeValue.FromMilliseconds(1000), shape.GetStepDuration(1));
        Assert.IsEmpty(shape.At(1, 0, TimelineDeck.Text).TextRanges);
    }

    [TestMethod]
    public void Expand_RepeatedEffect_StartsAllPartsAgain()
    {
        SlideTimeline timeline = Compile("<p:iterate type=\"wd\"><p:tmAbs val=\"500\"/></p:iterate>", FirstParagraph, out _, attributes: "repeatCount=\"2000\"");

        // A pass takes 1500 ms. In the second one both words are there from the first until they start again.
        Assert.AreEqual(TimeValue.FromMilliseconds(3000), timeline.GetStepDuration(1));
        Assert.AreEqual(0.7, timeline.At(1, 2200, TimelineDeck.Text).TextRanges[0].Filter!.Progress, 1e-12);
        Assert.AreEqual(0.2, timeline.At(1, 2200, TimelineDeck.Text).TextRanges[1].Filter!.Progress, 1e-12);
    }

    [TestMethod]
    public void Expand_TooManyParts_RunsTheEffectAsAWhole()
    {
        SlideTimeline timeline = Compile("<p:iterate type=\"lt\"><p:tmPct val=\"10000\"/></p:iterate>", FirstParagraph, out string[] codes, new string('x', 100_001));

        Assert.AreEqual("PS2016", string.Join(" ", codes));
        Assert.AreEqual(TimeValue.FromMilliseconds(1000), timeline.GetStepDuration(1));
        Assert.AreEqual("0+100001", Visible(timeline, 0));
    }
}
