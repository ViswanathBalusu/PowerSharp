// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>The nodes that play sounds and videos (T20.06.05).</summary>
[TestClass]
[Requirement("FR-ANI-110")]
[Requirement("FR-ANI-111")]
[Requirement("FR-ANI-112")]
public sealed class MediaTimeNodeTests
{
    [TestMethod]
    public void Values_AreCheckedAndCounted()
    {
        using Presentation presentation = AnimationDeck.Create();
        var node = new MediaTimeNode(MediaNodeKind.Video);
        presentation.Slides[0].GetOrCreateTiming().Root.Timing.Children.Add(node);
        long version = presentation.Version;
        node.FullScreen = true;
        node.Volume = Ratio.FromPercent(25);
        node.Mute = true;
        node.NumberOfSlides = 3;
        node.ShowWhenStopped = false;
        node.Target = new ShapeTarget(2);
        node.Mute = true;

        Assert.AreEqual(version + 6, presentation.Version);
        Assert.AreEqual((true, 25_000, true, 3u, false), (node.FullScreen, node.Volume!.Value.Units, node.Mute, node.NumberOfSlides, node.ShowWhenStopped));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => node.IsNarration = true);
        _ = Assert.ThrowsExactly<InvalidOperationException>(static () => new MediaTimeNode(MediaNodeKind.Audio).FullScreen = true);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => node.Volume = Ratio.FromPercent(101));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => node.NumberOfSlides = 0);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new MediaTimeNode((MediaNodeKind)2));
    }

    [TestMethod]
    public void TheFrame_IsTheOneThatTheTargetNames()
    {
        using Presentation presentation = AnimationDeck.Create();
        Slide slide = presentation.Slides[0];
        MediaFrame frame = slide.Shapes.Shapes.AddAudio(new LinkedMedia(new Uri("https://example.com/a.mp3")), new(default, default, new(100), new(100)));
        var node = new MediaTimeNode(MediaNodeKind.Audio) { Target = new ShapeTarget(frame.Id) };
        Assert.IsNull(node.FindFrame());
        slide.GetOrCreateTiming().Root.Timing.Children.Add(node);

        Assert.AreSame(frame, node.FindFrame());
        node.Target = new ShapeTarget(slide.Shapes.Shapes[0].Id);
        Assert.IsNull(node.FindFrame());
        node.Target = new SlideTarget();
        Assert.IsNull(node.FindFrame());
    }

    [TestMethod]
    [DataRow(77)]
    [DataRow(2)]
    public void ATarget_ThatIsNoMediaFrame_IsReportedAndKept(int shape)
    {
        string media = "<p:video><p:cMediaNode><p:cTn id=\"2\"/><p:tgtEl><p:spTgt spid=\"" + shape + "\"/></p:tgtEl></p:cMediaNode></p:video>";
        (SlideTiming timing, string codes) = TimingFixtures.Read(media);

        Assert.AreEqual("PS2001", codes);
        Assert.AreEqual(new ShapeTarget((uint)shape), ((MediaTimeNode)timing.FindNode(2)!).Target);
    }
}
