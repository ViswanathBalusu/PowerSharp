// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene.Background;

/// <summary><c>p:bgRef</c> backgrounds draw the background style of the theme with the reference color (T08.10.03, RR-THM-003).</summary>
[TestClass]
public sealed class BackgroundStyleRenderingTests
{
    [TestMethod]
    public void InheritedStyle_TakesTheReferenceColorThroughTheSlidesColorMap()
    {
        using var scene = new TestSceneEnvironment();
        Slide slide = scene.AddSlide();
        SlideMaster master = Reference(slide, Fill.Solid(ColorSpec.FromScheme(SchemeColor.PlaceholderColor)), SchemeColor.Background2);
        master.Theme.Colors.Dark2 = ColorSpec.FromSrgb(255, 0, 0);
        master.Theme.Colors.Light2 = ColorSpec.FromSrgb(0, 0, 255);
        ColorMap inverted = master.ColorMap.Clone();
        inverted.Background2 = ThemeColorSlot.Dark2;

        string plain = TestSceneEnvironment.Text(scene.Build(slide));
        slide.ColorMapOverride = inverted;
        string overridden = TestSceneEnvironment.Text(scene.Build(slide));

        Assert.Contains("background rgba(0 0 1 1)", plain);
        Assert.Contains("background rgba(1 0 0 1)", overridden);
    }

    [TestMethod]
    public void TransformsOfTheStyle_ApplyToTheReferenceColor()
    {
        using var scene = new TestSceneEnvironment();
        Slide slide = scene.AddSlide();
        SlideMaster master = Reference(
            slide,
            Fill.Solid(ColorSpec.FromScheme(SchemeColor.PlaceholderColor).WithAlpha(Ratio.FromPercent(50))),
            SchemeColor.Accent1);
        master.Theme.Colors.Accent1 = ColorSpec.FromSrgb(0, 255, 0);

        string text = TestSceneEnvironment.Text(scene.Build(slide));

        Assert.Contains("BeginArtifact Background", text);
        Assert.Contains("Solid rgba(0 1 0 0.5)", text);
    }

    [TestMethod]
    public void GradientStyle_TakesTheReferenceColor()
    {
        using var scene = new TestSceneEnvironment();
        Slide slide = scene.AddSlide();
        var placeholder = ColorSpec.FromScheme(SchemeColor.PlaceholderColor);
        SlideMaster master = Reference(
            slide,
            Fill.LinearGradient(default, new GradientStop(Ratio.FromPercent(0), placeholder), new GradientStop(Ratio.FromPercent(100), placeholder)),
            SchemeColor.Accent1);
        master.Theme.Colors.Accent1 = ColorSpec.FromSrgb(0, 255, 0);

        string text = TestSceneEnvironment.Text(scene.Build(slide));

        Assert.Contains("BeginArtifact Background", text);
        Assert.Contains("rgba(0 1 0 1)", text);
        scene.Sink.AssertNone();
    }

    // The background of the master is the first background style of its theme; the slide and layout declare none.
    private static SlideMaster Reference(Slide slide, Fill style, SchemeColor color)
    {
        SlideMaster master = slide.Layout!.Master!;
        slide.Layout.Background.Properties = null;
        slide.Layout.Background.StyleReference = null;
        master.Theme.Formats.SetBackgroundFillStyle(0, style);
        master.Background.Properties = null;
        master.Background.StyleReference = new BackgroundStyleReference(1001, ColorSpec.FromScheme(color));
        return master;
    }
}
