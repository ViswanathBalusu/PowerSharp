// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>T14.23.02: the picture fields of each detail level, without image bytes (FR-IMG-651 to FR-IMG-653).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-651")]
[Requirement("FR-IMG-652")]
[Requirement("FR-IMG-653")]
public sealed class PictureViewTests
{
    [TestMethod]
    public void EachLevel_AddsItsFields()
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(400, 200), PictureDeck.Box(0, 0, 400 * PictureDeck.Px, 400 * PictureDeck.Px), PictureFit.Stretch);
        frame.SetCrop(new CropInsets(new Ratio(25_000), Ratio.Zero, Ratio.Zero, Ratio.Zero));
        frame.CropToShape(PresetShape.Ellipse);
        frame.SetLink(new Uri("cat.png", UriKind.Relative));
        frame.AltText = "A cat";

        string outline = Describe(deck, DetailLevel.Outline);
        string content = Describe(deck, DetailLevel.Content);
        string layout = Describe(deck, DetailLevel.Layout);
        string style = Describe(deck, DetailLevel.Style);
        string full = Describe(deck, DetailLevel.Full);

        Assert.DoesNotContain("\"image\"", outline);
        Assert.Contains("\"image\":\"" + deck.Presentation.Images.Find(frame.Image!.Value.Id)!.Ref + "\"", content);
        Assert.Contains("\"linked\":true", content);
        Assert.DoesNotContain("\"crop\"", content);
        Assert.Contains("\"crop\":{\"left\":0.25}", layout);
        Assert.Contains("\"geometry\":\"ellipse\"", layout);
        Assert.DoesNotContain("\"effectivePpi\"", layout);

        // 300 pixels of 400 over 400 pixels of frame at 96 DPI are 72 pixels an inch, and 200 over 400 are 48.
        Assert.Contains("\"effectivePpi\":48", style);
        Assert.Contains("\"naturalSize\":{\"cx\":3810000,\"cy\":1905000}", style);
        Assert.Contains("\"distortion\"", style);
        Assert.DoesNotContain("\"images\"", style);
        Assert.Contains("\"locks\":[\"noChangeAspect\"]", full);
        Assert.Contains("\"pixelWidth\":400,\"pixelHeight\":200", full);
        Assert.Contains("\"byteLength\":33", full);
        Assert.Contains("\"usedBy\":[\"", full);
        Assert.DoesNotContain("iVBOR", full);
        Assert.AreEqual(full, Describe(deck, DetailLevel.Full));
    }

    private static string Describe(PictureDeck deck, DetailLevel level)
    {
        return deck.Presentation.Describe(new DescribeOptions(level)).Deck.ToString()!;
    }
}
