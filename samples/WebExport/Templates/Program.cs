// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The HTML export with a template of the caller in place of a built-in one (FR-WEB-207). The template here puts a footer below the deck.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Export.Web;
using PowerSharp.Export.Web.Templating;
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

HtmlTemplateSet templates = HtmlTemplateSet.Default.With(HtmlTemplateSet.Foot, "<footer>Internal use only</footer>" + HtmlTemplateSet.Default.GetText(HtmlTemplateSet.Foot));
using var file = new MemoryStream();
_ = presentation.SaveAsHtml(file, new HtmlExportOptions { Templates = templates });
if (args.Length > 0)
{
    File.WriteAllBytes(args[0], file.ToArray());
}

Console.WriteLine($"footer written: {System.Text.Encoding.UTF8.GetString(file.ToArray()).Contains("<footer>Internal use only</footer>", StringComparison.Ordinal)}");
