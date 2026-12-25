// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Paints;
using PowerSharp.Media;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.OverriddenElements;

/// <summary>The frames of videos at the time of the scene (T24.18.04, FR-SCN-431).</summary>
[TestClass]
[Requirement("FR-SCN-431")]
public sealed class MediaTimeTests
{
    private static readonly byte[] s_frame = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    [TestMethod]
    public void Frame_IsAskedForAtTheTime_AndDrawnInPlaceOfThePoster()
    {
        using TestSceneEnvironment scene = CreateDeck(out VideoFrame video);
        var source = new Source(s_frame);
        string poster = TestSceneEnvironment.Text(scene.BuildSlide(0));

        ScenePage page = scene.BuildSlide(0, Options(source, TimeSpan.FromSeconds(2.5)));

        Assert.AreEqual((video, TimeSpan.FromSeconds(2.5)), Assert.ContainsSingle(source.Calls));
        _ = Assert.ContainsSingle(page.Paints<ImagePaint>());
        Assert.AreNotEqual(poster, TestSceneEnvironment.Text(page));
    }

    [TestMethod]
    public void Frame_IsAskedForOnceInASession()
    {
        using TestSceneEnvironment scene = CreateDeck(out _);
        var source = new Source(s_frame);
        using RenderSession session = scene.NewSession(Options(source, TimeSpan.FromSeconds(1)));

        _ = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
        _ = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);

        Assert.HasCount(1, source.Calls);
    }

    [TestMethod]
    public void NoTime_NoSource_NoFrameOrNoPicture_DrawsThePoster()
    {
        using TestSceneEnvironment scene = CreateDeck(out _);
        string poster = TestSceneEnvironment.Text(scene.BuildSlide(0));
        var unused = new Source(s_frame);

        Assert.AreEqual(poster, TestSceneEnvironment.Text(scene.BuildSlide(0, Options(unused, null))));
        Assert.IsEmpty(unused.Calls);
        Assert.AreEqual(poster, TestSceneEnvironment.Text(scene.BuildSlide(0, Options(null, TimeSpan.Zero))));
        Assert.AreEqual(poster, TestSceneEnvironment.Text(scene.BuildSlide(0, Options(new Source(null), TimeSpan.Zero))));
        Assert.AreEqual(poster, TestSceneEnvironment.Text(scene.BuildSlide(0, Options(new Source([1, 2, 3]), TimeSpan.Zero))));
    }

    private static TestSceneEnvironment CreateDeck(out VideoFrame video)
    {
        var scene = new TestSceneEnvironment(slides: 1);
        video = FrameScene.Add(scene.Presentation.Slides[0], new VideoFrame(new LinkedMedia(ObjectTestScene.Link)) { Fill = ObjectTestScene.Picture(scene) });
        return scene;
    }

    private static RenderOptions Options(IVideoFrameSource? source, TimeSpan? time)
    {
        return new RenderOptions { Overrides = SceneOverrides.Empty with { MediaTime = time }, Contributors = SceneContributors.Default with { VideoFrames = source } };
    }

    private sealed class Source(byte[]? frame) : IVideoFrameSource
    {
        public List<(VideoFrame Video, TimeSpan Time)> Calls { get; } = [];

        public ReadOnlyMemory<byte>? GetFrame(VideoFrame video, TimeSpan time, CancellationToken cancellationToken)
        {
            Calls.Add((video, time));
            return frame;
        }
    }
}
