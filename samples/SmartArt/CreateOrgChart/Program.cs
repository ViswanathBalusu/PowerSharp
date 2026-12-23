// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// An organization chart with an assistant, saved as PPTX.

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
var team = new SmartArtCreateOptions
{
    Nodes =
    [
        new SmartArtNodeSpec("Director",
        [
            new SmartArtNodeSpec("Assistant", IsAssistant: true),
            new SmartArtNodeSpec("Engineering", [new SmartArtNodeSpec("Platform"), new SmartArtNodeSpec("Apps")]),
            new SmartArtNodeSpec("Sales"),
        ]),
    ],
};
SmartArtDiagram diagram = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.OrganizationChart, team).Diagram;
using (FileStream output = File.Create(Path.Combine(folder, "org-chart.pptx")))
{
    presentation.Save(output, DocumentFormat.Pptx, save);
}

Console.WriteLine($"nodes: {diagram.GetAllNodes().Count}, top: {diagram.Nodes.Count}");
Console.WriteLine($"assistants: {diagram.GetAllNodes().Count(node => node.IsAssistant)}");
Console.WriteLine("presentation written");
