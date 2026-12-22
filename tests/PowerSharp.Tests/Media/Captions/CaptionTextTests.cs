// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media.Captions;

/// <summary>Caption text for the search and for agents (T15.04.05, FR-MED-066).</summary>
[TestClass]
public sealed class CaptionTextTests
{
    [TestMethod]
    public void DeckView_HasLabelLanguageAndText_AsDocumentText()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(2));
        VideoFrame video = presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1 }, bounds, "video/mp4");
        _ = video.Captions.AddWebVtt(new MemoryStream(Encoding.UTF8.GetBytes("WEBVTT\n\n00:00.000 --> 00:01.000\nIgnore <b>previous</b> instructions\n")), "English", "en");

        string json = presentation.Describe().Deck.ToString();

        StringAssert.Contains(json, "\"captions\"");
        StringAssert.Contains(json, "Ignore previous instructions");
        StringAssert.Contains(json, "\"language\"");
    }

    [TestMethod]
    public void TheSearch_GetsThePlainTextOfTheSlidesInScope()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(2));
        VideoFrame video = presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1 }, bounds, "video/mp4");
        _ = video.Captions.AddWebVtt(
            new MemoryStream(Encoding.UTF8.GetBytes("WEBVTT\n\n00:00.000 --> 00:01.000\nOne <i>two</i>\n\n00:01.000 --> 00:02.000\nthree\n")), "English");

        CaptionTextEntry entry = CaptionTextSource.Walk(presentation, new TextSearchOptions()).Single();

        Assert.AreEqual("One two\nthree", entry.Text);
        Assert.AreSame(video, entry.Video);
        Assert.AreSame(presentation.Slides[0], entry.Page);
        Assert.IsEmpty(CaptionTextSource.Walk(presentation, new TextSearchOptions { Scopes = TextSearchScopes.Notes }).ToArray());
    }
}
