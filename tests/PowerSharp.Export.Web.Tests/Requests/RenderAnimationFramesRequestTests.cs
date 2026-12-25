// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Web.Requests;
using PowerSharp.Export.Web.Tests.Html5;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;
using PowerSharp.Transitions;
using static PowerSharp.Export.Web.Tests.Requests.ConvertTextToHtmlRequestTests;

namespace PowerSharp.Export.Web.Tests.Requests;

/// <summary><c>renderAnimationFrames</c> (T30.26.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-345")]
public sealed class RenderAnimationFramesRequestTests
{
    private static readonly int[] s_steps = [0, 1, 2];

    [TestMethod]
    public void Steps_ShowTheSlideAfterEachClick_WithinTheBudget()
    {
        using Presentation deck = Show();

        RenderAnimationFramesResult result = Run(deck, "\"steps\":[0,1,2],\"vision\":{\"maxLongEdge\":320,\"marks\":false}");

        Assert.AreEqual(Slide(deck), result.Report.GetProperty("slide").GetString());
        Assert.AreEqual(3, result.Report.GetProperty("stepCount").GetInt32());
        JsonElement[] frames = [.. result.Report.GetProperty("frames").EnumerateArray()];
        Assert.HasCount(3, result.Images);
        Assert.AreSequenceEqual(s_steps, frames.Select(static frame => frame.GetProperty("step").GetInt32()).ToArray());
        Assert.IsTrue(result.Images.All(static image => Math.Max(image.Width, image.Height) == 320));
        Assert.IsTrue(frames.Select(static frame => frame.GetProperty("width").GetInt32()).SequenceEqual(result.Images.Select(static image => image.Width)));
        Assert.HasCount(3, result.Images.Select(static image => Convert.ToHexString(image.Data.Span)).Distinct().ToArray(), "Each click brings a shape.");
    }

    [TestMethod]
    public void Times_CountFromTheTransition_AndAreThoseOfThePlayer()
    {
        using Presentation deck = Show();
        TimeSpan[] starts = [.. FrameGenerator.CreatePlayers(deck)[0].StepStarts];
        string end = ((int)starts[2].TotalMilliseconds - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

        RenderAnimationFramesResult times = Run(deck, "\"times\":[0," + end + "],\"vision\":{\"maxLongEdge\":200}");
        RenderAnimationFramesResult steps = Run(deck, "\"steps\":[0,1],\"vision\":{\"maxLongEdge\":200}");

        Assert.AreSequenceEqual(steps.Images.Select(static image => Convert.ToHexString(image.Data.Span)).ToArray(), times.Images.Select(static image => Convert.ToHexString(image.Data.Span)).ToArray());
        Assert.AreEqual(1, times.Report.GetProperty("frames")[1].GetProperty("step").GetInt32());
    }

    [TestMethod]
    public void Marks_AreInTheResult_OfEachPicture()
    {
        using Presentation deck = Show();

        RenderAnimationFramesResult result = Run(deck, "\"steps\":[2,0]");

        JsonElement marks = result.Report.GetProperty("frames")[0].GetProperty("marks");
        Assert.AreEqual(result.Images[0].Marks.ToJson(), JsonSerializer.Serialize(marks));
        Assert.HasCount(3, result.Images[0].Marks.Entries);
        Assert.IsTrue(result.Images[0].Marks.Entries.All(entry => entry.Ref.ToString().StartsWith(Slide(deck) + "/", StringComparison.Ordinal)));
        Assert.IsLessThanOrEqualTo(new VisionRenderOptions().MaxPixels, (long)result.Images[0].Width * result.Images[0].Height);
    }

    [TestMethod]
    [DataRow("\"times\":[0,99999]", "/times/1")]
    [DataRow("\"times\":[-1]", "/times/0")]
    [DataRow("\"steps\":[3]", "/steps/0")]
    [DataRow("\"steps\":[-1]", "/steps/0")]
    [DataRow("\"times\":[]", "/times")]
    [DataRow("\"steps\":[0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]", "/steps")]
    public void OutOfRange_TellsTheDurationAndTheSteps(string members, string at)
    {
        using Presentation deck = Show();

        RenderAnimationFramesResult result = Run(deck, members);

        Assert.IsEmpty(result.Images);
        AssertError(result.Report, "PSA3006", at, " ms and has the steps 0 to 2.");
    }

    [TestMethod]
    [DataRow("", "PSA3805", "")]
    [DataRow("\"times\":[0],\"steps\":[0]", "PSA3805", "")]
    [DataRow("\"steps\":[0],\"vision\":{\"maxLongEdge\":0}", "PSA3805", "/vision")]
    [DataRow("\"steps\":[0],\"vision\":{\"colour\":1}", "PSA3805", "/vision")]
    [DataRow("\"steps\":[0],\"vision\":{\"crop\":\"slide:999/shape:2\"}", "PSA3803", "/vision/crop")]
    [DataRow("\"steps\":[0],\"frameRate\":3", "PSA3805", "/frameRate")]
    public void WrongRequests_AreRefused(string members, string code, string at)
    {
        using Presentation deck = Show();

        AssertError(Run(deck, members).Report, code, at, "hint");
    }

    [TestMethod]
    public void WrongSlide_IsRefused()
    {
        using Presentation deck = Show();

        AssertError(RenderAnimationFramesRequest.Execute(deck, Parse("{\"slide\":\"slide:9999\",\"steps\":[0]}")).Report, "PSA3803", "/slide", "hint");
        AssertError(RenderAnimationFramesRequest.Execute(deck, Parse("{\"slide\":\"" + ElementRef.Of(deck.Slides[0].Shapes.Shapes[0]) + "\",\"steps\":[0]}")).Report, "PSA3804", "/slide", "ref of a slide");
    }

    // A transition of half a second, and three rectangles of which two come with a click.
    private static Presentation Show()
    {
        Presentation deck = Html5Deck.Create(3);
        _ = Html5Deck.Add(deck, 0, 1, Html5Deck.FadeIn, ms: 300);
        _ = Html5Deck.Add(deck, 0, 2, Html5Deck.FadeIn, ms: 200);
        SlideTransition transition = deck.Slides[0].GetOrCreateTransition();
        transition.Set(TransitionKind.Fade);
        transition.Duration = TimeSpan.FromMilliseconds(500);
        return deck;
    }

    private static string Slide(Presentation deck)
    {
        return ElementRef.Of(deck.Slides[0]).ToString();
    }

    private static RenderAnimationFramesResult Run(Presentation deck, string members)
    {
        return RenderAnimationFramesRequest.Execute(deck, Parse("{\"slide\":\"" + Slide(deck) + "\"" + (members.Length == 0 ? "" : "," + members) + "}"));
    }
}
