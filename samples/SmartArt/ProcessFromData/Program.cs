// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A process diagram whose steps come from data.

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
(string Step, string Owner)[] steps = [("Plan", "Ana"), ("Build", "Ben"), ("Test", "Cleo"), ("Ship", "Dev")];
var options = new SmartArtCreateOptions { Nodes = [.. steps.Select(step => new SmartArtNodeSpec(step.Step, [new SmartArtNodeSpec(step.Owner)]))] };
SmartArtDiagram diagram = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicProcess, options).Diagram;
using (FileStream output = File.Create(Path.Combine(folder, "process.pptx")))
{
    presentation.Save(output, DocumentFormat.Pptx, save);
}

Console.WriteLine($"steps: {diagram.Nodes.Count}, nodes: {diagram.GetAllNodes().Count}");
Console.WriteLine("presentation written");
