// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Agent.Operations.Objects;
using PowerSharp.Tests.Media.Models;

namespace PowerSharp.Tests.Agent.Lint.Media;

/// <summary>The decks of the fixtures of PSL1501 to PSL1510: for each rule one with the finding and one without.</summary>
internal static class MediaLintDecks
{
    internal static Rect2D Box { get; } = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(3), Length.FromInches(2));

    internal static LintOptions OneMegabyte { get; } = new()
    {
        Rules = new Dictionary<string, LintRuleSettings> { ["PSL1505"] = new() { Thresholds = new Dictionary<string, double> { ["maxMegabytes"] = 1 } } },
    };

    internal static List<LintFinding> Findings(Presentation presentation, string rule, LintOptions? options = null)
    {
        return [.. new DeckLinter().Lint(presentation, options ?? LintOptions.Default).Findings.Where(finding => finding.RuleId == rule)];
    }

    internal static void Verify(string rule, Func<Presentation> positive, Func<Presentation> negative, bool fixes, LintOptions? options = null)
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = rule, Positive = positive, Negative = negative, SuggestsFix = fixes, Options = options });
    }

    internal static Presentation Plain()
    {
        return new ObjectFixture().Presentation;
    }

    internal static Presentation Sound()
    {
        Presentation presentation = MediaOps.Deck();
        presentation.Slides[0].Shapes.Shapes.Remove(MediaOps.Film(presentation));
        return presentation;
    }

    internal static Presentation Film(Action<VideoFrame> change)
    {
        Presentation presentation = MediaOps.Deck();
        change(MediaOps.Film(presentation));
        return presentation;
    }

    internal static Presentation Video(string contentType, int length = 3)
    {
        var deck = new ObjectFixture();
        _ = deck.Slide.Shapes.Shapes.AddVideo(new byte[length], Box, contentType);
        return deck.Presentation;
    }

    internal static Presentation WithPoster()
    {
        return Film(static film => film.SetPoster(film.Presentation!.Images.Add(Convert.FromBase64String(ObjectFixture.Png)).Reference));
    }

    internal static Presentation Control(bool present)
    {
        var deck = new ObjectFixture();
        if (present)
        {
            _ = deck.Slide.Controls.AddWindowsMediaPlayer(Box, new Uri("a.wmv", UriKind.Relative));
        }

        return deck.Presentation;
    }

    internal static Presentation Ole(bool asIcon)
    {
        var deck = new ObjectFixture();
        OleObjectFrame frame = deck.Slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(new byte[] { 1, 2, 3 }, "notes.txt"), Box);
        frame.Preview = null;
        frame.DisplayAsIcon = asIcon;
        return deck.Presentation;
    }

    internal static Presentation Zoom(bool hidden)
    {
        var deck = new ObjectFixture();
        _ = deck.Presentation.Slides.Add(deck.Deck.Layout);
        _ = deck.Slide.Shapes.Shapes.AddSlideZoom(deck.Other, Box);
        deck.Other.Hidden = hidden;
        return deck.Presentation;
    }

    internal static Presentation ModelDeck(bool withPoster)
    {
        var deck = new ObjectFixture();
        using var glb = new MemoryStream(AddModel3DTests.Glb("[-1,-1,-1]", "[1,1,1]"));
        Model3DFrame model = deck.Slide.Shapes.Shapes.AddModel3D(glb, Box);
        model.Poster = withPoster ? new PowerSharp.Formatting.PictureFill(new PowerSharp.Formatting.Blip(deck.Presentation.Images.Add(Convert.FromBase64String(ObjectFixture.Png)).Reference)) : null;
        return deck.Presentation;
    }
}
