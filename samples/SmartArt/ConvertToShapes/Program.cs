// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Turns a diagram into a group of ordinary shapes.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-smartart-").FullName;
_ = Directory.CreateDirectory(folder);
var bounds = new Rect2D(Length.FromPoints(40), Length.FromPoints(80), Length.FromPoints(640), Length.FromPoints(380));
var save = new SaveOptions { Layout = RenderingLayoutServices.Default };

using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
var options = new SmartArtCreateOptions { Nodes = [new SmartArtNodeSpec("One"), new SmartArtNodeSpec("Two"), new SmartArtNodeSpec("Three")] };
SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicProcess, options);
GroupShape group = frame.ConvertToShapes(RenderingLayoutServices.Default.SmartArt);
using (FileStream output = File.Create(Path.Combine(folder, "shapes.pptx")))
{
    presentation.Save(output, DocumentFormat.Pptx, save);
}

Console.WriteLine($"diagrams left: {slide.Shapes.Descendants().OfType<SmartArtFrame>().Count()}");
Console.WriteLine($"group has shapes: {group.Shapes.Count > 0}");
Console.WriteLine("presentation written");
