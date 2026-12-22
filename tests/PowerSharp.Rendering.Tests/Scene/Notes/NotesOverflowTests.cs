// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Scene.Notes;

/// <summary>Notes that are longer than their placeholder and are cut off there (T24.09.04, FR-SCN-283).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NotesOverflowTests
{
    [TestMethod]
    [Requirement("FR-SCN-283")]
    public void OverflowingNotes_AreClippedAndReportedOnce()
    {
        (ScenePage page, OverflowInfo? overflow, int reports) = Build(60);

        Assert.IsNotNull(overflow);
        Assert.IsGreaterThan(0, overflow.HiddenLineCount);
        Assert.IsLessThan(60, overflow.HiddenLineCount);
        Assert.AreEqual(1, reports);
        string text = TestSceneEnvironment.Text(page);
        Assert.AreEqual(60 - overflow.HiddenLineCount, text.Split("text \"Line\"").Length - 1);

        // The slide has the other clip.
        Assert.HasCount(2, page.Commands(Opcode.PushClip));
    }

    [TestMethod]
    [Requirement("FR-SCN-283")]
    public void FittingNotes_AreNotClipped()
    {
        (ScenePage page, OverflowInfo? overflow, int reports) = Build(3);

        Assert.IsNull(overflow);
        Assert.AreEqual(0, reports);
        Assert.HasCount(1, page.Commands(Opcode.PushClip));
    }

    private static (ScenePage Page, OverflowInfo? Overflow, int Reports) Build(int lines)
    {
        OverflowInfo? overflow = null;
        SceneComponents components = SceneComponents.Default with { Metrics = new TestStage(page => overflow ??= page.NotesOverflow) };
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider, Builder = new SceneBuilder(components) };
        NotesSlide notes = scene.Presentation.Slides[0].EnsureNotes();
        notes.Text = string.Join('\n', Enumerable.Repeat("Line", lines));

        // The body of the default notes master shrinks its text.
        notes.Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.Placeholder?.Type == PlaceholderType.Body).EnsureTextBody().Properties.Autofit = new Autofit.None();
        ScenePage page = NotesPageTests.Build(scene, options: new RenderOptions { PageLayout = new NotesPageLayout { ContinueLongNotes = false } });
        return (page, overflow, scene.Sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS2411"));
    }
}
