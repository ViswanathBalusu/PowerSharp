// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

// Sample for FR-SCN-492 (T24.29.02): handout pages with six slides each. The files go to the folder of the first argument, or to a temporary one that is removed again.
string folder = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "powersharp-handouts-" + Path.GetRandomFileName());
_ = Directory.CreateDirectory(folder);
try
{
    using var presentation = Presentation.Create();
    for (int i = 0; i < 8; i++)
    {
        _ = presentation.Slides.Add(presentation.Layouts[0]);
    }

    var options = new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.SixHorizontal, PrintSlideNumbers = true } };
    int pages = 0;
    foreach (RenderedImage page in presentation.RenderPages(PageSelection.AllSlides, new RasterOptions { Width = 600 }, options))
    {
        using (page)
        {
            pages++;
            page.Save(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"handout-{pages}.png")));
        }
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"slides {presentation.Slides.Count}, handout pages {pages}"));
}
finally
{
    if (args.Length == 0)
    {
        Directory.Delete(folder, recursive: true);
    }
}
