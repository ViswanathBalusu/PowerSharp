// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Media;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Lint.Media;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>T15.19.01: the content fields of media and objects (FR-MED-440, FR-MED-442).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-440")]
[Requirement("FR-MED-442")]
public sealed class MediaObjectDescriberTests
{
    [TestMethod]
    public void Media_HasItsKindSourceAndSize()
    {
        using Presentation presentation = MediaLintDecks.Video("video/mp4", 5);

        string content = Describe(presentation, DetailLevel.Content);

        Assert.Contains("\"media\":{\"kind\":\"video\",\"source\":\"embedded\",\"contentType\":\"video/mp4\",\"size\":5", content);
        Assert.DoesNotContain("\"mediaPlayback\"", content);
    }

    [TestMethod]
    public void ALinkedTarget_IsDataOfTheDocument()
    {
        using Presentation presentation = MediaLintDecks.Film(static film => film.Source = new LinkedMedia(new Uri("media/film.mp4", UriKind.Relative)));

        Assert.Contains("\"source\":\"linked\",\"target\":\"media/film.mp4\"", Describe(presentation, DetailLevel.Content));
    }

    [TestMethod]
    public void ObjectsControlsZoomsAndModels_HaveTheirFacts()
    {
        using Presentation ole = MediaLintDecks.Ole(asIcon: true);
        using Presentation control = MediaLintDecks.Control(present: true);
        using Presentation zoom = MediaLintDecks.Zoom(hidden: false);
        using Presentation model = MediaLintDecks.ModelDeck(withPoster: false);

        Assert.Contains("\"ole\":{", Describe(ole, DetailLevel.Content));
        Assert.Contains("\"fileName\":\"notes.txt\"", Describe(ole, DetailLevel.Content));
        Assert.Contains("\"name\":\"WindowsMediaPlayer1\",\"classId\":\"6bf52a52-394a-11d3-b153-00c04f79faa6\"", Describe(control, DetailLevel.Content));
        Assert.Contains("/control:1\"", Describe(control, DetailLevel.Content));
        Assert.Contains("\"zoom\":{\"kind\":\"slide\",\"target\":", Describe(zoom, DetailLevel.Content));
        Assert.Contains("\"model3d\":{\"meshes\":1}", Describe(model, DetailLevel.Content));
    }

    internal static string Describe(Presentation presentation, DetailLevel level)
    {
        return presentation.Describe(new DescribeOptions(level)).Deck.ToString()!;
    }
}
