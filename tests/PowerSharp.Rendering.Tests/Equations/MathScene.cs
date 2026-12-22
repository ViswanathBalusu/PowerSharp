// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>Slides with equations for the tests of their drawing.</summary>
internal static class MathScene
{
    /// <summary>Creates a deck with one slide on which only text is drawn.</summary>
    public static TestSceneEnvironment New(IFontProvider fonts)
    {
        SceneComponents components = SceneComponents.Default with { Fill = TestPart.Nothing, Line = TestPart.Nothing };
        return new TestSceneEnvironment(slides: 1) { Fonts = fonts, Builder = new SceneBuilder(components) };
    }

    /// <summary>Adds a text box with one equation; the lengths are points.</summary>
    public static MathItem Add(TestSceneEnvironment scene, MathContent content, string name = "math", double x = 50, double y = 50, double width = 400, double height = 100)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(x, y, width, height), "x");
        shape.Name = name;
        TextBody body = shape.TextBody!;
        var item = MathItem.FromContent(content);
        if (item.IsDisplay)
        {
            _ = body.InsertMathParagraph(0, item);
            body.RemoveParagraphAt(1);
        }
        else
        {
            body.Paragraphs[0].RemoveItemAt(0);
            body.Paragraphs[0].InsertMath(0, item);
        }

        return item;
    }

    /// <summary>A provider that has one face under any family.</summary>
    internal sealed class OneFace(FontFace face) : IFontProvider
    {
        public long Version => 1;

        public FontResolution Resolve(in FontRequest request)
        {
            return new FontResolution(face, request);
        }

        public FontFace? FindFallback(in FallbackRequest request)
        {
            return null;
        }

        public IReadOnlyList<FontFamilyInfo> GetFamilies()
        {
            return [];
        }
    }
}
