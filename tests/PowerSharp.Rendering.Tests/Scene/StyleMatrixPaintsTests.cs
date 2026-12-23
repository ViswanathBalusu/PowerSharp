// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>Fills and lines from style references are drawn with <c>phClr</c> bound to the reference color (T08.10.02, RR-THM-002).</summary>
[TestClass]
public sealed class StyleMatrixPaintsTests
{
    [TestMethod]
    public void FillAndLineOfTheStyle_TakeTheReferenceColor()
    {
        using var scene = new TestSceneEnvironment();
        Slide slide = scene.AddSlide();
        slide.Layout!.Master!.Theme.Colors.Accent2 = ColorSpec.FromSrgb(0, 255, 0);
        AutoShape box = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "styled");
        var accent = ColorSpec.FromScheme(SchemeColor.Accent2);
        box.Style = new ShapeStyleReference
        {
            Line = new StyleMatrixReference(1, accent),
            Fill = new StyleMatrixReference(1, accent),
            Effect = new StyleMatrixReference(0, null),
            Font = new FontReference(ThemeFontCollectionIndex.Minor, null),
        };

        string text = TestSceneEnvironment.Text(scene.Build(slide));

        Assert.Contains("Solid rgba(0 1 0 1)", text);
        Assert.Contains("FillPath", text);
        Assert.Contains("StrokePath", text);
    }
}
