// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.AgentInterface;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Vision;

/// <summary>How two images are compared (FR-AIX-175).</summary>
public sealed record VisionDiffOptions
{
    /// <summary>
    /// Gets how much the red, green or blue value of a pixel may differ, from 0 to 254: 8 unless given, which leaves out changes that nobody sees. JPEG images
    /// need more, about 40.
    /// </summary>
    public int Tolerance { get; init; } = 8;

    internal void Validate()
    {
        if (Tolerance is < 0 or > 254)
        {
            throw new ArgumentOutOfRangeException(nameof(Tolerance), Tolerance, "The tolerance must be from 0 to 254.");
        }
    }
}

/// <summary>What differs between two images of a slide.</summary>
public sealed class VisionDiff
{
    internal VisionDiff(VisionImage image, long changedPixels, IReadOnlyList<PixelBounds> regions, IReadOnlyList<ElementRef> changedRefs)
    {
        Image = image;
        ChangedPixels = changedPixels;
        Regions = regions;
        ChangedRefs = changedRefs;
    }

    /// <summary>Gets the later image with an outline around each region that changed.</summary>
    public VisionImage Image { get; }

    /// <summary>Gets how many pixels differ by more than the tolerance.</summary>
    public long ChangedPixels { get; }

    /// <summary>Gets the regions that changed, from top to bottom, without their outlines. They do not overlap.</summary>
    public IReadOnlyList<PixelBounds> Regions { get; }

    /// <summary>
    /// Gets the shapes that were changed, added or removed: those of the later image back to front, then the removed ones. Of a group, only the members that
    /// changed are here.
    /// </summary>
    public IReadOnlyList<ElementRef> ChangedRefs { get; }
}

internal static class DiffRenderer
{
    // Changes closer than this are one region, so that the letters of a word are.
    private const int Block = 12;
    private const int OutlineGap = 2;
    private const int OutlineWidth = 3;
    private static readonly Rgba32 s_outline = new(0xE6, 0x00, 0x7E, 255);
    private static readonly Rgba32 s_edge = new(255, 255, 255, 255);

    internal static VisionDiff Compare(VisionImage before, VisionImage after, VisionDiffOptions options)
    {
        options.Validate();
        IReadOnlyDictionary<ElementRef, ShapeFingerprint> earlier = RequirePlain(before, nameof(before));
        IReadOnlyDictionary<ElementRef, ShapeFingerprint> later = RequirePlain(after, nameof(after));
        if (before.Width != after.Width || before.Height != after.Height || before.Region != after.Region)
        {
            throw new ArgumentException("The images show different regions of the slide or have different sizes; render both with the same options.", nameof(after));
        }

        using RasterImage old = Decode(before);
        using RasterImage image = Decode(after);
        long pixels = FindChanges(old, image, options.Tolerance, out PixelBounds?[] blocks, out int columns);
        List<PixelBounds> regions = GetRegions(blocks, columns);
        foreach (PixelBounds region in regions)
        {
            Outline(image, region);
        }

        using var output = new MemoryStream();
        image.Encode(output, after.Format == VisionImageFormat.Jpeg ? new JpegEncoderOptions(EmbedProfile: false) : new PngEncoderOptions(PngColorMode.Rgba));
        var marked = new VisionImage(output.ToArray(), after.Width, after.Height, after.Format)
        {
            Scale = after.Scale,
            Region = after.Region,
            DeckVersion = after.DeckVersion,
            Slide = after.Slide,
        };
        return new VisionDiff(marked, pixels, regions, SlideFingerprint.Compare(earlier, later));
    }

    private static IReadOnlyDictionary<ElementRef, ShapeFingerprint> RequirePlain(VisionImage image, string name)
    {
        return image.Fingerprints
            ?? throw new ArgumentException("The image is not a plain image of a slide; render it with VisionRenderOptions.Marks off.", name);
    }

