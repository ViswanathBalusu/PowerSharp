// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Web.Tests.Html5;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Gif;

/// <summary>Small shows for the tests of the GIF export, and what the tests read from its files.</summary>
internal static class GifShow
{
    /// <summary>Options for small and quick files.</summary>
    public static readonly GifExportOptions s_options = new()
    {
        FrameSize = new PixelSize(96, 54),
        TransitionFramesPerSecond = 10,
        DefaultSlideDuration = TimeSpan.FromMilliseconds(500),
        ClickStepDuration = TimeSpan.FromMilliseconds(200),
        AnimateShapes = true,
        Rendering = HtmlDeck.Hermetic(),
    };

    /// <summary>Two slides: a rectangle that fades in after a click, and a gradient that is pushed in for 400 ms.</summary>
    public static Presentation Create()
    {
        Presentation deck = Html5Deck.Create(2, 2);
        _ = Html5Deck.Add(deck, 0, 1, Html5Deck.s_fadeIn, ms: 300);
        AutoShape large = deck.Slides[1].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, HtmlDeck.Box(0, 200, 960, 340));
        large.Format.Fill = Gradient();
        SlideTransition transition = deck.Slides[1].GetOrCreateTransition();
        transition.Set(TransitionKind.Push);
        transition.Duration = TimeSpan.FromMilliseconds(400);
        return deck;
    }

    /// <summary>A gradient with far more colors than a palette holds.</summary>
    public static Fill Gradient()
    {
        return new GradientFill(
            [
                new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(250, 60, 20)),
                new GradientStop(Ratio.FromPercent(50), ColorSpec.FromSrgb(40, 200, 90)),
                new GradientStop(Ratio.FromPercent(100), ColorSpec.FromSrgb(20, 40, 240)),
            ],
            new LinearShading(Angle.FromDegrees(30), null),
            null,
            TileFlip.None,
            null);
    }

    public static byte[] Export(Presentation deck, GifExportOptions options, out GifExportResult result)
    {
        using var file = new MemoryStream();
        result = deck.SaveAsGif(file, options);
        Assert.AreEqual(file.Length, result.Summary.BytesWritten);
        return file.ToArray();
    }

    /// <summary>Gets the picture that a file shows at each hundredth of a second at which it changes, as start and pixels.</summary>
    public static List<(long Start, byte[] Pixels)> Play(byte[] file)
    {
        var shown = new List<(long, byte[])>();
        long start = 0;
        for (int i = 0, count = 1; i < count; i++)
        {
            using var image = RasterImage.Decode(file, new DecodeOptions { FrameIndex = i });
            count = image.Metadata.FrameDelays.Count;
            byte[] pixels = Html5Deck.ToRgba(image).Pixels.ToArray();
            if (shown.Count == 0 || !shown[^1].Item2.AsSpan().SequenceEqual(pixels))
            {
                shown.Add((start, pixels));
            }

            start += (long)(image.Metadata.FrameDelays[i].TotalMilliseconds / 10);
        }

        return shown;
    }
}
