// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using PowerSharp;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// Sample for FR-SCN-403 (T24.29.02): a page with the structure that tagged PDF and accessible HTML are made of, and a listing of that structure. The files go to the folder of the first argument, or to a temporary one that is removed again.
string folder = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "powersharp-taggedscene-" + Path.GetRandomFileName());
_ = Directory.CreateDirectory(folder);
try
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
    slide.Shapes.Shapes.Clear();

    Rect2D Box(double top, double height)
    {
        return new(Length.FromInches(1), Length.FromInches(top), Length.FromInches(8), Length.FromInches(height));
    }

    AutoShape title = slide.Shapes.Shapes.AddTextBox(Box(0.5, 1), "Results of the year");
    title.Placeholder = new Placeholder(PlaceholderType.Title);
    _ = slide.Shapes.Shapes.AddTextBox(Box(2, 1), "Sales grew in every region.");
    AutoShape mark = slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, Box(3.5, 2));
    mark.AltText = "A large green dot";

    ScenePage page = slide.BuildScene(new RenderOptions { Structure = StructureMode.Tagged });

    // One line for each element of the structure, indented by its depth. Artifacts are what a screen reader skips.
    var tree = new StringBuilder();
    int depth = 0;
    foreach (Command command in page.DisplayList.Commands.ToArray())
    {
        switch (command.Opcode)
        {
            case Opcode.BeginTag:
                var tag = (StructureTag)page.DisplayList.Resources[command.AsBeginTag().Tag];
                _ = tree.Append(' ', 2 * depth++).Append(tag.Role).Append(tag.AlternateText is { } text ? ": " + text : string.Empty).Append('\n');
                break;
            case Opcode.BeginArtifact:
                _ = tree.Append(' ', 2 * depth++).Append("Artifact ").Append(command.AsBeginArtifact().Kind).Append('\n');
                break;
            case Opcode.EndTag or Opcode.EndArtifact:
                depth--;
                break;
            default:
                break;
        }
    }

    File.WriteAllText(Path.Combine(folder, "structure.txt"), tree.ToString());
    Console.Write(tree.ToString());
}
finally
{
    if (args.Length == 0)
    {
        Directory.Delete(folder, recursive: true);
    }
}
