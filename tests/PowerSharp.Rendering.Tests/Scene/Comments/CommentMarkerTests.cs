// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Comments;

/// <summary>The numbers of comments on the slide (T24.10.03, FR-SCN-304).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CommentMarkerTests
{
    [TestMethod]
    [Requirement("FR-SCN-304")]
    public void Markers_AreCenteredOnTheAnchors_AfterTheContent()
    {
        using TestSceneEnvironment scene = CreateDeck();

        ScenePage page = scene.BuildSlide(0, CommentsAreaTests.Options(CommentsPlacement.Right));

        // Without fonts the texts draw nothing. The last two fills are the markers.
        Command[] commands = page.DisplayList.Commands.ToArray();
        int lastElement = Array.FindLastIndex(commands, static command => command.Opcode == Opcode.EndElement);
        Command[] fills = [.. commands.Skip(lastElement).Where(static command => command.Opcode == Opcode.FillPath).TakeLast(2)];
        Vector2[] centers = [.. fills.Select(command => Center(page.DisplayList.Resources.Paths[command.AsFillPath().Path].Bounds))];
        Assert.AreNotEqual(-1, lastElement);
        Assert.HasCount(2, centers);
        Assert.AreEqual(0, Vector2.Distance(new Vector2(100, 50), centers[0]), 0.001);
        Assert.AreEqual(0, Vector2.Distance(new Vector2(200, 80), centers[1]), 0.001);
        Assert.AreEqual(Opcode.EndArtifact, commands[^1].Opcode);
    }

    [TestMethod]
    [Requirement("FR-SCN-304")]
    public void Markers_CanBeTurnedOff()
    {
        using TestSceneEnvironment scene = CreateDeck();

        ScenePage page = scene.BuildSlide(0, CommentsAreaTests.Options(CommentsPlacement.Right, new CommentsAreaOptions(MarkersOnSlide: false)));
        ScenePage none = scene.BuildSlide(0);

        // The comments area is the only artifact.
        Assert.HasCount(1, page.Commands(Opcode.BeginArtifact));
        Assert.IsEmpty(none.Commands(Opcode.BeginArtifact));
    }

    [TestMethod]
    [Requirement("FR-SCN-304")]
    public void Markers_AreNotInSharedLists()
    {
        using TestSceneEnvironment scene = CreateDeck();
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Masters[0].Shapes.Shapes, "shared");

        ScenePage with = scene.BuildSlide(0, CommentsAreaTests.Options(CommentsPlacement.Right));
        ScenePage without = scene.BuildSlide(0);

        Assert.HasCount(1, with.Commands(Opcode.DrawList));
        Assert.AreEqual(SharedCount(without), SharedCount(with));
    }

    private static int SharedCount(ScenePage page)
    {
        return page.DisplayList.Resources.SubLists[page.Commands(Opcode.DrawList)[0].AsDrawList(page.DisplayList.Payloads).SubList].CommandCount;
    }

    private static Vector2 Center(RectangleF bounds)
    {
        return new Vector2(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2));
    }

    private static TestSceneEnvironment CreateDeck()
    {
        var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "content");
        CommentAuthor ada = scene.Presentation.CommentAuthors.Add("Ada", "A");
        _ = CommentsAreaTests.Add(slide, ada, "One", 100, 50);
        _ = CommentsAreaTests.Add(slide, ada, "Two", 200, 80);
        return scene;
    }
}
