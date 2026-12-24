// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>T30.22.04: one slide at any time.</summary>
[TestClass]
public sealed class SlideAnimationPlayerTests
{
    private static readonly int[] s_all = [1, 2, 3];
    private static readonly int[] s_shown = [1, 2];
    private static readonly int[] s_second = [2];
    private static readonly double[] s_durations = [2.0, 3.5, 3.0];
    private static readonly double[] s_starts = [0.5, 1.5];

    [TestMethod]
    [Requirement("FR-WEB-328")]
    public void CreatePlayers_Selection_HasOneForEachSlide()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        scene.Presentation.Slides[2].Hidden = true;

        Assert.AreSequenceEqual(s_shown, Slides(FrameShow.Options));
        Assert.AreSequenceEqual(s_all, Slides(FrameShow.Options with { IncludeHiddenSlides = true }));
        Assert.AreSequenceEqual(s_second, Slides(FrameShow.Options with { Pages = ExportPageSelection.Parse("2") }));

        int[] Slides(FrameGenerationOptions options)
        {
            return [.. FrameGenerator.CreatePlayers(scene.Presentation, options).Select(static player => player.Slide.Number)];
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-327")]
    public void Player_AnimatedSlide_HasItsTimes()
    {
        using TestSceneEnvironment scene = FrameShow.Create();

        SlideAnimationPlayer[] players = [.. FrameGenerator.CreatePlayers(scene.Presentation, FrameShow.Options)];
        SlideAnimationPlayer still = FrameGenerator.CreatePlayers(scene.Presentation, FrameShow.Options with { AnimateShapes = false, IncludeTransitions = false })[1];

        Assert.AreSequenceEqual(s_durations, players.Select(static player => player.Duration.TotalSeconds).ToArray());
        Assert.AreSequenceEqual(s_starts, players[1].StepStarts.Select(static start => start.TotalSeconds).ToArray());
        Assert.AreEqual(1, players[1].Timeline.ClickCount);
        Assert.AreSame(scene.Presentation.Slides[1], players[1].Slide);
        Assert.AreEqual(2.0, still.Duration.TotalSeconds);
        Assert.AreSequenceEqual(new[] { TimeSpan.Zero }, still.StepStarts.ToArray());
    }

    [TestMethod]
    [Requirement("FR-WEB-327")]
    public void GetDisplayList_AnyTime_IsMovedIntoTheShow()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        using SlideAnimationPlayer player = FrameGenerator.CreatePlayers(scene.Presentation, FrameShow.Options)[1];

        string start = Text(TimeSpan.Zero);
        string end = Text(player.Duration);

        Assert.AreEqual(start, Text(TimeSpan.MinValue));
        Assert.AreEqual(start, Text(TimeSpan.FromSeconds(1.4)));
        Assert.AreEqual(end, Text(TimeSpan.MaxValue));
        Assert.AreEqual(end, Text(TimeSpan.FromSeconds(2.5)));
        Assert.AreNotEqual(start, end);
        Assert.AreNotEqual(start, Text(TimeSpan.FromSeconds(2)));
        Assert.AreNotEqual(end, Text(TimeSpan.FromSeconds(2)));

        string Text(TimeSpan time)
        {
            return DisplayListTextWriter.ToText(player.GetDisplayList(time));
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-327")]
    public void RenderFrame_AnyOrder_DependsOnTheTimeOnly()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        using SlideAnimationPlayer player = FrameGenerator.CreatePlayers(scene.Presentation, FrameShow.Options)[1];
        TimeSpan[] times = [.. Enumerable.Range(0, 8).Select(static i => TimeSpan.FromSeconds(i * 0.5))];

        byte[][] forward = [.. times.Select(Draw)];
        byte[][] backward = [.. times.Reverse().Select(Draw).Reverse()];

        for (int i = 0; i < times.Length; i++)
        {
            Assert.AreSequenceEqual(forward[i], backward[i]);
        }

        byte[] Draw(TimeSpan time)
        {
            using RasterImage image = player.RenderFrame(time);
            return image.Pixels();
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-327")]
    public void RenderFrame_Options_GiveTheSize()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        using SlideAnimationPlayer player = FrameGenerator.CreatePlayers(scene.Presentation, FrameShow.Options)[0];

        using RasterImage own = player.RenderFrame(TimeSpan.Zero);
        using RasterImage small = player.RenderFrame(TimeSpan.Zero, new RasterOptions { Width = 32 });

        Assert.AreEqual((96, 54), (own.Width, own.Height));
        Assert.AreEqual((32, 18), (small.Width, small.Height));
    }

    [TestMethod]
    [Requirement("FR-WEB-327")]
    public void Player_ChangedPresentationOrDisposed_Throws()
    {
        using TestSceneEnvironment scene = FrameShow.Create();
        using SlideAnimationPlayer player = FrameGenerator.CreatePlayers(scene.Presentation, FrameShow.Options)[1];
        SlideAnimationPlayer disposed = FrameGenerator.CreatePlayers(scene.Presentation, FrameShow.Options)[0];
        disposed.Dispose();
        _ = player.GetDisplayList(TimeSpan.Zero);

        _ = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[1].Shapes.Shapes, 0, 0, 10, 10);

        _ = Assert.Throws<InvalidOperationException>(() => _ = player.GetDisplayList(TimeSpan.FromSeconds(2)));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => _ = disposed.GetDisplayList(TimeSpan.Zero));
    }
}
