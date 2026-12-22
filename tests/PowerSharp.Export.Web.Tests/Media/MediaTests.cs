// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Web.Media;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Media;

/// <summary>Players, captions and links to media (S30.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class MediaTests
{
    private const string Captions = "WEBVTT\n\n00:01.000 --> 00:02.000\nHello\n";

    private static readonly byte[] s_film = [1, 2, 3];

    private static HtmlExportOptions With(HtmlMediaOptions media, HtmlResourcePolicy? policy = null)
    {
        return new HtmlExportOptions { Media = media, ResourcePolicy = policy };
    }

    private static Presentation CreateDeck(out VideoFrame video, MediaSource? source = null)
    {
        Presentation deck = HtmlDeck.Create(["A"]);
        ImageReference poster = HtmlDeck.AddImage(deck, HtmlDeck.Png(8, 4));
        Primitives.Geometry.Rect2D bounds = HtmlDeck.Box(deck.SlideSize.Width.ToPoints() / 4, deck.SlideSize.Height.ToPoints() / 2, deck.SlideSize.Width.ToPoints() / 2, deck.SlideSize.Height.ToPoints() / 4);
        Shapes.ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        video = source is null ? shapes.AddVideo(s_film, bounds, "video/mp4", poster) : shapes.AddVideo(source, bounds, poster);
        video.AltText = "A \"film\"";
        return deck;
    }

    [TestMethod]
    [Requirement("FR-WEB-090")]
    [Requirement("FR-WEB-093")]
    [Requirement("SR-WEB-007")]
    public void Video_HasAPlayerWithPosterAndCaptions_AndIsNotReadTwice()
    {
        using Presentation deck = CreateDeck(out VideoFrame video);
        _ = video.Captions.AddWebVtt(new MemoryStream(Encoding.UTF8.GetBytes(Captions)), "English", "en");

        (Dictionary<string, string> files, WebExportResult result) = HtmlDeck.ExportFiles(deck, new HtmlExportOptions());
        string page = files["index.html"];
        string player = PlayerPattern().Match(page).Value;

        Assert.Contains("controls", player);
        Assert.Contains("preload=\"metadata\"", player);
        Assert.Contains("aria-label=\"A &quot;film&quot;\"", player);
        Assert.Contains("left:25%;top:50%;width:50%;height:25%", player);
        Assert.IsTrue(PosterPattern().IsMatch(player), player);
        Assert.IsTrue(SourcePattern().IsMatch(player), player);
        Assert.IsTrue(TrackPattern().IsMatch(player), player);
        Assert.DoesNotContain("autoplay", player);
        Assert.DoesNotContain("loop", player);
        Assert.DoesNotContain("<figure", page);
        Assert.AreEqual(Captions, files.Single(static file => file.Key.StartsWith("captions/", StringComparison.Ordinal)).Value);
        Assert.AreEqual("\u0001\u0002\u0003", files.Single(static file => file.Key.StartsWith("media/", StringComparison.Ordinal)).Value);
        Assert.Contains("media-src 'self'", result.ContentSecurityPolicy);
        HtmlDeck.AssertAllowed(page, result.ContentSecurityPolicy);
    }

    [TestMethod]
    [Requirement("FR-WEB-091")]
    public void OneFile_HoldsMediaAndCaptions_UpToTheLimit()
    {
        using Presentation deck = CreateDeck(out VideoFrame video);
        _ = video.Captions.AddWebVtt(new MemoryStream(Encoding.UTF8.GetBytes(Captions)), "English", "en");

        string page = HtmlDeck.Export(deck, With(new HtmlMediaOptions { MaxEmbeddedBytes = 3 }), out WebExportResult result);
        WebExportException exception = Assert.ThrowsExactly<WebExportException>(() => HtmlDeck.Export(deck, With(new HtmlMediaOptions { MaxEmbeddedBytes = 2 })));

        Assert.Contains("src=\"data:video/mp4;base64,AQID\"", page);
        Assert.Contains("src=\"data:text/vtt;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(Captions)) + "\"", page);
        Assert.Contains("media-src data:", result.ContentSecurityPolicy);
        Assert.AreEqual("PS3010", exception.Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-WEB-091")]
    public void Embed_LinksWhatIsTooLarge()
    {
        using Presentation deck = CreateDeck(out _);

        (Dictionary<string, string> small, WebExportResult first) = HtmlDeck.ExportFiles(deck, With(new HtmlMediaOptions { Files = HtmlResourceMode.Embed, MaxEmbeddedBytes = 3 }));
        (Dictionary<string, string> large, WebExportResult second) = HtmlDeck.ExportFiles(deck, With(new HtmlMediaOptions { Files = HtmlResourceMode.Embed, MaxEmbeddedBytes = 2 }));

        Assert.Contains("data:video/mp4", small["index.html"]);
        Assert.AreEqual(0, HtmlDeck.CountOf(first, "PS3009"));
        Assert.DoesNotContain("data:video", large["index.html"]);
        Assert.IsTrue(large.Keys.Any(static file => file.StartsWith("media/", StringComparison.Ordinal)));
        Assert.AreEqual(1, HtmlDeck.CountOf(second, "PS3009"));
    }

    [TestMethod]
    [Requirement("FR-WEB-092")]
    public void BaseUri_IsBeforeThePath()
    {
        using Presentation deck = CreateDeck(out _);

        (Dictionary<string, string> files, WebExportResult result) = HtmlDeck.ExportFiles(deck, With(new HtmlMediaOptions { BaseUri = "https://cdn.example.com/decks/" }));

        Assert.IsTrue(BasePattern().IsMatch(files["index.html"]));
        Assert.Contains("media-src https://cdn.example.com", result.ContentSecurityPolicy);
    }

    [TestMethod]
    [Requirement("FR-WEB-094")]
    public void Posters_LinkToTheFile_AndOmitWritesNothing()
    {
        using Presentation deck = CreateDeck(out VideoFrame video);

        string posters = HtmlDeck.ExportFiles(deck, With(new HtmlMediaOptions { Mode = HtmlMediaMode.Posters })).Files["index.html"];
        (Dictionary<string, string> omitted, _) = HtmlDeck.ExportFiles(deck, With(new HtmlMediaOptions { Mode = HtmlMediaMode.Omit }));

        Assert.DoesNotContain("<video", posters);
        Assert.HasCount(2, MediaLinkPattern().Matches(posters));
        Assert.Contains("<figure data-ref=\"slide:" + deck.Slides[0].Id + "/shape:" + video.Id + "\"><a href=\"media/", posters);
        Assert.DoesNotContain("<video", omitted["index.html"]);
        Assert.DoesNotContain("media/", omitted["index.html"]);
        Assert.IsFalse(omitted.Keys.Any(static file => file.StartsWith("media/", StringComparison.Ordinal)));
        Assert.Contains("<figure", omitted["index.html"]);
    }

    [TestMethod]
    [Requirement("FR-WEB-095")]
    public void Playback_KeepsLoopAndSilence_AndNeverStartsByItself()
    {
        using Presentation deck = CreateDeck(out VideoFrame video);
        deck.MediaTimingService = new Timing();
        video.Playback = MediaPlayback.Default with { Start = MediaStart.Automatically, Loop = true, Volume = MediaVolume.Mute };
        video.Trim = new MediaTrim(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(1));

        string player = PlayerPattern().Match(HtmlDeck.ExportFiles(deck, new HtmlExportOptions()).Files["index.html"]).Value;

        Assert.Contains(" loop", player);
        Assert.Contains(" muted", player);
        Assert.DoesNotContain("autoplay", player);
        Assert.Contains(".mp4#t=1.5\"", player);
    }

    [TestMethod]
    [Requirement("FR-WEB-095")]
    [DataRow(0, 0, 10, "a")]
    [DataRow(1500, 0, 10, "a#t=1.5")]
    [DataRow(0, 2000, 10, "a#t=0,8")]
    [DataRow(1000, 2500, 10, "a#t=1,7.5")]
    [DataRow(1000, 2500, 0, "a#t=1")]
    [DataRow(9000, 2000, 10, "a#t=9")]
    public void AddTimes_WritesAMediaFragment(int start, int end, int duration, string expected)
    {
        var trim = new MediaTrim(TimeSpan.FromMilliseconds(start), TimeSpan.FromMilliseconds(end));

        Assert.AreEqual(expected, MediaResourcePolicy.AddTimes("a", trim, duration == 0 ? null : TimeSpan.FromSeconds(duration)));
    }

    [TestMethod]
    [Requirement("FR-WEB-091")]
    [Requirement("FR-WEB-096")]
    [DataRow("https://media.example.com/film.mp4")]
    [DataRow("https://video.example.com/watch?v=1")]
    public void MediaElsewhere_AreOnlyLinked(string target)
    {
        using Presentation deck = CreateDeck(out _, new LinkedMedia(new Uri(target)));

        string page = HtmlDeck.Export(deck, new HtmlExportOptions(), out WebExportResult result);

        Assert.DoesNotContain("<video", page);
        Assert.DoesNotContain("<iframe", page);
        Assert.HasCount(2, Regex.Matches(HtmlDeck.Markup(page), "href=\"" + Regex.Escape(target) + "\""));
        Assert.DoesNotContain("example.com", result.ContentSecurityPolicy);
    }

    [TestMethod]
    [Requirement("FR-WEB-110")]
    public void MediaElsewhere_PlayWhenThePolicyLinksThem()
    {
        const string Target = "https://media.example.com/film.mp4";
        using Presentation deck = CreateDeck(out _, new LinkedMedia(new Uri(Target)));
        WebResource? asked = null;
        HtmlResourceDecision Decide(WebResource resource, HtmlResourceDecision decision)
        {
            asked = resource.Kind == WebResourceKind.Video ? resource : asked;
            return resource.Kind == WebResourceKind.Video ? decision : default;
        }

        string linked = HtmlDeck.Export(deck, With(new HtmlMediaOptions(), resource => Decide(resource, new HtmlResourceDecision(HtmlResourceDecisionKind.Link))), out WebExportResult result);
        string ignored = HtmlDeck.Markup(HtmlDeck.Export(deck, With(new HtmlMediaOptions(), resource => Decide(resource, new HtmlResourceDecision(HtmlResourceDecisionKind.Ignore)))));

        Assert.Contains("<source src=\"" + Target + "\">", linked);
        Assert.Contains("media-src https://media.example.com", result.ContentSecurityPolicy);
        Assert.IsNull(asked!.Content);
        Assert.AreEqual(Target, asked.SuggestedPath);
        Assert.DoesNotContain("example.com", ignored);
    }

    [TestMethod]
    [Requirement("FR-WEB-005")]
    public void DangerousTargets_AreDropped()
    {
        using Presentation deck = CreateDeck(out _, new LinkedMedia(new Uri("javascript:alert(1)")));

        string page = HtmlDeck.Export(deck, new HtmlExportOptions(), out WebExportResult result);

        Assert.DoesNotContain("javascript:", page);
        Assert.AreEqual(1, HtmlDeck.CountOf(result, "PS3002"));
    }

    [TestMethod]
    [Requirement("FR-WEB-090")]
    public void Sound_HasControlsAtItsIcon()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        AudioFrame sound = deck.Slides[0].Shapes.Shapes.AddAudio(new byte[] { 1 }, HtmlDeck.Box(deck.SlideSize.Width.ToPoints() / 2, 0, 20, 20), "audio/mpeg");
        sound.Name = "Song";

        string page = HtmlDeck.ExportFiles(deck, new HtmlExportOptions()).Files["index.html"];

        Assert.Contains("<audio ", page);
        Assert.Contains("aria-label=\"Song\"", page);
        Assert.Contains("--ps-left:50%;--ps-top:0%", page);
        Assert.IsTrue(SoundPattern().IsMatch(page));
    }

    [TestMethod]
    [DataRow("video/x-ms-wmv", "wmv")]
    [DataRow("video/x-html", "bin")]
    public void WhatABrowserCannotPlay_IsALink_AndKeepsNoForeignType(string contentType, string extension)
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        _ = deck.Slides[0].Shapes.Shapes.AddVideo(s_film, HtmlDeck.Box(0, 0, 100, 100), contentType, HtmlDeck.AddImage(deck, HtmlDeck.Png(4, 4)));

        (Dictionary<string, string> files, _) = HtmlDeck.ExportFiles(deck, new HtmlExportOptions());

        Assert.DoesNotContain("<video", files["index.html"]);
        Assert.IsTrue(files.Keys.Any(file => file.StartsWith("media/", StringComparison.Ordinal) && file.EndsWith("." + extension, StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-WEB-093")]
    public void Captions_CanBeLeftOut()
    {
        using Presentation deck = CreateDeck(out VideoFrame video);
        _ = video.Captions.AddWebVtt(new MemoryStream(Encoding.UTF8.GetBytes(Captions)), "English", "en");

        Assert.DoesNotContain("<track", HtmlDeck.Export(deck, With(new HtmlMediaOptions { Captions = false })));
    }

    private sealed class Timing : IMediaTimingService
    {
        private MediaPlayback _playback = MediaPlayback.Default;

        public MediaPlayback GetPlayback(MediaFrame frame)
        {
            return _playback;
        }

        public void SetPlayback(MediaFrame frame, MediaPlayback playback)
        {
            _playback = playback;
        }

        public bool IsNarration(MediaFrame frame)
        {
            return false;
        }
    }

    [GeneratedRegex("<video.*?</video>", RegexOptions.Singleline)]
    private static partial Regex PlayerPattern();

    [GeneratedRegex(" poster=\"images/[0-9a-f]{12}\\.(png|jpg)\"")]
    private static partial Regex PosterPattern();

    [GeneratedRegex("<source src=\"media/[0-9a-f]{12}\\.mp4\" type=\"video/mp4\">")]
    private static partial Regex SourcePattern();

    [GeneratedRegex("<track (?=[^>]*kind=\"captions\")(?=[^>]*srclang=\"en\")(?=[^>]*label=\"English\")[^>]*src=\"captions/[0-9a-f]{12}\\.vtt\"")]
    private static partial Regex TrackPattern();

    [GeneratedRegex("<source src=\"https://cdn\\.example\\.com/decks/media/[0-9a-f]{12}\\.mp4\"")]
    private static partial Regex BasePattern();

    [GeneratedRegex("<a [^>]*href=\"media/[0-9a-f]{12}\\.mp4\"")]
    private static partial Regex MediaLinkPattern();

    [GeneratedRegex("<source src=\"media/[0-9a-f]{12}\\.mp3\" type=\"audio/mpeg\">")]
    private static partial Regex SoundPattern();

    [TestMethod]
    [Requirement("SR-WEB-007")]
    public void Players_AreTheGoldenOnes()
    {
        using Presentation deck = CreateDeck(out VideoFrame video);
        _ = video.Captions.AddWebVtt(new MemoryStream(Encoding.UTF8.GetBytes(Captions)), "English", "en");
        AudioFrame sound = deck.Slides[0].Shapes.Shapes.AddAudio(new byte[] { 1 }, HtmlDeck.Box(0, 0, 20, 20), "audio/mpeg");
        sound.Name = "Song";

        string page = HtmlDeck.ExportFiles(deck, new HtmlExportOptions()).Files["index.html"];
        string players = string.Join('\n', Regex.Matches(page, "<(video|audio) .*?</\\1>", RegexOptions.Singleline).Select(static match => match.Value));
        players = Regex.Replace(players, "[0-9a-f]{12}", "[hash]");
        players = Regex.Replace(players, "data-ref=\"[^\"]*\"", "data-ref=\"[ref]\"");

        const string Video = """<video class="ps-player" aria-label="A &quot;film&quot;" controls data-ref="[ref]" playsinline poster="images/[hash].png" preload="metadata" style="left:25%;top:50%;width:50%;height:25%"><source src="media/[hash].mp4" type="video/mp4"><track kind="captions" label="English" src="captions/[hash].vtt" srclang="en"></video>""";
        const string Audio = """<audio class="ps-player ps-audio" aria-label="Song" controls data-ref="[ref]" preload="metadata" style="--ps-left:0%;--ps-top:0%"><source src="media/[hash].mp3" type="audio/mpeg"></audio>""";
        Assert.AreEqual(Video + "\n" + Audio, players);
    }
}
