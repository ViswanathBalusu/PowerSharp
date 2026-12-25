// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// Sample for FR-SHP-183 (T09.27.03): a flowchart of aligned shapes, joined by connectors that stay with them. The files go to the folder of the first argument, or to a temporary one that is removed again.
string folder = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "powersharp-flowchartsample-" + Path.GetRandomFileName());
_ = Directory.CreateDirectory(folder);
try
{
    using var presentation = Presentation.Create();
    ShapeTree tree = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes;
    tree.Shapes.Clear();

    Rect2D At(double left, double top)
    {
        return new(Length.FromInches(left), Length.FromInches(top), Length.FromInches(2.4), Length.FromInches(0.8));
    }

    AutoShape start = tree.Shapes.AddAutoShape(PresetShape.FlowChartTerminator, At(3.0, 0.5), "Start");
    AutoShape work = tree.Shapes.AddAutoShape(PresetShape.FlowChartProcess, At(3.4, 2.0), "Write the draft");
    AutoShape check = tree.Shapes.AddAutoShape(PresetShape.FlowChartDecision, At(2.6, 3.5), "Approved?");
    AutoShape end = tree.Shapes.AddAutoShape(PresetShape.FlowChartTerminator, At(3.1, 5.5), "Publish");

    // The first shape stays where it is; the others get its horizontal center, and the space between all of them becomes equal.
    Shape[] steps = [start, work, check, end];
    tree.Align(steps, ShapeAlignment.Center, new AlignOptions { RelativeTo = AlignReference.KeyShape, KeyShape = start });
    tree.Distribute(steps, DistributeDirection.Vertical);

    // The connection sites of these shapes are counted from the top, counterclockwise: top 0, left 1, bottom 2, right 3.
    for (int i = 1; i < steps.Length; i++)
    {
        _ = tree.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(steps[i - 1], 2), ConnectorEndpoint.To(steps[i], 0));
    }

    _ = tree.Shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(check, 3), ConnectorEndpoint.To(work, 3));

    string path = Path.Combine(folder, "flowchart.pptx");
    presentation.Save(path);

    using var loaded = Presentation.Load(path);
    Shape[] shapes = [.. loaded.Slides[0].Shapes.Shapes];
    int connected = shapes.OfType<Connector>().Count(static line => line.Start is not null && line.End is not null);
    int centers = shapes.OfType<AutoShape>().Select(static shape => shape.GetEffectiveFrame().Value.Center.X.Emu).Distinct().Count();
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"shapes {shapes.OfType<AutoShape>().Count()}, connectors {connected}, distinct centers {centers}"));
}
finally
{
    if (args.Length == 0)
    {
        Directory.Delete(folder, recursive: true);
    }
}
