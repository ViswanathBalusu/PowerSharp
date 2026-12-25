// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.CorpusGen;

/// <summary>
/// Builds the decks of spec 35 section 3.3 from a seed (FR-NFR-050): the same size class, seed and format give the same bytes on the same
/// library version.
/// </summary>
public static class CorpusGenerator
{
    /// <summary>The number of shapes of a slide of an XL deck.</summary>
    public const int TextSlideShapeCount = 20;

    private const int TextSlideGlyphsPerShape = 40;

    /// <summary>The time that every created and saved deck carries.</summary>
    private static readonly FixedTime s_time = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    /// <summary>Builds the deck of a size class in memory.</summary>
    /// <param name="size">The size class.</param>
    /// <param name="seed">The same seed gives the same deck.</param>
    /// <returns>The presentation; the caller disposes it.</returns>
    public static Presentation Create(SizeClass size, ulong seed = 1)
    {
        SizeClassSpec spec = SizeClasses.For(size);
        var random = new CorpusRandom(seed);
        Presentation presentation = CreateEmpty(seed);
        ImageReference[] pictures =
        [
            .. Enumerable.Range(0, spec.Pictures)
                .Select(_ => presentation.Images.Add(Jpeg(random.NextUInt64(), spec.PictureWidth, spec.PictureHeight, spec.Noise)).Reference),
        ];
        while (presentation.Slides.Count < spec.Slides)
        {
            _ = presentation.Slides.Add(presentation.Layouts[0]);
        }

        for (int i = 0; i < spec.Slides; i++)
        {
            Slide slide = presentation.Slides[i];
            if (size == SizeClass.XL)
            {
                // A quarter of the slides carries one of the pictures in place of a text shape.
                int step = spec.Slides / spec.Pictures;
                FillTextSlide(slide, random, i % step == 0 ? pictures[i / step] : null);
                continue;
            }

            var content = new SlideContent(Every(i, spec.Tables, spec.Slides, 0), Every(i, spec.Charts, spec.Slides, 1))
            {
                SmartArt = Every(i, spec.SmartArt, spec.Slides, 2),
                Video = Every(i, spec.Videos, spec.Slides, 3) ? Mp4(random.NextUInt64(), spec.VideoBytes) : default,
            };
            int first = i * TypicalSlide.PictureCount % spec.Pictures;
            TypicalSlide.Fill(slide, random, [pictures[first], pictures[(first + 1) % spec.Pictures]], content);
            if (spec.Notes)
            {
                slide.EnsureNotes().Text = random.Words(120);
            }
        }

        return presentation;
    }

    /// <summary>A deck without content whose identifiers and times depend on nothing but the seed.</summary>
    /// <param name="seed">The same seed gives the same deck.</param>
    /// <returns>The presentation; the caller disposes it.</returns>
    public static Presentation CreateEmpty(ulong seed)
    {
        return Presentation.Create(new CreateOptions { TimeProvider = s_time, IdSeed = Seed(seed) });
    }

    /// <summary>Builds the deck of a size class and saves it.</summary>
    /// <param name="size">The size class.</param>
    /// <param name="format">PPTX, PPT or ODP.</param>
    /// <param name="seed">The same seed gives the same bytes.</param>
    public static byte[] Generate(SizeClass size, DocumentFormat format = DocumentFormat.Pptx, ulong seed = 1)
    {
        using Presentation presentation = Create(size, seed);
        return Save(presentation, format);
    }

    /// <summary>Saves a generated deck with the fixed time, so that the bytes do not depend on the clock.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="format">The format.</param>
    /// <param name="layout">The services that draw charts and diagrams for formats that have no such objects; without them these are left out.</param>
    public static byte[] Save(Presentation presentation, DocumentFormat format, LayoutServices? layout = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        using var stream = new MemoryStream();
        presentation.Save(stream, format, new SaveOptions { TimeProvider = s_time, Layout = layout ?? LayoutServices.None });
        return stream.ToArray();
    }

    /// <summary>A JPEG picture: smooth gradients with noise, which compresses like a photograph.</summary>
    public static byte[] Jpeg(ulong seed, int width, int height, int noise)
    {
        var random = new CorpusRandom(seed);
        using var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        int red = random.Next(128);
        int green = random.Next(128);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            ulong bits = 0;
            for (int x = 0; x < width; x++)
            {
                if (x % 4 == 0)
                {
                    bits = random.NextUInt64();
                }

                row[x * 3] = (byte)(red + (x * 100 / width) + (int)((bits & 0xFF) * (ulong)noise / 256));
                row[(x * 3) + 1] = (byte)(green + (y * 100 / height) + (int)(((bits >> 8) & 0xFF) * (ulong)noise / 256));
                row[(x * 3) + 2] = (byte)(100 + (int)(((bits >> 16) & 0xFF) * (ulong)noise / 256));
                bits >>= 16;
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new JpegEncoderOptions { Quality = 85 });
        return stream.ToArray();
    }

    /// <summary>Bytes of the given length that are an MP4 by their first box. No player can play them; the library copies them.</summary>
    public static byte[] Mp4(ulong seed, int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 64);
        ReadOnlySpan<byte> fileType = "\0\0\0\u0018ftypisom\0\0\u0002\0isommp41"u8;
        byte[] data = new byte[length];
        fileType.CopyTo(data);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(fileType.Length), (uint)(length - fileType.Length));
        "mdat"u8.CopyTo(data.AsSpan(fileType.Length + 4));
        var random = new CorpusRandom(seed);
        for (int i = fileType.Length + 8; i + 8 <= length; i += 8)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(i), random.NextUInt64());
        }

        return data;
    }

    private static void FillTextSlide(Slide slide, CorpusRandom random, ImageReference? picture)
    {
        ShapeCollection shapes = slide.Shapes.Shapes;
        shapes.Clear();
        int texts = TextSlideShapeCount - (picture is null ? 0 : 1);
        for (int i = 0; i < texts; i++)
        {
            _ = shapes.AddTextBox(TypicalSlide.Box(20 + ((i % 2) * 464), 16 + ((i / 2) * 50), 456, 46), random.Words(TextSlideGlyphsPerShape));
        }

        if (picture is not null)
        {
            _ = shapes.AddPicture(picture.Value, TypicalSlide.Box(700, 420, 200, 100));
        }
    }

    // "count" of "slides" slides, evenly spread, starting at "offset".
    private static bool Every(int index, int count, int slides, int offset)
    {
        if (count == 0)
        {
            return false;
        }

        int step = slides / count;
        return index % step == Math.Min(offset, step - 1) && index / step < count;
    }

    private static Guid Seed(ulong seed)
    {
        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, seed);
        BinaryPrimitives.WriteUInt64BigEndian(bytes[8..], ~seed);
        return new Guid(bytes, bigEndian: true);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
