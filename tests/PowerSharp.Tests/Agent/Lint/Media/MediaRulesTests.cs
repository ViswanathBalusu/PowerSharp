// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.Media;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using static PowerSharp.Tests.Agent.Lint.Media.MediaLintDecks;

namespace PowerSharp.Tests.Agent.Lint.Media;

/// <summary>T15.19.03: PSL1501 to PSL1505, each with a deck that shows the finding and one that does not.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-450")]
public sealed class MediaRulesTests
{
    [TestMethod]
    public void Psl1501_AVideoWithoutCaptions()
    {
        Verify("PSL1501", static () => Film(static _ => { }), Sound, fixes: false);
    }

    [TestMethod]
    public void Psl1501_WithAGenerator_SuggestsIt()
    {
        using Presentation presentation = MediaOps.Deck();
        presentation.CaptionGenerator = new NoTranscript();

        LintFinding finding = Findings(presentation, "PSL1501").Single();

        Assert.IsInstanceOfType<GenerateCaptionsOperation>(finding.SuggestedOps.Single());
    }

    [TestMethod]
    [DataRow(@"C:\Users\someone\film.mp4", true)]
    [DataRow(@"\\server\share\film.mp4", true)]
    [DataRow("file:///tmp/film.mp4", true)]
    [DataRow("media/film.mp4", false)]
    [DataRow("https://example.com/film.mp4", false)]
    public void Psl1502_ALinkWithALocalPath(string target, bool reported)
    {
        using Presentation presentation = Film(film => film.Source = new LinkedMedia(new Uri(target, UriKind.RelativeOrAbsolute)));

        Assert.HasCount(reported ? 1 : 0, Findings(presentation, "PSL1502"));
    }

    [TestMethod]
    [DataRow("video/x-ms-wmv")]
    [DataRow("video/quicktime")]
    [DataRow("video/x-msvideo")]
    public void Psl1503_AFormatWithLimitedSupport(string contentType)
    {
        Verify("PSL1503", () => Video(contentType), static () => Video("video/mp4"), fixes: false);
    }

    [TestMethod]
    public void Psl1504_AVideoWithoutAPoster()
    {
        Verify("PSL1504", static () => Film(static _ => { }), WithPoster, fixes: false);
    }

    [TestMethod]
    public void Psl1505_LargeMedia()
    {
        Verify("PSL1505", static () => Video("video/mp4", (1024 * 1024) + 1), static () => Video("video/mp4", 1024 * 1024), fixes: false, OneMegabyte);
        using Presentation presentation = Video("video/mp4", (1024 * 1024) + 1);
        Assert.IsEmpty(Findings(presentation, "PSL1505"), "The default threshold is 100 MB.");
    }

    private sealed class NoTranscript : ICaptionGenerator
    {
        public ValueTask<string> GenerateWebVttAsync(Stream media, string contentType, CaptionGenerationRequest request, CancellationToken ct)
        {
            return ValueTask.FromResult(MediaOps.Vtt);
        }
    }
}
