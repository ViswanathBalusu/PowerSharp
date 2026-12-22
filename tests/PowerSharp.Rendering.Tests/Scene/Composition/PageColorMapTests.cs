// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene.Composition;

/// <summary>The color map of each page and missing layouts (T24.01.08, T08.10.01, FR-SCN-049, 050, RR-THM-001).</summary>
[TestClass]
public sealed class PageColorMapTests
{
    [TestMethod]
    public void MasterShape_TakesTheColorsOfEachSlide()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide first);
        Slide second = scene.AddSlide();
        SlideMaster master = first.Layout!.Master!;
        master.Theme.Colors.Dark1 = ColorSpec.FromSrgb(0, 0, 0);
        master.Theme.Colors.Light1 = ColorSpec.FromSrgb(255, 255, 255);
        master.Theme.Colors.Dark2 = ColorSpec.FromSrgb(255, 0, 0);
        master.Theme.Colors.Light2 = ColorSpec.FromSrgb(0, 0, 255);
        _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "themed");
        ColorMap inverted = master.ColorMap.Clone();
        inverted.Background2 = ThemeColorSlot.Dark2;
        inverted.Text1 = ThemeColorSlot.Light1;
        second.ColorMapOverride = inverted;

        string plain = TestSceneEnvironment.Text(scene.Build(first));
        ScenePage page = scene.Build(second);
        string overridden = TestSceneEnvironment.Text(page);

        // The default map gives bg2 the light color 2 and tx1 the dark color 1.
        Assert.Contains("fill Solid rgba(0 0 1 1)", Named(plain));
        Assert.Contains("stroke Solid rgba(0 0 0 1)", Named(plain));
        Assert.Contains("fill Solid rgba(1 0 0 1)", Named(overridden));
        Assert.Contains("stroke Solid rgba(1 1 1 1)", Named(overridden));
        TestSceneEnvironment.AssertSnapshot(page, "InvertedMap");
    }

    [TestMethod]
    public void SlideWithoutLayout_DrawsItsShapesAndReportsOnce()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "own");
        slide.Layout = null;
        using RenderSession session = scene.NewSession();
        var page = new PageRef(ScenePageKind.Slide, 0, PowerSharp.AgentInterface.ElementRef.Of(slide));

        string text = TestSceneEnvironment.Text(session.BuildPage(page));
        _ = session.BuildPage(page);

        Assert.AreEqual(1, text.Split("BeginElement").Length - 1);
        scene.Sink.AssertCodes("PS2401");
    }

    [TestMethod]
    public void SlideWithItsLayout_ReportsNothing()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide);

        _ = scene.Build(slide);

        scene.Sink.AssertNone();
    }

    // The paints of the fills and strokes, by use: "fill Solid ..." and "stroke Solid ...".
    private static string Named(string text)
    {
        var paints = new Dictionary<string, string>();
        var uses = new List<string>();
        foreach (string line in text.Split('\n').Select(line => line.Trim()))
        {
            string[] words = line.Split(' ');
            if (words is [var name, "=", ..] && name.StartsWith("paint", StringComparison.Ordinal))
            {
                paints[name] = line[(name.Length + 3)..];
            }
            else if (words[0] is "FillPath")
            {
                uses.Add("fill " + paints[words[2]]);
            }
            else if (words[0] is "StrokePath")
            {
                uses.Add("stroke " + paints[words[3]]);
            }
        }

        return string.Join('\n', uses);
    }

    // Shapes are filled with bg2 and outlined with tx1, resolved by the colors of the page as the fill and line parts do.
    private static TestSceneEnvironment CreateDeck(out Slide slide)
    {
        var paint = new TestPart(static element =>
        {
            DisplayListBuilder builder = element.Builder;
            PathId path = builder.AddPath(new PathBuilder().MoveTo(Vector2.Zero).LineTo(new(element.Size.Width, element.Size.Height)).Close().ToPath());
            PageColorContext colors = element.Page.Colors;
            builder.FillPath(path, builder.AddPaint(new SolidPaint(colors.Resolve(ColorSpec.FromScheme(SchemeColor.Background2)))));
            builder.StrokePath(
                path,
                builder.AddStroke(new StrokeStyle(1f)),
                builder.AddPaint(new SolidPaint(colors.Resolve(ColorSpec.FromScheme(SchemeColor.Text1)))));
        });
        var scene = new TestSceneEnvironment
        {
            Builder = new SceneBuilder(new SceneComponents { Fill = paint, Text = TestPart.Nothing, Line = TestPart.Nothing }),
        };
        slide = scene.AddSlide();
        return scene;
    }
}
