// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Comments;

[TestClass]
public sealed class CommentCollectorTests
{
    [TestMethod]
    public void Collect_OrdersByPositionThenTime_WithRepliesAndNumbers()
    {
        using var scene = new TestSceneEnvironment();
        Slide slide = scene.AddSlide();
        CommentAuthor author = scene.Presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor nobody = scene.Presentation.CommentAuthors.Add("Unknown", "");
        Comment lower = Add(slide, author, "lower", CommentStorage.Legacy, 1, 0, 50);
        Comment later = Add(slide, author, "later", CommentStorage.Modern, 3, 10, 20);
        Comment earlier = Add(slide, author, "earlier", CommentStorage.Legacy, 2, 10, 20);
        Comment right = Add(slide, author, "right", CommentStorage.Modern, 1, 30, 20);
        Comment anonymous = Add(slide, nobody, "anonymous", CommentStorage.Modern, 1, 0, 0);
        _ = later.AddReply(author, "second", Time(9));
        _ = later.AddReply(author, "first", Time(8));

        IReadOnlyList<CommentEntry> all = CommentCollector.Collect(slide, new CommentsAreaOptions());

        Assert.IsTrue(all.Select(entry => entry.Comment).SequenceEqual([anonymous, earlier, later, right, lower]));
        Assert.IsTrue(all.Select(entry => entry.Number).SequenceEqual([1, 2, 3, 4, 5]));
        Assert.AreEqual("first second", string.Join(' ', all[2].Replies.Select(reply => reply.Text)));

        IReadOnlyList<CommentEntry> filtered = CommentCollector.Collect(slide, new CommentsAreaOptions(ShowCommentsWithoutAuthor: false, IncludeReplies: false));

        Assert.IsTrue(filtered.Select(entry => entry.Comment).SequenceEqual([earlier, later, right, lower]));
        Assert.IsTrue(filtered.Select(entry => entry.Number).SequenceEqual([1, 2, 3, 4]));
        Assert.IsTrue(filtered.All(entry => entry.Replies.Count == 0));
    }

    private static DateTimeOffset Time(int hour)
    {
        return new DateTimeOffset(2024, 1, 1, hour, 0, 0, TimeSpan.Zero);
    }

    private static Comment Add(Slide slide, CommentAuthor author, string text, CommentStorage storage, int hour, double x, double y)
    {
        return slide.Comments.Add(author, text, new CommentOptions
        {
            Storage = storage,
            Created = Time(hour),
            Position = new Point2D(Length.FromPoints(x), Length.FromPoints(y)),
        });
    }
}
