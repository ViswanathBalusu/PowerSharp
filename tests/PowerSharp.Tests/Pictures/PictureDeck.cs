// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Pictures;

/// <summary>A deck of one master, layout and slide, 12,192,000 by 6,858,000 EMU, and images whose headers state their size at 96 DPI (9,525 EMU a pixel).</summary>
internal sealed class PictureDeck : IDisposable
{
    public const long Px = 9_525;

    private PictureDeck(Presentation presentation, SlideLayout layout, Slide slide)
    {
        Presentation = presentation;
        Layout = layout;
        Slide = slide;
    }

    public Presentation Presentation { get; }

    public SlideLayout Layout { get; }

    public Slide Slide { get; }

    public ShapeCollection Shapes => Slide.Shapes.Shapes;

    public static PictureDeck Create(CreateOptions? options = null)
    {
        Presentation presentation = options is null ? Presentation.Create() : Presentation.Create(options);
        var master = new SlideMaster(presentation);
        _ = presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        _ = presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        var slide = new Slide(presentation);
        _ = presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        slide.Layout = layout;
        return new PictureDeck(presentation, layout, slide);
    }

    public static byte[] Png(int width, int height)
    {
        byte[] png = new byte[33];
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52];
        signature.CopyTo(png);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), height);
        png[24] = 8;
        png[25] = 6;
        return png;
    }

    // SOI, an Exif APP1 with the orientation alone, and a frame header.
    public static byte[] Jpeg(int width, int height, byte orientation)
    {
        byte[] jpeg =
        [
            0xFF, 0xD8,
            0xFF, 0xE1, 0, 34, 0x45, 0x78, 0x69, 0x66, 0, 0, 0x4D, 0x4D, 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, 0, 0, 0, 0,
            0xFF, 0xC0, 0, 17, 8, 0, 0, 0, 0, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1,
            0xFF, 0xD9,
        ];
        int frame = 2 + 36 + 5;
        BinaryPrimitives.WriteUInt16BigEndian(jpeg.AsSpan(frame), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(jpeg.AsSpan(frame + 2), (ushort)width);
        return jpeg;
    }

    public static Rect2D Box(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height));
    }

    public static (long X, long Y, long Width, long Height) FrameOf(Shape shape)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        return (frame.Offset.X.Emu, frame.Offset.Y.Emu, frame.Extent.Width.Emu, frame.Extent.Height.Emu);
    }

    public static (int L, int T, int R, int B) CropOf(PictureFrame frame)
    {
        var crop = CropInsets.FromRelativeRect(frame.Fill.SourceRect ?? RelativeRect.None);
        return (crop.Left.Units, crop.Top.Units, crop.Right.Units, crop.Bottom.Units);
    }

    public ImageReference Image(int width, int height)
    {
        return Presentation.Images.Add(Png(width, height)).Reference;
    }

    public AutoShape Placeholder(PlaceholderType type, Rect2D bounds)
    {
        var onLayout = new AutoShape { Placeholder = new Placeholder(type, 1) };
        Layout.Shapes.Shapes.Add(onLayout);
        onLayout.Transform = new DeclaredTransform(bounds.Location, bounds.Size, null, null, null);
        var onSlide = new AutoShape { Placeholder = new Placeholder(type, 1), Name = "Holder 5" };
        Shapes.Add(onSlide);
        return onSlide;
    }

    public void Dispose()
    {
        Presentation.Dispose();
    }
}
