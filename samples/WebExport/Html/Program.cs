// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The deck as one self-contained HTML page (IR-WEB-001). The first argument is the file to write; without it the page stays in memory.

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
WebExportResult result = presentation.SaveAsHtml(file);
if (args.Length > 0)
{
    File.WriteAllBytes(args[0], file.ToArray());
}

string html = System.Text.Encoding.UTF8.GetString(file.ToArray());
Console.WriteLine($"starts with a doctype: {html.StartsWith("<!DOCTYPE html>", StringComparison.OrdinalIgnoreCase)}");
Console.WriteLine($"both headings are text: {html.Contains("Overview", StringComparison.Ordinal) && html.Contains("Details", StringComparison.Ordinal)}");
Console.WriteLine($"loads nothing from a server: {!html.Contains("src=\"http", StringComparison.Ordinal)}");
Console.WriteLine($"has a content security policy: {result.ContentSecurityPolicy.Length > 0}");
