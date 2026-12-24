// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Shapes;

// Sample for FR-CHM-437 (T16.30.03): an agent batch adds a chart and then sets its value axis.
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
var engine = new OperationEngine(OperationRegistry.Core);

string add = """
    { "ops": [ { "op": "addChart", "slide": "#", "bounds": { "x": "1in", "y": "1in", "width": "8in", "height": "5in" },
                 "type": "clusteredColumn", "title": "Sales", "csv": "Quarter,North\r\nQ1,10\r\nQ2,14" } ] }
    """.Replace("#", ElementRef.Of(slide).ToString(), StringComparison.Ordinal);
ApplyResult added = engine.Apply(presentation, RequestReader.Read(add, OperationRegistry.Core, null).Request!.Operations, ApplyOptions.Default);
Console.WriteLine($"addChart {added.Status}");

ChartFrame frame = slide.Shapes.Shapes.OfType<ChartFrame>().Single();
string axis = """{ "ops": [ { "op": "setAxis", "target": "#", "min": 0, "max": 20 } ] }""".Replace("#", ElementRef.Of(frame.Chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!).ToString(), StringComparison.Ordinal);
ApplyResult changed = engine.Apply(presentation, RequestReader.Read(axis, OperationRegistry.Core, null).Request!.Operations, ApplyOptions.Default);
Console.WriteLine($"setAxis {changed.Status}");

using var file = new MemoryStream();
presentation.Save(file, DocumentFormat.Pptx);
if (args.Length > 0)
{
    // A name after the command keeps the file.
    File.WriteAllBytes(args[0], file.ToArray());
}

Console.WriteLine($"saved {file.Length > 0}");
