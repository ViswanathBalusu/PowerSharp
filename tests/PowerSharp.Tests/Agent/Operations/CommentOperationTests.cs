// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the operations on comments (T07.20.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class CommentOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AddReplyEditResolveDelete_WorkOnModernComments()
    {
        (Presentation deck, _) = PartOps.Apply("""
            { "op": "addComment", "slide": "@B", "text": "Check the total.", "author": { "name": "Ada Lovelace" }, "as": "c" },
            { "op": "replyToComment", "comment": "$c", "text": "Done.", "author": { "name": "Grace Hopper", "initials": "GH" } },
            { "op": "editComment", "comment": "$c", "text": "Check the totals." },
            { "op": "resolveComment", "comment": "$c" }
            """);
        using (deck)
        {
            Comment comment = deck.Slides[1].Comments.Single();
            Assert.AreEqual("Check the totals.", comment.Text);
            Assert.AreEqual(CommentStatus.Resolved, comment.Status);
            Assert.AreEqual("AL", comment.Author.Initials);
            Assert.AreEqual("Done.", comment.Replies.Single().Text);
            Assert.AreEqual("GH", comment.Replies[0].Author.Initials);

            ApplyResult removed = Engine.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"deleteComment\", \"comment\": \"" + ElementRef.Of(comment) + "\" } ] }");
            Assert.AreEqual(ApplyStatus.Applied, removed.Status, ErrorText(removed));
            Assert.IsEmpty(deck.Slides[1].Comments);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Anchors_TakeShapesAndTextRangesOfTheSlide()
    {
        using Presentation probe = Deck();
        Shape shape = probe.Slides[1].Shapes.Shapes.First(static item => item is AutoShape { TextBody: not null });
        string target = ElementRef.Of(shape).ToString();
        string other = ElementRef.Of(probe.Slides[2].Shapes.Shapes[0]).ToString();

        (Presentation deck, _) = PartOps.Apply($$"""
            { "op": "addComment", "slide": "@B", "text": "Shape", "author": { "name": "Ada" }, "anchor": "{{target}}" },
            { "op": "addComment", "slide": "@B", "text": "Range", "author": { "name": "Ada" }, "anchor": "{{target}}/text@0..1" }
            """);
        using (deck)
        {
            Assert.IsInstanceOfType<ShapeAnchor>(deck.Slides[1].Comments[0].Anchor);
            var range = (TextRangeAnchor)deck.Slides[1].Comments[1].Anchor;
            Assert.AreEqual((0, 1, shape.Id), (range.Start, range.Length, range.ShapeId));
        }

        _ = Error($$"""{ "op": "addComment", "slide": "@B", "text": "x", "author": { "name": "Ada" }, "anchor": "{{other}}" }""", "PSA0720", "/anchor");
        _ = Error($$"""{ "op": "addComment", "slide": "@B", "text": "x", "author": { "name": "Ada" }, "anchor": "{{target}}", "storage": "legacy" }""", "PSA0720", "/anchor");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EmptyText_And_LegacyStatus_AreRefused()
    {
        _ = Error("""{ "op": "addComment", "slide": "@B", "text": "  ", "author": { "name": "Ada" } }""", "PSA0721", "/text");
        using Presentation deck = Deck();
        Comment legacy = deck.Slides[1].Comments.Add(deck.CommentAuthors.Add("Ada", "A"), "Old", new CommentOptions { Storage = CommentStorage.Legacy });

        ApplyResult result = Engine.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"resolveComment\", \"comment\": \"" + ElementRef.Of(legacy) + "\" } ] }");

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA0722", result.Errors[0].Code);
        StringAssert.Contains(result.Errors[0].Hint, "convertComments", StringComparison.Ordinal);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ConvertComments_ChangesTheStorageAndWarnsAboutLosses()
    {
        using Presentation deck = Deck();
        Comment comment = deck.Slides[1].Comments.Add(deck.CommentAuthors.Add("Ada", "A"), "New", new CommentOptions { Storage = CommentStorage.Modern });
        comment.Status = CommentStatus.Resolved;

        ApplyResult result = Engine.ApplyJson(deck, """{ "ops": [ { "op": "convertComments", "to": "legacy" } ] }""");

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        Assert.AreEqual(CommentStorage.Legacy, deck.Slides[1].Comments[0].Storage);
        CollectionAssert.Contains(Codes(result), "PS0721");
    }
}
