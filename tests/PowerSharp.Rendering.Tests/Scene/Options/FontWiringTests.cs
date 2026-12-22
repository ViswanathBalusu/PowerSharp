// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Options;

/// <summary>The fonts of a session (T24.12.02, FR-SCN-361).</summary>
[TestClass]
public sealed class FontWiringTests
{
    private const string Han = "\u4E2D";
    private static readonly string[] s_defaults = [TestFonts.DefaultRegularFamily, TestFonts.DefaultEastAsianFamily];

    [TestMethod]
    public void MissingFonts_FallToTheDefaultsOfTheOptions()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AddText(scene, "a" + Han, new RunProperties { Language = "en-US", Latin = new TextFont("No Such Font"), EastAsian = new TextFont("No Such Font") });

        string[] families = Families(scene, TestFonts.Options);

        CollectionAssert.AreEqual(s_defaults, families);
    }

    [TestMethod]
    public void AlwaysSubstitutionRule_Applies()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AddText(scene, "a", new RunProperties { Language = "en-US", Latin = new TextFont(TestFonts.DefaultRegularFamily) });
        FontOptions options = TestFonts.Options with
        {
            SubstitutionRules = [new FontSubstitutionRule(TestFonts.DefaultRegularFamily, TestFonts.DefaultEastAsianFamily, FontSubstitutionCondition.Always)],
        };

        Assert.AreEqual(TestFonts.DefaultEastAsianFamily, Families(scene, options).Single());
    }

    [TestMethod]
    public void EmbeddedFont_WinsOverTheInstalledFamily()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AddText(scene, "aaaa", new RunProperties { Language = "en-US", Latin = new TextFont("Shared Name"), Size = PowerSharp.Primitives.Length.FromPoints(20) });
        scene.Presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont("Shared Name"), new Blob(FitTestDeck.CreateFont("Shared Name", 1000))));
        var options = new FontOptions();
        options = options with { Sources = options.Sources with { MemoryFonts = [FitTestDeck.CreateFont("Shared Name", 500)], IncludeSystemFonts = false } };

        GlyphRun run = Runs(scene, options).Single();

        // Characters of the embedded face are a whole font size wide, those of the installed one half as much.
        Assert.AreEqual(20f, run.Positions.GetAdvance(0), 1e-3f);
    }

    private static void AddText(TestSceneEnvironment scene, string text, RunProperties properties)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(10, 10, 400, 200), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        _ = shape.TextBody.Paragraphs[0].AppendRun(text, properties);
    }

    private static GlyphRun[] Runs(TestSceneEnvironment scene, FontOptions fonts)
    {
        using var session = RenderSession.Create(scene.Presentation, new RenderOptions { Fonts = fonts });
        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides).Single());
        return [.. page.Commands(Opcode.DrawGlyphRun).Select(command => (GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun])];
    }

    private static string[] Families(TestSceneEnvironment scene, FontOptions fonts)
    {
        return [.. Runs(scene, fonts).Select(static run => ((PowerSharp.Text.Fonts.FontFace)run.Face).FamilyName)];
    }

    private sealed class Blob(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }
}
