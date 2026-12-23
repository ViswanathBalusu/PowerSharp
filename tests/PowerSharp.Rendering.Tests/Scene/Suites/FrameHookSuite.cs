// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Suites;

/// <summary>
/// Graphic frames and what draws them (T24.25.06, TR-SCN-011, spec 24 section 6.10): contributors of the tests, every step of the fallback chain, OLE objects and
/// media. The hooks for ink, 3D models and equations have tests of their own.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-011")]
public sealed class FrameHookSuite
{
    [TestMethod]
    [Requirement("TR-SCN-001")]
    public void Group_MatchesItsSnapshots()
    {
        SuiteRunner.Run("frames");
    }

    /// <summary>Each contributor draws from the corner of its frame, in red for tables, green for both kinds of charts and blue for SmartArt.</summary>
    [TestMethod]
    [Requirement("FR-SCN-230")]
    [Requirement("FR-SCN-238")]
    public void Contributors_DrawTheirFramesInFrameCoordinates()
    {
        using SuitePage page = SuiteRunner.Open("frames", "Contributors");

        Assert.AreEqual("table chart chartEx smartArt after", page.Names);
        foreach ((string name, float x, string color) in new[] { ("table", 50f, "FF0000"), ("chart", 200f, "00FF00"), ("chartEx", 350f, "00FF00"), ("smartArt", 500f, "0000FF") })
        {
            DrawnCommand drawn = page.Of(name).Single();
            Assert.AreEqual(color, drawn.Color, name);
            AssertBox(x, 50, 100, 50, drawn.Bounds);
        }

        Assert.AreEqual(string.Empty, page.Codes);
    }

    /// <summary>What a contributor drew before it failed is gone, and the shape after it is where it belongs. The built-in layout, which
    /// takes over from the contributor for SmartArt, reports that the diagram has no definition (PS1805).</summary>
    [TestMethod]
    [Requirement("FR-SCN-512")]
    [Requirement("FR-SCN-231")]
    [Requirement("FR-SCN-237")]
    [DataRow("Contributors_Fail", "PS2405 PS2405 PS2405 PS2405 PS1805")]
    [DataRow("Contributor_Declines", "PS2405")]
    [DataRow("Unknown", "PS2402")]
    public void FramesThatNobodyDraws_LeaveNothing(string fixture, string codes)
    {
        using SuitePage page = SuiteRunner.Open("frames", fixture);

        DrawnCommand only = page.Drawn.Single();
        AssertBox(50, 200, 100, 50, only.Bounds);
        Assert.IsEmpty(only.Clips);
        Assert.AreEqual(page.Page.Commands(Opcode.PushLayer).Length, page.Page.Commands(Opcode.PopLayer).Length);
        Assert.AreEqual(codes, page.Codes);
    }

    /// <summary>The drawing of the diagram has a rectangle of 40 by 20 at (10, 20) in the frame, which is at (50, 50).</summary>
    [TestMethod]
    [Requirement("FR-SCN-231")]
    [DataRow("SmartArtDrawing", "")]
    [DataRow("SmartArtDrawing_ContributorFails", "PS2405")]
    public void SmartArt_ShowsItsDrawing(string fixture, string codes)
    {
        using SuitePage page = SuiteRunner.Open("frames", fixture);

        DrawnCommand drawn = page.Drawn.First(static command => command.Opcode == Opcode.FillPath);
        Assert.AreEqual("C00000", drawn.Color);
        AssertBox(60, 70, 40, 20, drawn.Bounds);
        Assert.AreEqual(codes, page.Codes);
    }

    /// <summary>The picture in <c>mc:Fallback</c> takes the place of a frame that nobody draws. Only a frame of a file has one.</summary>
    [TestMethod]
    [Requirement("FR-SCN-231")]
    [Requirement("SR-SCN-016")]
    [DataRow("Fallback_Unknown", "urn:example:unknown", false, "")]
    [DataRow("Fallback_ContributorFails", GraphicDataUriTable.ChartUri, true, "PS2405")]
    public void FallbackPicture_TakesThePlaceOfTheFrame(string snapshot, string uri, bool fails, string codes)
    {
        using var saved = new MemoryStream();
        using (var scene = new TestSceneEnvironment(slides: 1))
        {
            _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null)), 300, 200);
            scene.Presentation.Save(saved, DocumentFormat.Pptx);
        }

        using var loaded = Presentation.Load(new MemoryStream(FrameFallbackTests.WrapInAlternateContent(saved.ToArray(), uri)));
        var sink = new RecordingDiagnosticsSink();
        RenderOptions options = FrameFixtures.With(null, fails ? FrameFixtures.Failing : null, null) with { Diagnostics = sink };
        using var session = RenderSession.Create(loaded, options);

        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides).Single());

        // The picture itself, and the same one in the frame of 100 by 50 at the corner of the slide.
        IReadOnlyList<DrawnCommand> drawn = DrawnCommand.Of(page);
        Assert.AreEqual("DrawImage DrawImage", string.Join(' ', drawn.Select(static command => command.Opcode)));
        AssertBox(300, 200, 200, 100, drawn[0].Bounds);
        AssertBox(0, 0, 100, 50, drawn[1].Bounds);
        Assert.AreEqual(codes, string.Join(' ', sink.Codes));
        SceneSnapshot.Assert(page, "frames/" + snapshot, sink.Codes);
    }

    [TestMethod]
    [Requirement("FR-SCN-232")]
    public void Ole_ShowsItsPreview()
    {
        using SuitePage page = SuiteRunner.Open("frames", "Ole");

        DrawnCommand preview = page.Of("preview").Single();
        Assert.AreEqual(Opcode.DrawImage, preview.Opcode);
        AssertBox(50, 50, 100, 50, preview.Bounds);

        // Without a preview there is a rectangle with a symbol of a document in it.
        DrawnCommand[] placeholder = page.Of("withoutPreview");
        AssertBox(200, 50, 100, 50, placeholder[0].Bounds);
        Assert.IsTrue(placeholder.Skip(2).All(static command => command.Bounds is { Left: > 200, Right: < 300, Top: > 50, Bottom: < 100 }));
        Assert.AreEqual("PS1505", page.Codes);
    }

    /// <summary>The icon of an audio file without a poster is a square in the middle of its frame.</summary>
    [TestMethod]
    [Requirement("FR-SCN-233")]
    [Requirement("FR-SCN-365")]
    public void Media_ShowTheirPosters()
    {
        using SuitePage page = SuiteRunner.Open("frames", "Media");

        DrawnCommand poster = page.Of("video").Single();
        AssertBox(50, 50, 100, 50, poster.Bounds);
        AssertBox(0.1, 0, 0.9, 1, poster.Image!.Crop);
        Assert.AreEqual("FillPath StrokePath FillPath", string.Join(' ', page.Of("linkedPoster").Select(static command => command.Opcode)));
        Assert.AreEqual("PS1405", page.Codes);

        DrawnCommand[] icon = page.Of("audio");
        Assert.IsNotEmpty(icon);
        Assert.IsTrue(icon.All(static command => command.Bounds is { Left: >= 375, Right: <= 425, Top: >= 50, Bottom: <= 100 }));
    }

    private static void AssertBox(double x, double y, double width, double height, RectangleF actual)
    {
        Assert.AreEqual(x, actual.Left, 0.01, $"{actual}");
        Assert.AreEqual(y, actual.Top, 0.01, $"{actual}");
        Assert.AreEqual(width, actual.Width, 0.01, $"{actual}");
        Assert.AreEqual(height, actual.Height, 0.01, $"{actual}");
    }
}
