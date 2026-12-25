// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// The M2 step <c>render</c> (T02.04.05, FR-PLT-060): the first slide of the saved deck gets a title and is drawn 960 pixels wide as PNG, with the embedded font alone. The title is the only
/// thing on the slide, so the pixels that differ from the background prove that text was laid out and drawn.
/// </summary>
internal static class RenderSteps
{
    private const int Width = 960;

    /// <summary>Creates the step.</summary>
    /// <param name="state">The deck that <see cref="DocumentSteps"/> saved.</param>
    /// <returns>The step.</returns>
    internal static SmokeStep Create(DocumentState state)
    {
        return new SmokeStep("render", host => Render(state, host));
    }

    private static void Render(DocumentState state, ISmokeHost host)
    {
        using Presentation presentation = SmokeFont.Load(host, state.Saved!);
        Slide slide = presentation.Slides[0];
        AutoShape? title = slide.Shapes.Shapes.OfType<AutoShape>().FirstOrDefault(static shape => shape.Placeholder is not null && shape.TextBody is not null);
        SmokeFailureException.ThrowUnless(title is not null, "The first slide has no placeholder for text.");
        title!.TextBody!.SetText("Drawn without system fonts");

        FontOptions fonts = SmokeFont.Options(host);
        using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = Width, Format = RasterFormat.Png }, new RenderOptions { Fonts = fonts });
        int height = (int)Math.Round(Width * presentation.SlideSize.Height.Emu / (double)presentation.SlideSize.Width.Emu);
        CheckHeader(image.Encode().Span, height);
        double share = InkShare(image.Pixels);
        SmokeFailureException.ThrowUnless(share >= 0.01, FormattableString.Invariant($"Only {share:P2} of the pixels differ from the background."));
    }

    // The signature, and the width and height of the IHDR chunk, which is the first.
    private static void CheckHeader(ReadOnlySpan<byte> png, int height)
    {
        SmokeFailureException.ThrowUnless(png.Length > 33 && png.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]), "The file does not have the signature of PNG.");
        SmokeFailureException.ThrowUnless(png[12..16].SequenceEqual("IHDR"u8), "The first chunk is not IHDR.");
        int actualWidth = BinaryPrimitives.ReadInt32BigEndian(png[16..]);
        int actualHeight = BinaryPrimitives.ReadInt32BigEndian(png[20..]);
        SmokeFailureException.ThrowUnless(actualWidth == Width && actualHeight == height, $"The picture is {actualWidth} x {actualHeight} pixels and not {Width} x {height}.");
    }

    // The background is the pixel in the corner.
    private static double InkShare(RasterImage pixels)
    {
        int size = pixels.PixelFormat.GetBitsPerPixel() / 8;
        byte[] background = pixels.GetRowSpan(0)[..size].ToArray();
        int ink = 0;
        for (int row = 0; row < pixels.Height; row++)
        {
            ReadOnlySpan<byte> line = pixels.GetRowSpan(row);
            for (int column = 0; column < pixels.Width; column++)
            {
                ink += line.Slice(column * size, size).SequenceEqual(background) ? 0 : 1;
            }
        }

        return (double)ink / (pixels.Width * pixels.Height);
    }
}
