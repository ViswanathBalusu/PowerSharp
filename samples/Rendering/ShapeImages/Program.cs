// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// Sample for FR-SCN-492 (T24.29.02): pictures of one shape, one for each kind of bounds. The files go to the folder of the first argument, or to a temporary one that is removed again.
string folder = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "powersharp-shapeimages-" + Path.GetRandomFileName());
_ = Directory.CreateDirectory(folder);
try
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
    slide.Shapes.Shapes.Clear();
    var bounds = new Rect2D(Length.FromInches(2), Length.FromInches(2), Length.FromInches(3), Length.FromInches(1.5));
    AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.RightArrow, bounds);
    shape.Transform = new DeclaredTransform(new Point2D(bounds.X, bounds.Y), new Size2D(bounds.Width, bounds.Height), Angle.FromDegrees(30), false, false);
    shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(112, 173, 71));

    foreach (ShapeImageBounds kind in Enum.GetValues<ShapeImageBounds>())
    {
        using RenderedImage image = shape.RenderToImage(new ShapeImageOptions(kind));
        image.Save(Path.Combine(folder, kind + ".png"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{kind}: {image.Width} x {image.Height}"));
    }
}
finally
{
    if (args.Length == 0)
    {
        Directory.Delete(folder, recursive: true);
    }
}
