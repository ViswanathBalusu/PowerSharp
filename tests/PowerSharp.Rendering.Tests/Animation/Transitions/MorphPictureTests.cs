// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>T20.23.03: pictures.</summary>
[TestClass]
[TestCategory("req:FR-ANI-573")]
public sealed class MorphPictureTests
{
    [TestMethod]
    public void SameImage_HasTheCropBetween()
    {
        using var probe = new MorphProbe();
        PictureFrame first = Add(probe, 0, s_halves);
        PictureFrame second = Add(probe, 1, s_halves);
        second.Fill = second.Fill with { SourceRect = new RelativeRect(Ratio.FromFraction(0.4), default, default, default) };

        PictureFill middle = MorphPictures.Mix(first.Fill, second.Fill, 0.5)!;
        Assert.AreEqual(0.2, middle.SourceRect!.Value.Left.ToFraction(), 1e-6);

        // The image is red to its middle and blue from there. With a fifth cut off at the left, the change is at 3/8 of the frame.
        using RasterImage image = probe.Draw(MorphProbe.Middle);
        Assert.IsGreaterThan(200, image.At(100 + (200 * 0.33), 150).Red);
        Assert.IsGreaterThan(200, image.At(100 + (200 * 0.42), 150).Blue);
        Assert.IsLessThan(60, image.At(100 + (200 * 0.42), 150).Red);
    }

    [TestMethod]
    public void DifferentImages_AreCrossFaded()
    {
        using var probe = new MorphProbe();
        PictureFrame first = Add(probe, 0, s_red);
        PictureFrame second = Add(probe, 1, s_blue);
        first.Name = second.Name = "!!picture";
        Assert.IsNull(MorphPictures.Mix(first.Fill, second.Fill, 0.5));

        using RasterImage image = probe.Draw(MorphProbe.Middle);
        (byte red, byte green, byte blue) = image.At(200, 150);
        Assert.AreEqual(128, red, 2);
        Assert.AreEqual(0, green, 1);
        Assert.AreEqual(128, blue, 2);
    }

    private static readonly byte[] s_halves = Png(static x => x < 50);
    private static readonly byte[] s_red = Png(static _ => true);
    private static readonly byte[] s_blue = Png(static _ => false);

    private static PictureFrame Add(MorphProbe probe, int slide, byte[] image)
    {
        return (slide == 0 ? probe.First : probe.Second).AddPicture(probe.Scene.Presentation.Images.Add(image).Reference, TestSceneEnvironment.Box(100, 100, 200, 100), PictureFit.Stretch);
    }

    private static byte[] Png(Func<int, bool> isRed)
    {
        using var image = RasterImage.Create(100, 50, PixelFormat.Rgb24);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            row.Clear();
            for (int x = 0; x < image.Width; x++)
            {
                row[(3 * x) + (isRed(x) ? 0 : 2)] = byte.MaxValue;
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return stream.ToArray();
    }
}
