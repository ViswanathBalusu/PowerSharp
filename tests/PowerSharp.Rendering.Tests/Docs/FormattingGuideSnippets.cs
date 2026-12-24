// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guide/formatting.md</c> (T10.25.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormattingGuideSnippets
{
    [TestMethod]
    public void TheCodeOfTheGuide_IsTheCodeThatRunsHere()
    {
        GuideDocument.AssertCompiled("formatting.md", "FormattingGuideSnippets.cs", "docs/guide");
        GuideDocument.AssertLinks("formatting.md", "docs/guide");
    }

    [TestMethod]
    public void TheCodeOfTheGuide_Runs()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(3), Length.FromInches(2)));
        AutoShape other = slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, new Rect2D(Length.FromInches(5), Length.FromInches(1), Length.FromInches(3), Length.FromInches(2)));

        Fills(presentation, shape);
        Lines(shape);
        Effects(shape);
        ThreeDimensions(shape);
        Backgrounds(slide);
        Inheritance(shape, other);
    }

    private static void Fills(Presentation presentation, AutoShape shape)
    {
        // Solid, with a theme color or an RGB color.
        shape.Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent1));

        // Gradient: an angle and two or more stops.
        shape.Format.Fill = Fill.LinearGradient(
            Angle.FromDegrees(90),
            new GradientStop(Ratio.Zero, ColorSpec.FromScheme(SchemeColor.Accent1)),
            new GradientStop(Ratio.One, ColorSpec.FromScheme(SchemeColor.Light1)));

        // Pattern: a preset, a foreground and a background.
        shape.Format.Fill = Fill.Pattern(PresetPattern.DiagonalCross, ColorSpec.FromScheme(SchemeColor.Accent2), ColorSpec.FromScheme(SchemeColor.Light1));

        // Picture: an image of the presentation.
        PresentationImage image = presentation.Images.Add(TestPng.Write(new RgbaImage(8, 8)));
        shape.Format.Fill = Fill.Picture(image.Reference);

        // No fill, and no declared fill.
        shape.Format.Fill = Fill.None;
        shape.Format.Fill = null;

        Assert.IsNull(shape.Format.Fill);
    }

    private static void Lines(AutoShape shape)
    {
        shape.Format.Line = LineProperties.Solid(ColorSpec.FromScheme(SchemeColor.Accent2), Length.FromPoints(2)) with
        {
            Dash = LineDash.Preset(PresetLineDash.Dash),
            Head = new LineEnd(LineEndType.Triangle),
            Tail = new LineEnd(LineEndType.Arrow, LineEndSize.Large, LineEndSize.Large),
        };

        // Change single members and keep the rest.
        shape.Format.UpdateLine(line => line with { Width = Length.FromPoints(4) });

        Assert.AreEqual(Length.FromPoints(4), shape.Format.Line!.Width);
        Assert.IsNotNull(shape.Format.Line.Dash);
    }

    private static void Effects(AutoShape shape)
    {
        var shadow = new OuterShadow(ColorSpec.FromScheme(SchemeColor.Dark1), Length.FromPoints(4), Length.FromPoints(3), Angle.FromDegrees(45), Ratio.One, Ratio.One, default, default, RectAlignment.BottomLeft, true);
        shape.Format.Effects = new EffectList(OuterShadow: shadow, Glow: new Glow(ColorSpec.FromScheme(SchemeColor.Accent1), Length.FromPoints(5)));

        // An empty list switches inherited effects off; null declares nothing.
        shape.Format.Effects = EffectList.Empty;

        Assert.IsNotNull(shape.Format.Effects);
    }

    private static void ThreeDimensions(AutoShape shape)
    {
        shape.Format.Scene3D = new Scene3D(
            new Camera3D(PresetCamera.PerspectiveFront, null, null, null),
            new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null),
            null);
        var bevel = new Bevel3D(Length.FromPoints(6), Length.FromPoints(6), BevelPreset.Circle);
        shape.Format.Shape3D = new Shape3D(null, Length.FromPoints(10), null, PresetMaterial.Plastic, bevel, null, null, null);

        Assert.IsNotNull(shape.Format.Scene3D);
        Assert.IsNotNull(shape.Format.Shape3D);
    }

    private static void Backgrounds(Slide slide)
    {
        slide.Background.SetFill(Fill.Solid(ColorSpec.FromScheme(SchemeColor.Light2)));

        // Or a background style of the theme, by its index.
        slide.Background.SetThemeStyle(2);
        EffectiveBackground background = slide.Background.GetEffective();

        // Declare nothing again: the background of the layout or the master shows.
        slide.Background.Clear();

        Assert.IsNotNull(background.Fill.Value);
        Assert.IsNull(slide.Background.StyleReference);
    }

    private static void Inheritance(AutoShape shape, AutoShape other)
    {
        shape.Format.Fill = null;
        EffectiveShapeFormat effective = shape.GetEffectiveFormat();
        Fill fill = effective.Fill.Value;
        var from = effective.Fill.Source.ToFormatSourceLevel();

        // The value of every level, for each property.
        IReadOnlyList<EffectiveExplanation> explained = shape.GetEffectiveFormatExplained();

        // Copy formatting to another shape, all of it or some parts.
        shape.Format.CopyTo(other.Format, FormatParts.Fill | FormatParts.Line);

        // Declare on the shape what it inherits.
        shape.Format.Materialize();

        Assert.IsNotNull(fill);
        Assert.AreEqual(FormatSourceLevel.StyleReference, from);
        Assert.AreNotEqual(0, explained.Count);
        Assert.IsNotNull(shape.Format.Fill);
    }
}
