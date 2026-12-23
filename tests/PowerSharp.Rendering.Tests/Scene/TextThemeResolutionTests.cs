// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>Text takes the color of <c>fontRef</c> and resolves theme typefaces before font matching (T08.10.04, RR-THM-004, RR-THM-005).</summary>
[TestClass]
public sealed class TextThemeResolutionTests
{
    [TestMethod]
    public void TextOfAStyledShape_HasTheReferenceColorAndTheThemeTypeface()
    {
        using var scene = new TestSceneEnvironment();
        Slide slide = scene.AddSlide();
        PowerSharp.Themes.Theme theme = slide.Layout!.Master!.Theme;
        theme.Fonts.Major.Latin = new ThemeFont("Georgia");
        theme.Colors.Accent2 = ColorSpec.FromSrgb(0, 255, 0);
        AutoShape box = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "styled", 0, 0, 200, 100);
        _ = box.EnsureTextBody().Paragraphs[0].AppendRun("a");
        box.Style = new ShapeStyleReference
        {
            Line = new StyleMatrixReference(0, null),
            Fill = new StyleMatrixReference(0, null),
            Effect = new StyleMatrixReference(0, null),
            Font = new FontReference(ThemeFontCollectionIndex.Major, ColorSpec.FromScheme(SchemeColor.Accent2)),
        };
        var builder = new TextLayoutInputBuilder();

        PowerSharp.Text.Layout.LayoutRunStyle style = builder.Build(box.TextBody!, new(400, 200)).Paragraphs[0].Inlines[0].Style;

        Assert.AreEqual("Georgia", style.Fonts.Latin.Typeface);
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Accent2), ((PowerSharp.Formatting.SolidFill)builder.Paints[style.StyleKey].Run.Fill!).Color);
    }
}
