// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Agent.Operations.Pictures;

/// <summary>The deck and the values that the tests of the picture operations share: images at 96 DPI, 9,525 EMU a pixel.</summary>
internal static class PictureOps
{
    public static OperationTestKit Kit { get; } = new(new OperationEngine(OperationRegistry.Core));

    // One package for every deck, so that two decks differ only by what is done to them.
    private static readonly byte[] s_package = ObjectDecks.Plain(out _, out _);

    public static OperationTestKit Saved => Kit.WithSnapshot(static deck => Convert.ToBase64String(ObjectDecks.Save(deck)));

    public static string Uri(int width, int height)
    {
        return "data:image/png;base64," + Convert.ToBase64String(PictureDeck.Png(width, height));
    }

    public static ImageSourceSpecJson Source(int width, int height)
    {
        return new ImageSourceSpecJson { DataUri = Uri(width, height) };
    }

    /// <summary>A loaded deck of one slide with one picture of 400 by 200 pixels.</summary>
    public static Presentation Deck()
    {
        Presentation presentation = ObjectDecks.Load(s_package);
        PictureFrame frame = presentation.Slides[0].Shapes.Shapes.AddPicture(presentation.Images.Add(PictureDeck.Png(400, 200)).Reference);
        frame.Name = "Photo";

        // Read once: what is filled on first use must not count as a change.
        foreach (PowerSharp.Pictures.PresentationImage image in presentation.Images)
        {
            _ = image.Info;
            _ = image.Usages;
        }

        return presentation;
    }

    public static PictureFrame Photo(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<PictureFrame>().First();
    }

    public static string Ref(Shape shape)
    {
        return ElementRef.Of(shape).ToString();
    }

    public static string SlideRef(Presentation presentation)
    {
        return ElementRef.Of(presentation.Slides[0]).ToString();
    }

    /// <summary>Applies an operation that fails; it returns the first error, and the deck stays as it was.</summary>
    public static OpError Error(Presentation presentation, DeckOperation operation, ApplyOptions? options = null)
    {
        long version = presentation.Version;
        ApplyResult result = presentation.Apply([operation], options ?? ApplyOptions.Default);
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual(version, presentation.Version);
        return result.Errors[0];
    }
}
