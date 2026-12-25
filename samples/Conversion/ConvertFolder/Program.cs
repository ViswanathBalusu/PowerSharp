// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Every presentation of a folder is converted to PDF in one call (FR-LOW-020). A file that cannot be converted is listed and does not stop the others.
// The arguments are the folder of the presentations and the folder of the results; without them the sample makes both and removes them.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Conversion;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

bool temporary = args.Length < 2;
string root = temporary ? Directory.CreateTempSubdirectory("powersharp-folder-").FullName : string.Empty;
string inputs = temporary ? Path.Combine(root, "in") : args[0];
string outputs = temporary ? Path.Combine(root, "out") : args[1];
try
{
    if (temporary)
    {
        _ = Directory.CreateDirectory(inputs);
        foreach (string name in new[] { "first", "second" })
        {
            using var presentation = Presentation.Create();
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1)), name);
            presentation.Save(Path.Combine(inputs, name + ".pptx"));
        }

        File.WriteAllText(Path.Combine(inputs, "broken.pptx"), "not a presentation");
    }

    string[] files = [.. Directory.EnumerateFiles(inputs, "*.pptx").Order(StringComparer.Ordinal)];
    BatchConversionResult batch = Converter.ConvertBatch(files, outputs, new ConvertOptions { Format = ExportFormat.Pdf });
    foreach (BatchItemResult item in batch.Items)
    {
        string name = Path.GetFileName(item.InputPath);
        Console.WriteLine(item.Result is { } converted ? $"{name}: {converted.PageCount} pages" : $"{name}: failed with {item.ErrorCode}");
    }
}
finally
{
    if (temporary)
    {
        Directory.Delete(root, recursive: true);
    }
}