    private static RasterImage Decode(VisionImage image)
    {
        return RasterImage.Decode(image.Data.Span, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
    }

    // For each block of the image, the rectangle of its pixels that differ.
    private static long FindChanges(RasterImage before, RasterImage after, int tolerance, out PixelBounds?[] blocks, out int columns)
    {
        columns = ((after.Width - 1) / Block) + 1;
        blocks = new PixelBounds?[columns * (((after.Height - 1) / Block) + 1)];
        long count = 0;
        for (int y = 0; y < after.Height; y++)
        {
            ReadOnlySpan<byte> a = before.GetRowSpan(y)[..(after.Width * 4)];
            ReadOnlySpan<byte> b = after.GetRowSpan(y)[..(after.Width * 4)];
            if (a.SequenceEqual(b))
            {
                continue;
            }

            for (int x = 0; x < after.Width; x++)
            {
                int i = x * 4;
                if (Math.Abs(a[i] - b[i]) > tolerance || Math.Abs(a[i + 1] - b[i + 1]) > tolerance || Math.Abs(a[i + 2] - b[i + 2]) > tolerance)
                {
                    count++;
                    ref PixelBounds? block = ref blocks[(y / Block * columns) + (x / Block)];
                    var pixel = new PixelBounds(x, y, 1, 1);
                    block = block?.Unite(pixel) ?? pixel;
                }
            }
        }

        return count;
    }

    private static List<PixelBounds> GetRegions(PixelBounds?[] blocks, int columns)
    {
        // Blocks that touch, also at a corner, are one region.
        var regions = new List<PixelBounds>();
        var open = new Stack<int>();
        for (int start = 0; start < blocks.Length; start++)
        {
            if (blocks[start] is not { } region)
            {
                continue;
            }

            blocks[start] = null;
            open.Push(start);
            while (open.TryPop(out int at))
            {
                int row = at / columns;
                int column = at % columns;
                for (int r = Math.Max(row - 1, 0); r <= row + 1 && r * columns < blocks.Length; r++)
                {
                    for (int c = Math.Max(column - 1, 0); c <= Math.Min(column + 1, columns - 1); c++)
                    {
                        int next = (r * columns) + c;
                        if (blocks[next] is { } part)
                        {
                            region = region.Unite(part);
                            blocks[next] = null;
                            open.Push(next);
                        }
                    }
                }
            }

            regions.Add(region);
        }

        // Rectangles around regions can overlap although the regions do not.
        for (int i = 0; i < regions.Count; i++)
        {
            for (int k = i + 1; k < regions.Count; k++)
            {
                if (regions[i].Intersects(regions[k]))
                {
                    regions[i] = regions[i].Unite(regions[k]);
                    regions.RemoveAt(k);
                    k = i;
                }
            }
        }

        regions.Sort(static (a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        return regions;
    }

    // A line between two white ones around the region, so that it shows on every background.
    private static void Outline(RasterImage image, PixelBounds region)
    {
        for (int i = 0; i < OutlineWidth + 2; i++)
        {
            Rgba32 color = i is 0 or OutlineWidth + 1 ? s_edge : s_outline;
            PixelBounds frame = region.Inflate(OutlineGap + i);
            for (int x = Math.Max(frame.X, 0); x < Math.Min(frame.Right, image.Width); x++)
            {
                Set(image, x, frame.Y, color);
                Set(image, x, frame.Bottom - 1, color);
            }

            for (int y = Math.Max(frame.Y, 0); y < Math.Min(frame.Bottom, image.Height); y++)
            {
                Set(image, frame.X, y, color);
                Set(image, frame.Right - 1, y, color);
            }
        }
    }

    private static void Set(RasterImage image, int x, int y, Rgba32 color)
    {
        if (x >= 0 && y >= 0 && x < image.Width && y < image.Height)
        {
            Span<byte> pixel = image.GetRowSpan(y).Slice(x * 4, 4);
            pixel[0] = color.R;
            pixel[1] = color.G;
            pixel[2] = color.B;
            pixel[3] = 255;
        }
    }
}
