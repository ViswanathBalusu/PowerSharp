// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-023")]
[Requirement("FR-MED-024")]
[Requirement("FR-MED-025")]
public sealed class MediaTimingValuesTests
{
    private static readonly string[] s_sorted = ["start", "b", "c", "a"];
    private static readonly string[] s_withoutB = ["start", "c", "a"];

    [TestMethod]
    public void Bookmarks_StaySortedByTime_AndKeepTheOrderOfEqualTimes()
    {
        VideoFrame frame = NewFrame(null);
        _ = frame.AddBookmark("a", Seconds(9));
        MediaBookmark b = frame.AddBookmark("b", Seconds(2));
        _ = frame.AddBookmark("c", Seconds(2));
        _ = frame.AddBookmark("start", TimeSpan.Zero);

        CollectionAssert.AreEqual(s_sorted, frame.Bookmarks.Select(static bookmark => bookmark.Name).ToArray());

        frame.RemoveBookmark(b);
        CollectionAssert.AreEqual(s_withoutB, frame.Bookmarks.Select(static bookmark => bookmark.Name).ToArray());
        _ = Assert.ThrowsExactly<ArgumentException>(() => frame.RemoveBookmark(b));
    }

    [TestMethod]
    public void Bookmarks_HaveUniqueNames()
    {
        VideoFrame frame = NewFrame(null);
        _ = frame.AddBookmark("a", Seconds(1));

        _ = Assert.ThrowsExactly<ArgumentException>(() => frame.AddBookmark("a", Seconds(2)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => frame.AddBookmark("a", TimeSpan.Zero));
        _ = Assert.ThrowsExactly<ArgumentException>(() => frame.AddBookmark("", Seconds(2)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.AddBookmark("b", Seconds(-1)));
        _ = frame.AddBookmark("A", Seconds(1));
        Assert.HasCount(2, frame.Bookmarks);
    }

    [TestMethod]
    public void AKnownDuration_BoundsEveryTime()
    {
        VideoFrame frame = NewFrame(Seconds(10));

        frame.Trim = new MediaTrim(Seconds(4), Seconds(6));
        frame.Fade = new MediaFade(Seconds(10), Seconds(10));
        _ = frame.AddBookmark("end", Seconds(10));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.Trim = new MediaTrim(Seconds(4), Seconds(7)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.Trim = new MediaTrim(TimeSpan.MaxValue, TimeSpan.MaxValue));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.Fade = new MediaFade(Seconds(11), default));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.Fade = new MediaFade(default, Seconds(11)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.AddBookmark("later", Seconds(11)));

        Assert.AreEqual(new MediaTrim(Seconds(4), Seconds(6)), frame.Trim);
    }

    [TestMethod]
    public void AnUnknownDuration_BoundsNothing()
    {
        VideoFrame frame = NewFrame(null);
        frame.Trim = new MediaTrim(Seconds(1_000), Seconds(1_000));
        Assert.AreEqual(Seconds(5_000), frame.AddBookmark("a", Seconds(5_000)).Time);
    }

    [TestMethod]
    public void Bookmarks_AreCopiedToAClone_AndThenIndependent()
    {
        using var presentation = Presentation.Create();
        ShapeCollection shapes = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes;
        VideoFrame frame = NewFrame(null);
        shapes.AttachLast(frame);
        _ = frame.AddBookmark("a", Seconds(1));
        long version = presentation.Version;

        VideoFrame clone = shapes.InsertClone(0, frame);
        _ = frame.AddBookmark("b", Seconds(2));

        Assert.HasCount(1, clone.Bookmarks);
        Assert.IsGreaterThan(version, presentation.Version);
    }

    private static TimeSpan Seconds(double seconds)
    {
        return TimeSpan.FromSeconds(seconds);
    }

    private static VideoFrame NewFrame(TimeSpan? duration)
    {
        if (duration is null)
        {
            return new VideoFrame(new LinkedMedia(new Uri("film.mp4", UriKind.Relative)));
        }

        MediaAsset asset = Presentation.Create().Media.Add(new byte[] { 1 }, "video/mp4");
        asset.Duration = duration;
        return new VideoFrame(new EmbeddedMedia(asset));
    }
}
