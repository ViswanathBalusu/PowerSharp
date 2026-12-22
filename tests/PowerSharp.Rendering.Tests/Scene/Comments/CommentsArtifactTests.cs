// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Notes;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Comments;

/// <summary>Comments are no part of the structure of a page (T24.10.04, FR-SCN-305), and notes pages have them too (T24.10.02, FR-SCN-300).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CommentsArtifactTests
{
    [TestMethod]
    [Requirement("FR-SCN-305")]
    public void ATaggedPage_HasTheAreaAndTheMarkersInLayoutArtifacts()
    {
        using TestSceneEnvironment scene = CreateDeck();

        ScenePage page = scene.BuildSlide(0, CommentsAreaTests.Options(CommentsPlacement.Right) with { Structure = StructureMode.Tagged });

        string structure = StructureDump.Of(page.DisplayList, text: true);
        string[] lines = structure.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("[On the] [slide]", structure);
        Assert.AreEqual(2, lines.Count(static line => line.TrimStart().StartsWith("Artifact Layout", StringComparison.Ordinal)));

        // Behind the last element of the structure there are only the artifacts, which hold the comment.
        string elements = string.Join('\n', lines.TakeWhile(static line => !line.TrimStart().StartsWith("Artifact", StringComparison.Ordinal)));
        Assert.DoesNotContain("Remark", elements);
        Assert.Contains("Remark", structure);
        AssertAreaIsOneArtifact(page, 960);
    }

    [TestMethod]
    [Requirement("FR-SCN-300")]
    [DataRow(CommentsPlacement.None, 540f, 720f)]
    [DataRow(CommentsPlacement.Right, 720f, 720f)]
    [DataRow(CommentsPlacement.Bottom, 540f, 936f)]
    public void ANotesPage_IsExtended(CommentsPlacement placement, float width, float height)
    {
        using TestSceneEnvironment scene = CreateDeck();

        ScenePage page = NotesPageTests.Build(scene, 0, new RenderOptions { PageLayout = new NotesPageLayout { Comments = placement } });

        Assert.AreEqual(new SizeF(width, height), page.DisplayList.PageSize);
        Assert.AreEqual(placement != CommentsPlacement.None, TestSceneEnvironment.Text(page).Contains("text \"Remark\"", StringComparison.Ordinal));
    }

    /// <summary>The slide of 960 points is 480 wide at (30, 60), so that the anchor (100, 200) is at (80, 160).</summary>
    [TestMethod]
    [Requirement("FR-SCN-304")]
    public void OnANotesPage_MarkersAreOnThePictureOfTheSlide()
    {
        using TestSceneEnvironment scene = CreateDeck();
        NotesPageTests.SlideImageOf(scene.Presentation.Slides[0].EnsureNotes()).Transform = new DeclaredTransform(
            new Point2D(Length.FromPoints(30), Length.FromPoints(60)), new Size2D(Length.FromPoints(480), Length.FromPoints(270)), null, null, null);

        ScenePage page = NotesPageTests.Build(scene, 0, new RenderOptions { PageLayout = new NotesPageLayout { Comments = CommentsPlacement.Right } });

        Command circle = page.Commands(Opcode.FillPath)[^1];
        RectangleF bounds = page.DisplayList.Resources[circle.AsFillPath().Path].Bounds;
        Assert.AreEqual(80, bounds.X + (bounds.Width / 2), 0.01);
        Assert.AreEqual(160, bounds.Y + (bounds.Height / 2), 0.01);
        Assert.AreEqual(12, bounds.Width, 0.01);
    }

    private static void AssertAreaIsOneArtifact(ScenePage page, float left)
    {
        int depth = 0;
        int areas = 0;
        foreach (Command command in page.DisplayList.Commands)
        {
            depth += command.Opcode == Opcode.BeginArtifact ? 1 : command.Opcode == Opcode.EndArtifact ? -1 : 0;
            if (command.Opcode == Opcode.FillPath && page.DisplayList.Resources[command.AsFillPath().Path].Bounds.X >= left)
            {
                Assert.AreEqual(1, depth);
                areas++;
            }
        }

        // The background and the badge.
        Assert.AreEqual(2, areas);
    }

    private static TestSceneEnvironment CreateDeck()
    {
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        Slide slide = scene.Presentation.Slides[0];
        TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "box").EnsureTextBody().SetText("On the slide");
        _ = CommentsAreaTests.Add(slide, scene.Presentation.CommentAuthors.Add("Ada", "A"), "Remark", 100, 200);
        return scene;
    }
}
