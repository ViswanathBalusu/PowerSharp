// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.ShapeExport;

/// <summary>The page of a single shape (FR-SVG-100, FR-SVG-101). Sizes are in points, as the <c>viewBox</c> is.</summary>
[TestClass]
public sealed class ShapeExportBoundsTests
{
    [TestMethod]
    [Requirement("FR-SVG-100")]
    public void AShadowBeyondTheFrame_IsInTheVisualBounds_AndNotInTheFrame()
    {
        using var presentation = Presentation.Create();
        AutoShape shape = Add(presentation, 100, 40);
        shape.Format.Line = null;
        var black = ColorSpec.FromSrgb(0, 0, 0);
        shape.Format.Effects = new EffectList(OuterShadow: new OuterShadow(black, Length.FromPoints(0), Length.FromPoints(30), default, Ratio.One, Ratio.One, default, default, RectAlignment.TopLeft, RotateWithShape: true));

        (double width, double height) = Size(shape, new SvgShapeExportOptions());
        (double frameWidth, double frameHeight) = Size(shape, new SvgShapeExportOptions(UseFrameSize: true));

        Assert.AreEqual(100, frameWidth, 0.1);
        Assert.AreEqual(40, frameHeight, 0.1);
        Assert.IsGreaterThanOrEqualTo(129.9, width);
        Assert.IsGreaterThanOrEqualTo(39.9, height);
    }

    [TestMethod]
    [Requirement("FR-SVG-101")]
    public void ARotatedAndFlippedShape_IsTurnedOnlyWithFrameRotation()
    {
        using var presentation = Presentation.Create();
        AutoShape shape = Add(presentation, 100, 40);
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(90), FlipHorizontal = true };

        (double width, double height) = Size(shape, new SvgShapeExportOptions(UseFrameSize: true));
        (double plainWidth, double plainHeight) = Size(shape, new SvgShapeExportOptions(UseFrameSize: true, UseFrameRotation: false));

        Assert.AreEqual(40, width, 0.1);
        Assert.AreEqual(100, height, 0.1);
        Assert.AreEqual(100, plainWidth, 0.1);
        Assert.AreEqual(40, plainHeight, 0.1);
    }

    [TestMethod]
    [Requirement("FR-SVG-101")]
    public void WithoutFrameRotation_AFlipStays()
    {
        using var presentation = Presentation.Create();
        AutoShape shape = Add(presentation, 100, 40);
        SvgExportOptions options = SvgExportOptions.Default with { ShapeExport = new SvgShapeExportOptions(UseFrameRotation: false) };
        string plain = Export(shape, options);
        shape.Transform = shape.Transform! with { FlipHorizontal = true };

        Assert.AreNotEqual(plain, Export(shape, options));
    }

    private static AutoShape Add(Presentation presentation, double width, double height)
    {
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        return slide.Shapes.Shapes.AddAutoShape(PresetShape.RightArrow, ExportDecks.Box(50, 60, width, height));
    }

    private static string Export(Shape shape, SvgExportOptions options)
    {
        using var output = new MemoryStream();
        _ = shape.SaveAsSvg(output, options);
        output.Position = 0;
        using var reader = new StreamReader(output);
        return reader.ReadToEnd();
    }

    private static (double Width, double Height) Size(Shape shape, SvgShapeExportOptions shapeExport)
    {
        string svg = Export(shape, SvgExportOptions.Default with { ShapeExport = shapeExport });
        double[] box = [.. XDocument.Parse(svg).Root!.Attribute("viewBox")!.Value.Split(' ').Select(static n => double.Parse(n, CultureInfo.InvariantCulture))];
        return (box[2], box[3]);
    }
}
