// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>T30.22.02: how the frames of a show are drawn.</summary>
[TestClass]
public sealed class FrameRendererTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("FR-WEB-322")]
    public void Generate_Images_HaveTheSizeAndTheLookOfTheMoment()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        var greens = new List<int>();

        foreach (RenderedFrame frame in FrameGenerator.Generate(scene.Presentation, FrameShow.Options))
        {
            using (frame)
            {
                Assert.IsNull(frame.DisplayList);
                Assert.AreEqual((96, 54), (frame.Image!.Width, frame.Image.Height));
                if (frame.Phase == FramePhase.Animation)
                {
                    greens.Add(byte.MaxValue - frame.Image.At(72, 27).Red);
                }
                else if (frame.SlideNumber == 1)
                {
                    Assert.AreEqual(((byte)255, (byte)0, (byte)0), frame.Image.At(20, 27));
                    Assert.AreEqual(((byte)255, (byte)255, (byte)255), frame.Image.At(72, 27));
                }
                else if (frame.Index == 45)
                {
                    Assert.AreEqual(((byte)0, (byte)255, (byte)0), frame.Image.At(72, 27));
                }
            }
        }

        Assert.HasCount(10, greens);
        Assert.AreEqual(0, greens[0]);
        Assert.AreEqual(128, greens[5], 2);
        Assert.AreSequenceEqual(greens.Order().ToArray(), greens.ToArray());
    }

    [TestMethod]
    [Requirement("FR-WEB-322")]
    public void Generate_NoFrameSize_IsTheSlideAt96Dpi()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        SizeF points = scene.BuildSlide(0).DisplayList.PageSize;

        using RenderedFrame frame = FrameGenerator.Generate(scene.Presentation, FrameShow.Options with { FrameSize = null }).Single();

        Assert.AreEqual(((int)Math.Round(points.Width * 96 / 72), (int)Math.Round(points.Height * 96 / 72)), (frame.Image!.Width, frame.Image.Height));
    }

    [TestMethod]
    [Requirement("FR-WEB-322")]
    [DataRow(96, 96)]
    [DataRow(200, 54)]
    public void Generate_OtherProportion_CentersTheSlideOnBlack(int width, int height)
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        FrameGenerationOptions options = FrameShow.Options with { FrameSize = new PixelSize(width, height) };

        using RenderedFrame frame = FrameGenerator.Generate(scene.Presentation, options).First();

        RasterImage image = frame.Image!;
        Assert.AreEqual((width, height), (image.Width, image.Height));
        Assert.AreEqual(((byte)0, (byte)0, (byte)0), image.At(1, 1));
        Assert.AreEqual(((byte)0, (byte)0, (byte)0), image.At(width - 2, height - 2));
        Assert.AreEqual(((byte)255, (byte)0, (byte)0), image.At((width / 2) - 10, height / 2));
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), image.At((width / 2) + 10, height / 2));
    }

    [TestMethod]
    [Requirement("RR-WEB-005")]
    [Requirement("FR-WEB-329")]
    public async Task GenerateAsync_AndPlayers_GiveTheSamePixels()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        IReadOnlyList<SlideAnimationPlayer> players = FrameGenerator.CreatePlayers(scene.Presentation, FrameShow.Options);
        using IEnumerator<RenderedFrame> sync = FrameGenerator.Generate(scene.Presentation, FrameShow.Options).GetEnumerator();
        int count = 0;

        await foreach (RenderedFrame frame in FrameGenerator.GenerateAsync(scene.Presentation, FrameShow.Options, TestContext.CancellationToken))
        {
            using (frame)
            {
                Assert.IsTrue(sync.MoveNext());
                using RenderedFrame other = sync.Current;
                Assert.AreEqual((frame.Index, frame.Time, frame.Duration, frame.Phase, frame.SameAsPrevious), (other.Index, other.Time, other.Duration, other.Phase, other.SameAsPrevious));
                Assert.AreSequenceEqual(frame.Image!.Pixels(), other.Image!.Pixels());
                if (frame.Phase != FramePhase.Transition)
                {
                    using RasterImage played = players[frame.SlideNumber - 1].RenderFrame(frame.SlideTime);
                    Assert.AreSequenceEqual(frame.Image!.Pixels(), played.Pixels());
                }

                count++;
            }
        }

        Assert.IsFalse(sync.MoveNext());
        Assert.AreEqual(28, count);
        foreach (SlideAnimationPlayer player in players)
        {
            player.Dispose();
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-323")]
    public async Task Generate_CanceledToken_StopsBeforeTheNextFrame()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        using var source = new CancellationTokenSource();
        using IEnumerator<RenderedFrame> sync = FrameGenerator.Generate(scene.Presentation, FrameShow.Lists, source.Token).GetEnumerator();
        await using IAsyncEnumerator<RenderedFrame> async = FrameGenerator.GenerateAsync(scene.Presentation, FrameShow.Lists, CancellationToken.None).GetAsyncEnumerator(source.Token);
        Assert.IsTrue(sync.MoveNext());
        Assert.IsTrue(await async.MoveNextAsync());

        await source.CancelAsync();

        _ = Assert.Throws<OperationCanceledException>(() => _ = sync.MoveNext());
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => _ = await async.MoveNextAsync());
    }

    [TestMethod]
    [Requirement("FR-WEB-323")]
    public void Generate_PresentationChangesMeanwhile_Fails()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        using IEnumerator<RenderedFrame> frames = FrameGenerator.Generate(scene.Presentation, FrameShow.Lists).GetEnumerator();
        Assert.IsTrue(frames.MoveNext());

        _ = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[1].Shapes.Shapes, 0, 0, 10, 10);

        _ = Assert.Throws<InvalidOperationException>(() => _ = frames.MoveNext());
    }

    [TestMethod]
    [Requirement("FR-WEB-323")]
    [DoNotParallelize]
    public void Generate_ManyFrames_KeepsNoneOfThem()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        FrameGenerationOptions options = FrameShow.Options with { FramesPerSecond = 30, FrameSize = new PixelSize(960, 540) };
        const long PictureSize = 960 * 540 * 4;
        long early = 0;
        long late = 0;
        int count = 0;

        foreach (RenderedFrame frame in FrameGenerator.Generate(scene.Presentation, options))
        {
            using (frame)
            {
                count++;
                if (count == 20)
                {
                    early = RetainedMemory.Read();
                }
                else if (count == 70)
                {
                    late = RetainedMemory.Read();
                }
            }
        }

        Assert.IsGreaterThan(70, count);
        Assert.IsLessThan(PictureSize * 2, late - early);
    }

    [TestMethod]
    [Requirement("FR-WEB-331")]
    public void Generate_Video_ShowsItsPoster()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ImageReference poster = scene.Presentation.Images.Add(RedPng()).Reference;
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 0, 0, 0, 8, (byte)'f', (byte)'t', (byte)'y', (byte)'p' }, TestSceneEnvironment.Box(0, 0, 960, 540), "video/mp4", poster);

        using RenderedFrame frame = FrameGenerator.Generate(scene.Presentation, FrameShow.Options).Single();

        Assert.AreEqual(((byte)255, (byte)0, (byte)0), frame.Image!.At(48, 27));
    }

    private static byte[] RedPng()
    {
        using var image = RasterImage.Create(16, 9, PixelFormat.Rgb24);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            row.Clear();
            for (int x = 0; x < row.Length; x += 3)
            {
                row[x] = byte.MaxValue;
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return stream.ToArray();
    }
}
