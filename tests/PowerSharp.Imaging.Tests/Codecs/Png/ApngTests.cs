// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// Tests of the animated PNG frames of the decoder (T14.02.06, FR-IMG-223, spec 14 section 6.4.5): frame selection by
/// <see cref="DecodeOptions.FrameIndex"/>, the dispose and blend operations, the default image that is or is not a frame, the frame
/// delays, the play count, the frame limit and damaged animation chunks. The files are assembled chunk by chunk from
/// <see cref="PngTestImage"/> and <see cref="PngTestChunks"/>; the sample files of the W3C Third Edition suite (TR-IMG-002) are not in
/// the corpus.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-223")]
public sealed class ApngTests
{
    private const int Size = 4;

    private static readonly int[] s_blue = [0, 0, 255, 255];

    private static readonly int[] s_red = [255, 0, 0, 255];

    private static readonly int[] s_green = [0, 255, 0, 255];

    private static readonly string[] s_ps1402 = ["PS1402"];

    private static readonly string[] s_ps1404 = ["PS1404"];

    private static readonly string[] s_ps1415 = ["PS1415"];

    private static readonly string[] s_ps1416 = ["PS1416"];

    private sealed record Frame(
        int X,
        int Y,
        int Width,
        int Height,
        int[] Color,
        byte Dispose = 0,
        byte Blend = 0,
        ushort DelayNumerator = 10,
        ushort DelayDenominator = 100);

    private static PngTestImage Solid(int width, int height, int[] color, byte depth = 8)
    {
        var image = new PngTestImage(width, height, 6, depth);
        foreach (int[] row in image.Samples)
        {
            for (int index = 0; index < row.Length; index++)
            {
                row[index] = color[index % 4];
            }
        }

        return image;
    }

    /// <summary>
    /// Assembles an APNG on a 4 × 4 canvas: IHDR, acTL, the optional fcTL of the default image, the IDAT chunks of a solid default image, and
    /// one fcTL and fdAT for every frame.
    /// </summary>
    private static byte[] Build(Frame? defaultFrame, int[] defaultColor, Frame[] frames, uint plays = 0, byte depth = 8, bool truncateFrames = false, uint? declaredFrames = null)
    {
        PngTestImage canvas = Solid(Size, Size, defaultColor, depth);
        List<byte[]> parts = [PngBytes.Ihdr(Size, Size, depth, 6)];
        parts.Add(PngTestChunks.Actl(declaredFrames ?? (uint)(frames.Length + (defaultFrame is null ? 0 : 1)), plays));
        uint sequence = 0;
        if (defaultFrame is not null)
        {
            parts.Add(Control(sequence++, defaultFrame));
        }

        foreach ((string type, byte[] data) in PngTestChunks.Parse(canvas.Encode()))
        {
            if (type == "IDAT")
            {
                parts.Add(PngBytes.Chunk("IDAT", data));
            }
        }

        foreach (Frame frame in frames)
        {
            parts.Add(Control(sequence++, frame));
            byte[] compressed = PngTestImage.Compress(Solid(frame.Width, frame.Height, frame.Color, depth).Scanlines());
            if (truncateFrames)
            {
                compressed = compressed[..(compressed.Length * 6 / 10)];
            }

            parts.Add(PngTestChunks.Fdat(sequence++, compressed));
        }

        parts.Add(PngBytes.Iend());
        return PngBytes.File([.. parts]);
    }

    private static byte[] Control(uint sequence, Frame frame)
    {
        return PngTestChunks.Fctl(sequence, (uint)frame.Width, (uint)frame.Height, (uint)frame.X, (uint)frame.Y, frame.DelayNumerator, frame.DelayDenominator, frame.Dispose, frame.Blend);
    }

    private static RasterImage Decode(byte[] file, int frameIndex, CollectingDiagnosticsSink? sink = null, ImageLimits? limits = null, PixelFormat? preferred = null)
    {
        return RasterImage.Decode(file, new DecodeOptions { FrameIndex = frameIndex, Diagnostics = sink, Limits = limits ?? ImageLimits.Default, PreferredFormat = preferred });
    }

