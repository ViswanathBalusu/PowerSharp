// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

// Each scenario does its work, prints the marker line of ColdRunner.Marker and ends. "empty" is the cost of the process alone.
switch (args)
{
    case ["empty"]:
        break;
    case ["create"]:
        using (var presentation = Presentation.Create())
        using (var target = new MemoryStream())
        {
            presentation.Save(target, DocumentFormat.Pptx);
        }

        break;
    case ["load", var path]:
        using (var presentation = Presentation.Load(File.ReadAllBytes(path)))
        {
            _ = presentation.Slides.Count;
        }

        break;
    // The first render of the process, as an app does it: load, draw one slide with the fonts of the system, encode. 960 pixels are half of a full screen.
    case ["render", var path]:
        using (var presentation = Presentation.Load(File.ReadAllBytes(path)))
        {
            using RenderedImage image = presentation.Slides[0].RenderToImage(new RasterOptions { Width = 960, Format = RasterFormat.Png });
            _ = image.Encode().Length;
        }

        break;
    default:
        Console.Error.WriteLine("usage: PowerSharp.Startup empty | create | load <deck> | render <deck>");
        return 2;
}

Console.WriteLine("POWERSHARP-MARK " + args[0]);
return 0;
