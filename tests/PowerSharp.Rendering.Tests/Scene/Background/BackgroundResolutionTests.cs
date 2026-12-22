// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Defaults;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene.Background;

/// <summary>The effective background and how it is drawn (T24.01.06, FR-SCN-070 to 073, 075, SR-SCN-007).</summary>
[TestClass]
public sealed class BackgroundResolutionTests
{
    private const string White = "background rgba(1 1 1 1)";
    private const string Red = "background rgba(1 0 0 1)";
    private const string Green = "background rgba(0 1 0 1)";
    private const string Blue = "background rgba(0 0 1 1)";

    [TestMethod]
    public void Precedence_SlideThenLayoutThenMaster()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);
        slide.Layout!.Master!.Background.Properties = Solid(0, 0, 255);
        Assert.Contains(Blue, Draw(scene, slide));

        slide.Layout.Background.Properties = Solid(0, 255, 0);
        Assert.Contains(Green, Draw(scene, slide));

        slide.Background.Properties = Solid(255, 0, 0);
        string text = Draw(scene, slide);
        Assert.Contains(Red, text);
        Assert.DoesNotContain("Artifact", text);
    }

    [TestMethod]
    public void NoBackgroundAnywhere_IsWhite()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);

        string text = Draw(scene, slide);

        Assert.Contains(White, text);
        Assert.DoesNotContain("Artifact", text);
    }

    [TestMethod]
    [DataRow(0, White)]
    [DataRow(1, Red)]
    [DataRow(3, Blue)]
    [DataRow(1000, White)]
    [DataRow(1001, "background rgba(1 1 0 1)")]
    [DataRow(1003, "background rgba(1 0 1 1)")]
    public void StyleReference_SelectsTheThemeEntry(int index, string expected)
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);
        FormatScheme formats = slide.Layout!.Master!.Theme.Formats;
        formats.SetFillStyle(0, Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)));
        formats.SetFillStyle(1, Fill.Solid(ColorSpec.FromSrgb(0, 255, 0)));
        formats.SetFillStyle(2, Fill.Solid(ColorSpec.FromSrgb(0, 0, 255)));
        formats.SetBackgroundFillStyle(0, Fill.Solid(ColorSpec.FromSrgb(255, 255, 0)));
        formats.SetBackgroundFillStyle(1, Fill.Solid(ColorSpec.FromSrgb(0, 255, 255)));
        formats.SetBackgroundFillStyle(2, Fill.Solid(ColorSpec.FromSrgb(255, 0, 255)));

        // A background further up must not show through "no background".
        slide.Layout.Background.Properties = Solid(16, 16, 16);
        slide.Background.StyleReference = new BackgroundStyleReference(index, ColorSpec.FromSrgb(0, 0, 0));

        Assert.Contains(expected, Draw(scene, slide));
    }

    [TestMethod]
    public void StyleReference_ColorReplacesThePlaceholderColor()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);
        slide.Layout!.Master!.Theme.Formats.SetFillStyle(0, Fill.Solid(ColorSpec.FromScheme(SchemeColor.PlaceholderColor)));
        slide.Background.StyleReference = new BackgroundStyleReference(1, ColorSpec.FromSrgb(0, 255, 0));

        Assert.Contains(Green, Draw(scene, slide));
    }

    [TestMethod]
    public void TranslucentSolid_IsAnArtifactFillOverTheWhitePage()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);
        slide.Background.Properties = new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(255, 0, 0).WithAlpha(Ratio.FromPercent(50))));
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "slide");

        string text = Draw(scene, slide);

        Assert.Contains(White, text);
        Assert.Contains("BeginArtifact Background", text);
        Assert.Contains("Solid rgba(1 0 0 0.5)", text);
        Assert.Contains("L 960 0 L 960 540 L 0 540 Z", text);
        Assert.IsLessThan(text.IndexOf("BeginElement", StringComparison.Ordinal), text.IndexOf("EndArtifact", StringComparison.Ordinal));
    }

    [TestMethod]
    public void OtherFill_GoesToTheFillEmitter()
    {
        var emitter = new RecordingFill();
        using var scene = new TestSceneEnvironment
        {
            Builder = new SceneBuilder(TestPart.Boxes with { Background = new BackgroundEmitter(), FillEmitters = [emitter] }),
        };
        Slide slide = scene.AddSlide();
        Fill pattern = Fill.Pattern(default, ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromSrgb(255, 255, 255));
        slide.Background.Properties = new BackgroundProperties(pattern, shadeToTitle: true);

        _ = scene.Build(slide);

        Assert.AreEqual(pattern, emitter.Area!.Fill);
        Assert.AreEqual(960f, emitter.Area.Box.Width);
        Assert.AreEqual(540f, emitter.Area.Box.Height);
        Assert.IsNull(emitter.Area.Shape);
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void OtherFill_WithoutAnEmitter_IsReported()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);
        slide.Background.Properties = new BackgroundProperties(
            Fill.Pattern(default, ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromSrgb(255, 255, 255)));

        _ = scene.Build(slide);

        scene.Sink.AssertCodes("PS2405");
    }

    [TestMethod]
    public void NotesSlide_WithoutBackground_UsesTheNotesMaster()
    {
        using var scene = new TestSceneEnvironment();
        Slide slide = scene.AddSlide();
        var notes = new NotesSlide(scene.Presentation);
        slide.Notes = notes;
        NotesMaster master = DefaultTemplate.EnsureNotesMaster(scene.Presentation);
        master.Background.Properties = Solid(0, 255, 0);

        ResolvedBackground? background = BackgroundResolver.Resolve(notes, notes.GetEffectiveTheme());

        Assert.AreEqual(master.Background.Properties.Fill, background!.Fill);
    }

    private static BackgroundProperties Solid(byte r, byte g, byte b)
    {
        return new BackgroundProperties(Fill.Solid(ColorSpec.FromSrgb(r, g, b)));
    }

    private static string Draw(TestSceneEnvironment scene, Slide slide)
    {
        return TestSceneEnvironment.Text(scene.Build(slide));
    }

    // A slide whose master, layout and self declare no background.
    private static TestSceneEnvironment CreateDeck(out Slide slide)
    {
        var scene = new TestSceneEnvironment { Builder = new SceneBuilder(TestPart.Boxes with { Background = new BackgroundEmitter() }) };
        slide = scene.AddSlide();
        foreach (SlideBase page in new SlideBase[] { slide, slide.Layout!, slide.Layout!.Master! })
        {
            page.Background.Properties = null;
            page.Background.StyleReference = null;
        }

        return scene;
    }

    private sealed class RecordingFill : IFillEmitter
    {
        public FillArea? Area { get; private set; }

        public bool TryFill(PageBuildState page, FillArea area)
        {
            Area = area;
            return true;
        }
    }
}
