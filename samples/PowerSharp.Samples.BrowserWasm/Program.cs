// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The program behind the page. The page runs it once for each step, in the same runtime, and the open deck stays in memory between the steps. Files go through the file system
// that the runtime has in memory; nothing leaves the browser.
//   open <deck.pptx> <titles.txt>   opens a deck and writes the title of each slide on a line
//   slide <number> <slide.png>      draws a slide, the first being 1
//   pdf <deck.pdf>                  saves the deck as PDF
//   license <OFL.txt>               writes the license of the font

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Samples.BrowserWasm;

try
{
    switch (args)
    {
        case ["open", string deck, string titles]:
            OpenDeck.Open(deck);
            File.WriteAllLines(titles, OpenDeck.Current.Slides.Select(static slide => (slide.GetTitle() ?? string.Empty).ReplaceLineEndings(" ")));
            return 0;
        case ["slide", string number, string picture]:
            Slide slide = OpenDeck.Current.Slides[int.Parse(number, CultureInfo.InvariantCulture) - 1];
            using (RenderedImage image = slide.RenderToImage(new RasterOptions { Width = 480, Format = RasterFormat.Png, Backend = RasterBackendKind.Managed }, OpenDeck.Rendering))
            {
                File.WriteAllBytes(picture, image.Encode().ToArray());
            }

            return 0;
        case ["pdf", string file]:
            _ = OpenDeck.Current.SaveAsPdf(file, new PdfExportOptions { Rendering = OpenDeck.Rendering });
            return 0;
        case ["license", string file]:
            File.WriteAllBytes(file, OpenDeck.ReadResource("OFL.txt"));
            return 0;
        default:
            Console.Error.WriteLine("The page asked for a step that the program does not have.");
            return 2;
    }
}
catch (Exception error) when (error is PowerSharpException or IOException or InvalidOperationException)
{
    // The page shows what it finds on the error output.
    Console.Error.WriteLine(error.Message);
    return 1;
}
