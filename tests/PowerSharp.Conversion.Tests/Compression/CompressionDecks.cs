// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Conversion.Tests.Compression;

/// <summary>Decks, images and fonts for the compression tests, the same on every run.</summary>
internal static class CompressionDecks
{
    internal const long Inch = 914_400;

    internal static Presentation Create()
    {
        var presentation = Presentation.Create();
        while (presentation.Slides.Count > 1)
        {
            presentation.Slides.RemoveAt(1);
        }

        if (presentation.Slides.Count == 0)
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        }

        return presentation;
    }

    internal static Rect2D Inches(double x, double y, double width, double height)
    {
        return new Rect2D(new Length((long)(x * Inch)), new Length((long)(y * Inch)), new Length((long)(width * Inch)), new Length((long)(height * Inch)));
    }

    /// <summary>An image without equal areas, so that its files are large.</summary>
    internal static RgbaImage Noise(int width, int height, byte alpha = 255)
    {
        var image = new RgbaImage(width, height);
        uint state = 12345;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                state = (state * 1_664_525) + 1_013_904_223;
                byte noise = (byte)((state >> 24) & 31);
                image[x, y] = ((byte)((x * 200 / width) + noise), (byte)((y * 200 / height) + noise), (byte)(100 + noise), alpha);
            }
        }

        return image;
    }

    internal static byte[] Png(int width, int height, byte alpha = 255)
    {
        return TestPng.Write(Noise(width, height, alpha));
    }

    internal static byte[] Jpeg(int width, int height, int quality = 95)
    {
        using var image = RasterImage.Decode(Png(width, height));
        using var output = new MemoryStream();
        image.Encode(output, new JpegEncoderOptions(quality));
        return output.ToArray();
    }

    /// <summary>Adds a picture that stretches the image to its bounds.</summary>
    internal static PictureFrame Add(Slide slide, PresentationImage image, Rect2D bounds, RelativeRect? crop = null)
    {
        PictureFrame frame = slide.Shapes.Shapes.AddPicture(image.Reference, bounds, PictureFit.Stretch);
        frame.Fill = new PictureFill(new Blip(image.Reference), crop, new StretchMode(null));
        return frame;
    }

    internal static RelativeRect Crop(double left, double top, double right, double bottom)
    {
        return new RelativeRect(Percent(left), Percent(top), Percent(right), Percent(bottom));
    }

    internal static Presentation Reload(Presentation presentation)
    {
        using var stream = new MemoryStream();
        Converter.Convert(presentation, stream, ExportFormat.Pptx);
        return Presentation.Load(new MemoryStream(stream.ToArray()));
    }

    /// <summary>Makes a font with the characters U+0020 to U+007E.</summary>
    internal static byte[] Font(string family, int fsType = 0)
    {
        const int Glyphs = 96;
        byte[] name = Encoding.BigEndianUnicode.GetBytes(family);
        byte[] style = Encoding.BigEndianUnicode.GetBytes("Regular");
        (string Tag, byte[] Data)[] tables =
        [
            ("OS/2", Words([4, 500, 400, 5, fsType, .. new int[11], 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x40, 0x20, 0x7E, 800, -200, 0, 800, 200, 0, 0, 0, 0, 500, 700, 0, 0x20, 0])),
            ("cmap", Words([0, 1, 3, 1, 0, 12, 4, 32, 0, 4, 0, 0, 0, 0x7E, 0xFFFF, 0, 0x20, 0xFFFF, 1 - 0x20, 1, 0, 0])),
            ("glyf", new byte[4]),
            ("head", Words([1, 0, 1, 0, 0, 0, 0x5F0F, 0x3CF5, 0, 1000, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 500, 700, 0, 8, 2, 0, 0])),
            ("hhea", Words([1, 0, 800, -200, 0, 500, 0, 0, 500, 1, 0, 0, 0, 0, 0, 0, 0, Glyphs])),
            ("hmtx", Words([.. Enumerable.Range(0, Glyphs * 2).Select(static i => i % 2 == 0 ? 500 : 0)])),
            ("loca", new byte[(Glyphs + 1) * 2]),
            ("maxp", Words([1, 0, Glyphs, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0])),
            ("name", [.. Words([0, 2, 30, 3, 1, 0x409, 1, name.Length, 0, 3, 1, 0x409, 2, style.Length, name.Length]), .. name, .. style]),
            ("post", Words([3, .. new int[15]])),
        ];
        var directory = new List<byte>(Words([1, 0, tables.Length, 0, 0, 0]));
        var body = new List<byte>();
        foreach ((string tag, byte[] data) in tables)
        {
            byte[] record = new byte[16];
            _ = Encoding.ASCII.GetBytes(tag, record);
            BinaryPrimitives.WriteInt32BigEndian(record.AsSpan(8), 12 + (16 * tables.Length) + body.Count);
            BinaryPrimitives.WriteInt32BigEndian(record.AsSpan(12), data.Length);
            directory.AddRange(record);
            body.AddRange(data);
            body.AddRange(new byte[-body.Count & 3]);
        }

        return [.. directory, .. body];
    }

    private static Ratio Percent(double value)
    {
        return new Ratio((int)(value * Ratio.UnitsPerWhole / 100));
    }

    private static byte[] Words(int[] values)
    {
        byte[] bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * 2), unchecked((ushort)values[i]));
        }

        return bytes;
    }
}