    private static int[] Pixel(RasterImage image, int x, int y)
    {
        ReadOnlySpan<byte> row = image.GetRowSpan(y);
        return [row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]];
    }

    private static void AssertPixel(RasterImage image, int x, int y, int[] expected, int tolerance = 0)
    {
        int[] actual = Pixel(image, x, y);
        for (int channel = 0; channel < 4; channel++)
        {
            Assert.AreEqual(expected[channel], actual[channel], tolerance, $"pixel ({x}, {y}) channel {channel}: [{string.Join(',', actual)}]");
        }
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static readonly int[] s_clear = [0, 0, 0, 0];

    private static Frame Full(int[] color, byte dispose = 0, byte blend = 0)
    {
        return new Frame(0, 0, Size, Size, color, dispose, blend);
    }

    // ---- Frames, delays and play count ----

    [TestMethod]
    public void DefaultImageThatIsAFrame_CountsAsFrameZero()
    {
        byte[] file = Build(
            new Frame(0, 0, Size, Size, s_blue, DelayNumerator: 10, DelayDenominator: 100),
            s_blue,
            [new Frame(1, 1, 2, 2, s_red, DelayNumerator: 20, DelayDenominator: 100), new Frame(0, 0, 2, 2, s_green, DelayNumerator: 30, DelayDenominator: 1000)],
            plays: 3);

        using (RasterImage first = Decode(file, 0))
        {
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    AssertPixel(first, x, y, s_blue);
                }
            }

            CollectionAssert.AreEqual(
                new[] { TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(30) },
                first.Metadata.FrameDelays.ToArray());
            Assert.AreEqual(3, first.Metadata.LoopCount);
        }

        using RasterImage second = Decode(file, 1);
        Assert.AreEqual(PixelFormat.Rgba32, second.PixelFormat);
        AssertPixel(second, 0, 0, s_blue);
        AssertPixel(second, 1, 1, s_red);
        AssertPixel(second, 2, 2, s_red);
        AssertPixel(second, 3, 3, s_blue);
    }

    [TestMethod]
    public void DefaultImageThatIsNotAFrame_IsFrameZeroWithNoDelay_AndTheAnimationStartsOnATransparentCanvas()
    {
        byte[] file = Build(null, s_blue, [new Frame(1, 1, 2, 2, s_red, DelayNumerator: 5, DelayDenominator: 10), new Frame(0, 0, 1, 1, s_green, DelayNumerator: 7, DelayDenominator: 0)]);

        using RasterImage defaultImage = Decode(file, 0);
        AssertPixel(defaultImage, 0, 0, s_blue);
        CollectionAssert.AreEqual(
            new[] { TimeSpan.Zero, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(70) },
            defaultImage.Metadata.FrameDelays.ToArray());
        Assert.AreEqual(0, defaultImage.Metadata.LoopCount);

        using RasterImage first = Decode(file, 1);
        AssertPixel(first, 0, 0, s_clear);
        AssertPixel(first, 1, 1, s_red);
        AssertPixel(first, 3, 3, s_clear);

        using RasterImage second = Decode(file, 2);
        AssertPixel(second, 0, 0, s_green);
        AssertPixel(second, 1, 1, s_red);
    }

    [TestMethod]
    public void StillImage_HasOneFrame_AndNoDelays()
    {
        byte[] file = Solid(Size, Size, s_blue).Encode();
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, 0, sink);

        Assert.AreEqual(0, sink.Diagnostics.Count);
        Assert.IsEmpty(image.Metadata.FrameDelays);
        Assert.AreEqual(0, image.Metadata.LoopCount);
    }

    [TestMethod]
    public void FrameIndexBeyondTheLastFrame_SelectsTheLastWithPS1415()
    {
        byte[] file = Build(Full(s_blue), s_blue, [new Frame(0, 0, 2, 2, s_red)]);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, 9, sink);

        AssertPixel(image, 0, 0, s_red);
        AssertPixel(image, 3, 3, s_blue);
        CollectionAssert.AreEqual(s_ps1415, Codes(sink));
    }

    [TestMethod]
    public void FrameIndexBeyondAStillImage_SelectsTheImageWithPS1415()
    {
        byte[] file = Solid(Size, Size, s_blue).Encode();
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, 1, sink);

        AssertPixel(image, 2, 2, s_blue);
        CollectionAssert.AreEqual(s_ps1415, Codes(sink));
    }

    [TestMethod]
    public void MinusOneAndZero_BothGiveTheDefaultImage()
    {
        byte[] file = Build(Full(s_blue), s_blue, [new Frame(0, 0, 2, 2, s_red)]);

        using RasterImage minusOne = Decode(file, -1);
        using RasterImage zero = Decode(file, 0);

        CollectionAssert.AreEqual(minusOne.GetRowSpan(0).ToArray(), zero.GetRowSpan(0).ToArray());
        AssertPixel(zero, 0, 0, s_blue);
    }

    [TestMethod]
    public void DefaultImageOfAnAnimation_EqualsTheSameImageWithoutAnimationChunks()
    {
        byte[] animated = Build(Full(s_blue), s_blue, [new Frame(0, 0, 2, 2, s_red)]);
        byte[] still = Solid(Size, Size, s_blue).Encode();

        using RasterImage a = Decode(animated, 0);
        using RasterImage b = Decode(still, 0);

        Assert.AreEqual(b.PixelFormat, a.PixelFormat);
        for (int y = 0; y < Size; y++)
        {
            CollectionAssert.AreEqual(b.GetRowSpan(y).ToArray(), a.GetRowSpan(y).ToArray());
        }
    }

    // ---- Dispose and blend (spec 14 6.4.5) ----

    [TestMethod]
    public void DisposeBackground_ClearsTheRegionOfTheFrameBeforeTheNext()
    {
        byte[] file = Build(Full(s_blue), s_blue, [new Frame(0, 0, 2, 2, s_red, Dispose: 1), new Frame(2, 2, 2, 2, s_green)]);

        using RasterImage first = Decode(file, 1);
        AssertPixel(first, 0, 0, s_red);

        using RasterImage second = Decode(file, 2);
        AssertPixel(second, 0, 0, s_clear);
        AssertPixel(second, 1, 1, s_clear);
        AssertPixel(second, 2, 0, s_blue);
        AssertPixel(second, 2, 2, s_green);
    }

    [TestMethod]
    public void DisposePrevious_RestoresTheRegionBeforeTheNext()
    {
        byte[] file = Build(Full(s_blue), s_blue, [new Frame(0, 0, 2, 2, s_red, Dispose: 2), new Frame(2, 2, 2, 2, s_green)]);

        using RasterImage first = Decode(file, 1);
        AssertPixel(first, 0, 0, s_red);

        using RasterImage second = Decode(file, 2);
        AssertPixel(second, 0, 0, s_blue);
        AssertPixel(second, 1, 1, s_blue);
        AssertPixel(second, 2, 2, s_green);
    }

    [TestMethod]
    public void DisposePreviousOnTheFirstFrame_ActsAsBackground()
    {
        byte[] file = Build(Full(s_blue, dispose: 2), s_blue, [new Frame(1, 1, 2, 2, s_red)]);

        using RasterImage image = Decode(file, 1);

        AssertPixel(image, 0, 0, s_clear);
        AssertPixel(image, 1, 1, s_red);
    }

    [TestMethod]
    public void DisposeNone_KeepsTheFrameOnTheCanvas()
    {
        byte[] file = Build(Full(s_blue), s_blue, [new Frame(0, 0, 2, 2, s_red), new Frame(2, 2, 2, 2, s_green)]);

        using RasterImage image = Decode(file, 2);

        AssertPixel(image, 0, 0, s_red);
        AssertPixel(image, 2, 2, s_green);
        AssertPixel(image, 3, 0, s_blue);
    }

    [TestMethod]
    public void BlendSource_ReplacesTranslucentPixelsIncludingAlpha()
    {
        int[] translucent = [10, 20, 30, 40];
        byte[] file = Build(Full(s_blue), s_blue, [new Frame(1, 1, 2, 2, translucent)]);

        using RasterImage image = Decode(file, 1);

        AssertPixel(image, 1, 1, translucent);
        AssertPixel(image, 0, 0, s_blue);
    }

    [TestMethod]
    public void BlendOver_MixesTheFrameOverTheCanvas()
    {
        int[] half = [0, 255, 0, 128];
        byte[] file = Build(Full(s_blue), s_blue, [new Frame(1, 1, 2, 2, s_red), new Frame(0, 0, 2, 2, half, Blend: 1)]);

        using RasterImage image = Decode(file, 2);

        // Over blue: 128/255 green and 127/255 blue; over red at (1,1): 127/255 red.
        AssertPixel(image, 0, 0, [0, 128, 127, 255], 1);
        AssertPixel(image, 1, 1, [127, 128, 0, 255], 1);
        AssertPixel(image, 2, 2, s_red);
    }

    [TestMethod]
    public void BlendOver_OnATransparentCanvas_GivesTheFrame()
    {
        int[] half = [0, 255, 0, 128];
        byte[] file = Build(null, s_blue, [new Frame(0, 0, 2, 2, half, Blend: 1)]);

        using RasterImage image = Decode(file, 1);

        AssertPixel(image, 0, 0, half, 1);
        AssertPixel(image, 3, 3, s_clear);
    }

    [TestMethod]
    public void SixteenBitFrames_AreComposedAsRgba64()
    {
        int[] color = [0x1234, 0x5678, 0x9ABC, 0xFFFF];
        int[] base16 = [0, 0, 0xFFFF, 0xFFFF];
        byte[] file = Build(Full(base16), base16, [new Frame(1, 1, 2, 2, color)], depth: 16);

        using RasterImage image = Decode(file, 1);

        Assert.AreEqual(PixelFormat.Rgba64, image.PixelFormat);
        ReadOnlySpan<byte> row = image.GetRowSpan(1);
        Assert.AreEqual(0x1234, BinaryPrimitives.ReadUInt16LittleEndian(row[8..]));
        Assert.AreEqual(0x5678, BinaryPrimitives.ReadUInt16LittleEndian(row[10..]));
        Assert.AreEqual(0x9ABC, BinaryPrimitives.ReadUInt16LittleEndian(row[12..]));
        Assert.AreEqual(0xFFFF, BinaryPrimitives.ReadUInt16LittleEndian(row[14..]));
        Assert.AreEqual(0xFFFF, BinaryPrimitives.ReadUInt16LittleEndian(row[4..]));
    }

    [TestMethod]
    public void PreferredFormatThatAnAnimationFrameCannotGive_IsReportedWithPS1404()
    {
        byte[] file = Build(Full(s_blue), s_blue, [new Frame(0, 0, 2, 2, s_red)]);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, 1, sink, preferred: PixelFormat.Rgb24);

        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    // ---- Damage and limits ----

    [TestMethod]
    public void FrameOutsideTheCanvas_IsIgnoredWithPS1402_AndTheDefaultImageStillDecodes()
    {
        byte[] file = Build(null, s_blue, [new Frame(3, 3, 2, 2, s_red)]);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, 0, sink);

        AssertPixel(image, 0, 0, s_blue);
        Assert.IsEmpty(image.Metadata.FrameDelays);
        CollectionAssert.AreEqual(s_ps1402, Codes(sink));
    }

    [TestMethod]
    public void FirstFrameThatIsNotTheWholeCanvas_IsIgnoredWithPS1402()
    {
        byte[] file = Build(new Frame(0, 0, 2, 2, s_blue), s_blue, []);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, 0, sink);

        AssertPixel(image, 3, 3, s_blue);
        CollectionAssert.AreEqual(s_ps1402, Codes(sink));
    }

    [TestMethod]
    public void DisposeOrBlendAboveTheDefined_IsIgnoredWithPS1402()
    {
        byte[] file = Build(Full(s_blue), s_blue, [new Frame(0, 0, 2, 2, s_red, Dispose: 3)]);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, 0, sink);

        CollectionAssert.AreEqual(s_ps1402, Codes(sink));
        Assert.HasCount(1, image.Metadata.FrameDelays);
    }

    [TestMethod]
    public void DeclaredFrameCount_IsNotTrusted()
    {
        byte[] file = Build(Full(s_blue), s_blue, [new Frame(0, 0, 2, 2, s_red)], declaredFrames: 500);

        using RasterImage image = Decode(file, 0);

        Assert.HasCount(2, image.Metadata.FrameDelays);
    }

    [TestMethod]
    [Requirement("FR-IMG-701")]
    public void FramesAboveTheLimit_AreDroppedWithPS1416()
    {
        byte[] file = Build(null, s_blue, [new Frame(0, 0, 1, 1, s_red), new Frame(1, 0, 1, 1, s_red), new Frame(2, 0, 1, 1, s_red)]);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, 0, sink, new ImageLimits { MaxFrames = 2 });

        // The hidden default image and one animation frame; the limit counts the frames of the animation.
        Assert.IsLessThanOrEqualTo(3, image.Metadata.FrameDelays.Count);
        Assert.IsGreaterThanOrEqualTo(2, image.Metadata.FrameDelays.Count);
        CollectionAssert.AreEqual(s_ps1416, Codes(sink));
    }

    [TestMethod]
    public void TruncatedFrameData_KeepsTheDecodedRowsAndReportsPS1402()
    {
        byte[] file = BuildLarge();
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, 1, sink);

        Assert.AreEqual(32, image.Width);
        CollectionAssert.AreEqual(s_ps1402, Codes(sink));
    }

    // A 32 × 32 canvas with one frame whose data is cut off: hard-to-compress samples so that many rows survive.
    private static byte[] BuildLarge()
    {
        const int Large = 32;
        var canvas = new PngTestImage(Large, Large, 6, 8);
        var frame = new PngTestImage(Large, Large, 6, 8);
        List<byte[]> parts = [PngBytes.Ihdr(Large, Large, 8, 6), PngTestChunks.Actl(1, 0)];
        foreach ((string type, byte[] data) in PngTestChunks.Parse(canvas.Encode()))
        {
            if (type == "IDAT")
            {
                parts.Add(PngBytes.Chunk("IDAT", data));
            }
        }

        parts.Add(PngTestChunks.Fctl(0, Large, Large, 0, 0, 1, 10, 0, 0));
        byte[] compressed = PngTestImage.Compress(frame.Scanlines(filter: (_, _) => 0));
        parts.Add(PngTestChunks.Fdat(1, compressed[..(compressed.Length * 6 / 10)]));
        parts.Add(PngBytes.Iend());
        return PngBytes.File([.. parts]);
    }
}
