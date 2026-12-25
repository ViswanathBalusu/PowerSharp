// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The deck as an animated GIF, one frame per slide (IR-WEB-001). The first argument is the file to write; without it the picture stays in memory.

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

using var file = new MemoryStream();
GifExportResult result = presentation.SaveAsGif(file, new GifExportOptions { FrameSize = new(480, 270) });
if (args.Length > 0)
{
    File.WriteAllBytes(args[0], file.ToArray());
}

Console.WriteLine($"header {System.Text.Encoding.ASCII.GetString(file.ToArray(), 0, 6)}");
Console.WriteLine($"frames {result.FrameCount}, duration {result.TotalDuration.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)} s");
