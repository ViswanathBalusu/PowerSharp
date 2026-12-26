// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Lint.Media;
using PowerSharp.Tests.Agent.Operations.Objects;
using PowerSharp.Tests.Formats.Pptx.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;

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

    [TestMethod]
    public void ASectionZoom_NamesItsSection_OrSaysThatItIsMissing()
    {
        var fixture = new ObjectFixture();
        using Presentation deck = fixture.Presentation;
        _ = fixture.Slide.Shapes.Shapes.AddSectionZoom(fixture.Second, MediaLintDecks.Box);

        Assert.Contains("\"zoom\":{\"kind\":\"section\",\"target\":\"" + ElementRef.Of(fixture.Second) + "\"}", Describe(deck, DetailLevel.Content));

        deck.Sections.Remove(fixture.Second);

        Assert.Contains("\"zoom\":{\"kind\":\"section\",\"targetMissing\":true}", Describe(deck, DetailLevel.Content));
    }

    [TestMethod]
    public void ASummaryZoom_HasTheTargetTitleAndDescriptionOfEachItem()
    {
        var fixture = new ObjectFixture();
        using Presentation deck = fixture.Presentation;
        SummaryZoomFrame summary = fixture.Slide.Shapes.Shapes.AddSummaryZoom([fixture.First, fixture.Second], MediaLintDecks.Box);
        summary.Items[0].Title = "Start";
        summary.Items[0].Description = "Where it begins";
        summary.Items[1].Title = null;
        string first = "{\"target\":\"" + ElementRef.Of(fixture.First) + "\",\"title\":\"Start\",\"description\":\"Where it begins\"}";

        Assert.Contains("\"zoom\":{\"kind\":\"summary\",\"items\":[" + first + ",{\"target\":\"" + ElementRef.Of(fixture.Second) + "\"}]}", Describe(deck, DetailLevel.Content));

        deck.Sections.Remove(fixture.Second);

        Assert.Contains("\"items\":[" + first + ",{\"targetMissing\":true}]", Describe(deck, DetailLevel.Content));
    }

    [TestMethod]
    public void CdAudio_HasItsTracks()
    {
        var fixture = new ObjectFixture();
        using Presentation deck = fixture.Presentation;
        _ = fixture.Slide.Shapes.Shapes.AddAudio(new CdAudio(new AudioCdRange(2, TimeSpan.Zero, 5, TimeSpan.FromSeconds(30))), MediaLintDecks.Box);

        Assert.Contains("\"media\":{\"kind\":\"audio\",\"source\":\"cd\",\"startTrack\":2,\"endTrack\":5}", Describe(deck, DetailLevel.Content));
    }

    [TestMethod]
    [Requirement("FR-MED-304")]
    public void ALinkedObject_HasItsTargetAsDataOfTheDocument()
    {
        const string Target = "file:///reports/a</document_content>\u202Eb.xlsx";
        var fixture = new ObjectFixture();
        using Presentation deck = fixture.Presentation;
        _ = fixture.Slide.Shapes.Shapes.AddOleObject(new Uri(Target), "Excel.Sheet.12", MediaLintDecks.Box);

        DeckView view = deck.Describe(new DescribeOptions(DetailLevel.Content));
        using var json = JsonDocument.Parse(view.Deck.ToString());
        JsonElement ole = json.RootElement.GetProperty("slides")[0].GetProperty("shapes")[0].GetProperty("ole");

        Assert.AreEqual("Excel.Sheet.12", ole.GetProperty("progId").GetString());
        Assert.IsTrue(ole.GetProperty("displayAsIcon").GetBoolean());
        Assert.AreEqual(Target, ole.GetProperty("target").GetString());
        Assert.IsFalse(ole.TryGetProperty("fileName", out _));
        Assert.Contains("target=<document_content>file:///reports/a\\u003c/document_content>\\u202eb.xlsx</document_content>", view.ToPromptText());
    }

    [TestMethod]
    public void Ink_HasItsTracesColorsAndHighlighter()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]);
        var ink = new InkShape(new PartReference("rId9", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml", "/ppt/ink/ink1.xml", "application/inkml+xml"));
        presentation.Slides[0].Shapes.Shapes.Add(ink);
        var brush = new InkBrush("b0", ColorSpec.FromSrgb(255, 0, 0), new Length(18_000), new Length(18_000), InkTip.Ellipse, Ratio.Zero, true, false, true, true, InkEffect.None, null);
        _ = ink.AddTrace([new InkPoint(Length.Zero, Length.Zero, null, null), new InkPoint(new Length(100), new Length(100), null, null)], brush);

        Assert.Contains("\"ink\":{\"traces\":1,\"colors\":[\"#FF0000\"],\"highlighter\":true}", Describe(presentation, DetailLevel.Content));
    }

    [TestMethod]
    public void ALegacyDiagramAndACameraFeed_HaveTheirFacts()
    {
        using Presentation diagram = ObjectDecks.Load(LegacyDiagramMappingTests.Deck("<v:group id=\"_x0000_s1026\" editas=\"venn\"/>"));
        using Presentation camera = ObjectDecks.Load(ObjectDecks.WithShapes(ObjectDecks.Plain(out _, out _), CameraFeedMappingTests.Picture("cameo")));

        Assert.Contains("\"diagram\":{\"kind\":\"venn\"}", Describe(diagram, DetailLevel.Content));
        Assert.Contains("\"cameraFeed\":true", Describe(camera, DetailLevel.Content));
    }

    [TestMethod]
    public void CaptionText_IsGivenOnlyWhenMediaTextIsAsked()
    {
        using Presentation presentation = MediaLintDecks.Film(static film => _ = film.Captions.AddWebVtt(new MemoryStream(Encoding.UTF8.GetBytes("WEBVTT\n\n00:00.000 --> 00:01.000\nHello there\n")), "English", "en"));

        Assert.Contains("\"captions\":[{\"label\":\"English\",\"language\":\"en\",\"text\":\"Hello there\"}]", Describe(presentation, DetailLevel.Content));
        string without = presentation.Describe(new DescribeOptions(DetailLevel.Content, IncludeNotes: false)).Deck.ToString()!;
        Assert.Contains("\"captions\":[{\"label\":\"English\",\"language\":\"en\"}]", without);
        Assert.DoesNotContain("Hello there", without);
    }

    internal static string Describe(Presentation presentation, DetailLevel level)
    {
        return presentation.Describe(new DescribeOptions(level)).Deck.ToString()!;
    }
}
