// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Export.Xps;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

// Sample for IR-XPS-001 (T28.14.02): a deck with two sections is exported to MS XPS (.xps) and OpenXPS (.oxps), both with an outline and a
// thumbnail. The first argument is the folder of the files; without it they are written into a temporary directory that the sample removes.
bool temporary = args.Length == 0;
DirectoryInfo directory = temporary ? Directory.CreateTempSubdirectory("powersharp-xps-") : Directory.CreateDirectory(args[0]);
try
{
    using var presentation = Presentation.Create();
    foreach (string title in new[] { "Overview", "Details" })
    {
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        var box = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(1));
        _ = slide.Shapes.Shapes.AddTextBox(box, title);
        _ = presentation.Sections.Add(title, slide);
    }

    // The extension of the path selects the variant; the outline and the thumbnail are on by default.
    foreach (string name in new[] { "deck.xps", "deck.oxps" })
    {
        XpsExportResult result = presentation.SaveAsXps(Path.Combine(directory.FullName, name));
        // The size depends on the fonts of the computer, so only its presence is printed.
        Console.WriteLine($"{name}: {result.Variant}, {result.Summary.PageCount} pages, {(result.Summary.BytesWritten > 0 ? "written" : "empty")}");
    }
}
finally
{
    if (temporary)
    {
        directory.Delete(recursive: true);
    }
}
