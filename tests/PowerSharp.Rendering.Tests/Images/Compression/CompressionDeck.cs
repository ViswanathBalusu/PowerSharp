// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Images.Compression;

/// <summary>A deck with one slide and pictures of a noise-free gradient, which shrinks when it is scaled down.</summary>
internal sealed class CompressionDeck : IDisposable
{
    public const long Inch = 914_400;

    public const long Px = 9_525;

    public CompressionDeck()
    {
        Presentation = Presentation.Create();
        var master = new SlideMaster(Presentation);
        _ = Presentation.PageIds.AssignNewId(master);
        Presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(Presentation);
        _ = Presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        Slide = new Slide(Presentation);
        _ = Presentation.PageIds.AssignNewId(Slide);
        Presentation.Slides.AttachLast(Slide);
        Slide.Layout = layout;
    }

    public Presentation Presentation { get; }

    public Slide Slide { get; }

    // Pixels that do not compress well: the bytes fall with the pixel count.
    public static RasterImage Pattern(int width, int height, PixelFormat format = PixelFormat.Rgb24)
    {
        var image = RasterImage.Create(width, height, format);
        int bytes = format == PixelFormat.Rgba32 ? 4 : 3;
        uint state = 12345;
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width * bytes; x++)
            {
                state = (state * 1103515245) + 12345;
                row[x] = (byte)(state >> 24);
            }
        }

        return image;
    }

    public static byte[] Encode(RasterImage image, EncoderOptions options)
    {
        using var output = new MemoryStream();
        image.Encode(output, options);
        return output.ToArray();
    }

    public static byte[] Png(int width, int height)
    {
        using RasterImage image = Pattern(width, height);
        return Encode(image, new PngEncoderOptions());
    }

    public PresentationImage Add(byte[] data)
    {
        return Presentation.Images.Add(data);
    }

    public PictureFrame Picture(PresentationImage image, long width, long height, RelativeRect? crop = null)
    {
        PictureFrame frame = Slide.Shapes.Shapes.AddPicture(image.Reference, new Rect2D(new Length(0), new Length(0), new Length(width), new Length(height)), PictureFit.Stretch);
        if (crop is { } rect)
        {
            frame.Fill = frame.Fill with { SourceRect = rect };
        }

        return frame;
    }

    public PresentationImage ImageOf(PictureFrame frame)
    {
        return frame.Image!.Value.Resolve(Presentation);
    }

    public byte[] Save(PictureCompressionOptions? compression, LayoutServices services, Primitives.Diagnostics.DiagnosticsOptions? diagnostics = null)
    {
        var options = new SaveOptions { Layout = services, Pptx = new PptxSaveOptions { PictureCompression = compression } };
        if (diagnostics is not null)
        {
            options = options with { Diagnostics = diagnostics };
        }

        using var output = new MemoryStream();
        Presentation.Save(output, DocumentFormat.Pptx, options);
        return output.ToArray();
    }

    public void Dispose()
    {
        Presentation.Dispose();
    }
}
