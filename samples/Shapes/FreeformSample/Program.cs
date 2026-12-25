// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// Sample for FR-SHP-230 (T09.27.03): shapes with their own geometry, made from the path data of SVG. The files go to the folder of the first argument, or to a temporary one that is removed again.
string folder = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "powersharp-freeformsample-" + Path.GetRandomFileName());
_ = Directory.CreateDirectory(folder);
try
{
    // The same text that stands in the attribute d of an SVG path: a drop and a ring with a hole.
    (string Name, string Path)[] drawings =
    [
        ("Drop", "M 50 0 C 80 45 100 70 100 95 A 50 50 0 0 1 0 95 C 0 70 20 45 50 0 Z"),
        ("Ring", "M 50 0 A 50 50 0 1 1 50 100 A 50 50 0 1 1 50 0 Z M 50 25 A 25 25 0 1 0 50 75 A 25 25 0 1 0 50 25 Z"),
    ];

    using var presentation = Presentation.Create();
    ShapeTree tree = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes;
    tree.Shapes.Clear();
    double left = 1;
    foreach ((string name, string path) in drawings)
    {
        var geometry = CustomGeometry.FromSvgPathData(path);
        var bounds = new Rect2D(Length.FromInches(left), Length.FromInches(2), Length.FromInches(2.5), Length.FromInches(3));
        AutoShape shape = tree.Shapes.AddAutoShape(PresetShape.Rectangle, bounds);
        shape.Name = name;
        shape.Geometry = geometry;
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(68, 114, 196));
        left += 3.5;
    }

    string file = Path.Combine(folder, "freeform.pptx");
    presentation.Save(file);

    using var loaded = Presentation.Load(file);
    foreach (AutoShape shape in loaded.Slides[0].Shapes.Shapes.OfType<AutoShape>())
    {
        var geometry = (CustomGeometry)shape.Geometry!;
        Rect2D frame = shape.GetEffectiveFrame().Value.Bounds;
        string data = geometry.ToSvgPathData(frame.Width, frame.Height);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{shape.Name}: paths {geometry.Paths.Count}, closed parts {data.Count(static letter => letter == 'Z')}"));
    }
}
finally
{
    if (args.Length == 0)
    {
        Directory.Delete(folder, recursive: true);
    }
}
