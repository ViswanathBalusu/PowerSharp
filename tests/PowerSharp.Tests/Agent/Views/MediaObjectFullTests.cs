// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Media;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Lint.Media;
using static PowerSharp.Tests.Agent.Views.MediaObjectDescriberTests;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>T15.19.02: the image refs of the style level and the settings of the full level (FR-MED-441, TR-MED-012).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-441")]
public sealed class MediaObjectFullTests
{
    [TestMethod]
    public void APoster_IsAnImageRefFromTheStyleLevel()
    {
        using Presentation presentation = MediaLintDecks.WithPoster();

        Assert.DoesNotContain("\"posterImage\"", Describe(presentation, DetailLevel.Content));
        Assert.Contains("\"posterImage\":\"image:", Describe(presentation, DetailLevel.Style));
    }

    [TestMethod]
    public void PlaybackTrimAndBookmarks_AreFull()
    {
        using Presentation presentation = MediaLintDecks.Film(static film =>
        {
            _ = film.AddBookmark("intro", TimeSpan.FromSeconds(2));
            film.Trim = new MediaTrim(TimeSpan.FromSeconds(1.5), TimeSpan.Zero);
        });

        string full = Describe(presentation, DetailLevel.Full);

        Assert.Contains("\"mediaPlayback\":{\"start\":", full);
        Assert.Contains("\"trimStart\":1.5,\"trimEnd\":0", full);
        Assert.Contains("\"bookmarks\":[{\"name\":\"intro\",\"time\":2}]", full);
        Assert.DoesNotContain("\"mediaPlayback\"", Describe(presentation, DetailLevel.Style));
    }

    [TestMethod]
    public void OleZoomControlAndModelDetails_AreFull()
    {
        using Presentation ole = MediaLintDecks.Ole(asIcon: true);
        using Presentation zoom = MediaLintDecks.Zoom(hidden: false);
        using Presentation control = MediaLintDecks.Control(present: true);
        using Presentation model = MediaLintDecks.ModelDeck(withPoster: false);

        Assert.Contains("\"oleDetails\":{", Describe(ole, DetailLevel.Full));
        Assert.Contains("\"zoomOptions\":{\"imageKind\":", Describe(zoom, DetailLevel.Full));
        Assert.Contains("\"controlProperties\":[[{\"name\":", Describe(control, DetailLevel.Full));
        Assert.Contains("\"modelView\":{\"cameraPosition\":[", Describe(model, DetailLevel.Full));
    }
}
