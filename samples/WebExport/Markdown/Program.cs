// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The deck as Markdown for a language model: one heading per slide and references to the elements (FR-WEB-254).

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

string markdown = presentation.ToMarkdown(new MarkdownExportOptions { Profile = MarkdownProfile.LlmFriendly });
if (args.Length > 0)
{
    File.WriteAllText(args[0], markdown);
}

Console.Write(markdown);
