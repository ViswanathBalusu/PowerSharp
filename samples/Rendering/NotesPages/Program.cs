// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;

// Sample for FR-SCN-492 (T24.29.02): one picture for the notes page of every slide. The files go to the folder of the first argument, or to a temporary one that is removed again.
string folder = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "powersharp-notespages-" + Path.GetRandomFileName());
_ = Directory.CreateDirectory(folder);
try
{
    using var presentation = Presentation.Create();
    foreach (string topic in (string[])["Goals", "Plan", "Budget"])
    {
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        slide.EnsureNotes().Text = "Say why " + topic.ToUpperInvariant() + " matters.";
    }

    int pages = 0;
    FileStream? file = null;
    presentation.SaveAsImages(
        page =>
        {
            file?.Dispose();
            pages++;
            return file = File.Create(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"notes-{page.Index + 1}.png")));
        },
        new RasterOptions { Width = 600 },
        new RenderOptions { PageLayout = new NotesPageLayout() });
    file?.Dispose();

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"slides {presentation.Slides.Count}, notes pages {pages}"));
}
finally
{
    if (args.Length == 0)
    {
        Directory.Delete(folder, recursive: true);
    }
}
