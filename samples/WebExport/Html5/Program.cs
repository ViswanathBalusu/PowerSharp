// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The deck as an HTML5 player with slides, keyboard control and notes (IR-WEB-001). The first argument is the folder to write to; without it the files stay in memory.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Export.Web;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;

using var presentation = Presentation.Create();
foreach (string name in new[] { "Overview", "Details" })
{
    Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
    AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(1)), name);
    box.Name = "Heading";
}

var output = new MemoryExportOutput();
WebExportResult result = presentation.SaveAsHtml5(output);
foreach (string name in result.Files.Order(StringComparer.Ordinal))
{
    if (args.Length > 0)
    {
        string path = Path.Combine(args[0], name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, output.Files[name].ToArray());
    }

    Console.WriteLine(name);
}

Console.WriteLine($"content security policy: {result.ContentSecurityPolicy.Length > 0}");
