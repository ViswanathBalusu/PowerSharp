// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A deck as SVG files that share their resources, and one shape as SVG whose element gets a CSS class from a callback (IR-SVG-001).
// The first argument is the folder to write to; without it a temporary folder is used and removed.

using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp;
using PowerSharp.Export.Svg;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;

bool temporary = args.Length == 0;
string folder = temporary ? Directory.CreateTempSubdirectory("powersharp-svg-").FullName : args[0];
try
{
    using var presentation = Presentation.Create();
    foreach (string name in new[] { "Overview", "Details" })
    {
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(1)), name);
        box.Name = "Heading";
    }

    var output = new DirectoryExportOutput(folder, overwrite: true);
    // Fonts are files beside the pages; a font that several pages use is one file.
    SvgExportOptions page = SvgExportOptions.Default with { Fonts = SvgFontMode.Link, Resources = output };
    SvgDeckExportResult deck = presentation.SaveAsSvg(output, new SvgDeckOptions { Svg = page, SharedResources = true });
    foreach (string file in deck.Files.Order(StringComparer.Ordinal).Where(static file => file.EndsWith(".svg", StringComparison.Ordinal)))
    {
        // XDocument.Load throws when a file is not well-formed XML.
        Console.WriteLine($"{file}: root {XDocument.Load(Path.Combine(folder, file)).Root!.Name.LocalName}");
    }

    SvgExportOptions options = SvgExportOptions.Default with { Callbacks = new SvgCallbacks(OnShape: static context => context.AddClass("shape-heading")) };
    using var shape = new MemoryStream();
    _ = presentation.Slides[0].Shapes.Shapes[^1].SaveAsSvg(shape, options);
    shape.Position = 0;
    var one = XDocument.Load(shape);
    Console.WriteLine($"shape: class set {one.Descendants().Any(static element => (string?)element.Attribute("class") == "shape-heading")}");
}
finally
{
    if (temporary)
    {
        Directory.Delete(folder, recursive: true);
    }
}
