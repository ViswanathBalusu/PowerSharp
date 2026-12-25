// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Samples.RasterOutput;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

// PNG thumbnails, a multi-page fax TIFF (CCITT Group 4, 1 bit), a 1-bit BMP and an indexed GIF from a deck that the sample
// builds itself (T25.19.02). The deck has no text, so that the pixels do not depend on the fonts of the computer. The files go to
// a temporary folder that the sample removes, or to the folder given as the first argument. Byte counts differ between versions
// and are written to standard error; standard output holds what every computer gets.
bool keep = args.Length > 0;
string folder = keep ? Directory.CreateDirectory(args[0]).FullName : Directory.CreateTempSubdirectory("powersharp-raster-").FullName;
try
{
    using Presentation presentation = BuildDeck();
    var sink = new CollectingDiagnosticsSink();
    var render = new RenderOptions { Diagnostics = sink };
    int printed = 0;

    int number = 0;
    foreach (Slide slide in presentation.Slides)
    {
        number++;
        using RenderedImage thumbnail = slide.RenderToImage(new RasterOptions { Width = 320 }, render);
        string name = string.Create(CultureInfo.InvariantCulture, $"slide{number}.png");
        byte[] png = Write(name, thumbnail.Encode(RasterFormat.Png).ToArray());
        FileChecks.Png(png);
        Report(name, $"{thumbnail.Width} x {thumbnail.Height}, PNG signature", sink, ref printed);
    }

    using (var tiff = new MemoryStream())
    {
        presentation.SaveAsTiff(tiff, new TiffOptions
        {
            Compression = TiffOutputCompression.CcittGroup4,
            PixelFormat = RasterPixelFormat.Indexed1,
            BlackWhite = BlackWhiteConversion.Auto,
            Render = render,
        });
        int pages = FileChecks.CountGroup4Pages(Write("deck.tif", tiff.ToArray()));
        if (pages != presentation.Slides.Count)
        {
            throw new InvalidDataException("the TIFF does not have one page for each slide");
        }

        Report("deck.tif", string.Create(CultureInfo.InvariantCulture, $"{pages} pages, 1 bit, CCITT Group 4"), sink, ref printed);
    }

    using (RenderedImage fax = presentation.Slides[0].RenderToImage(
        new RasterOptions { Width = 640, PixelFormat = RasterPixelFormat.Indexed1, BlackWhite = BlackWhiteConversion.Auto }, render))
    {
        FileChecks.OneBitBmp(Write("slide1.bmp", fax.Encode(RasterFormat.Bmp).ToArray()));
        Report("slide1.bmp", $"{fax.Width} x {fax.Height}, 1 bit", sink, ref printed);
    }

    using (RenderedImage indexed = presentation.Slides[0].RenderToImage(new RasterOptions { Width = 320, PixelFormat = RasterPixelFormat.Indexed8 }, render))
    {
        FileChecks.Gif(Write("slide1.gif", indexed.Encode(RasterFormat.Gif).ToArray()));
        Report("slide1.gif", $"{indexed.Width} x {indexed.Height}, GIF signature", sink, ref printed);
    }
}
finally
{
    if (!keep)
    {
        Directory.Delete(folder, recursive: true);
    }
}

byte[] Write(string name, byte[] bytes)
{
    File.WriteAllBytes(Path.Combine(folder, name), bytes);
    Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {bytes.Length} bytes"));
    return bytes;
}

// The sink keeps every diagnostic, so each output prints those that arrived since the one before it.
static void Report(string name, string facts, CollectingDiagnosticsSink sink, ref int printed)
{
    Console.WriteLine($"{name}: {facts}");
    IReadOnlyList<Diagnostic> diagnostics = sink.Diagnostics;
    for (; printed < diagnostics.Count; printed++)
    {
        Console.WriteLine($"  {diagnostics[printed].Code}: {diagnostics[printed].Message}");
    }
}

static Presentation BuildDeck()
{
    var presentation = Presentation.Create();
    (PresetShape Preset, int Red, int Green, int Blue)[] slides =
    [
        (PresetShape.Rectangle, 47, 111, 178),
        (PresetShape.Ellipse, 192, 80, 77),
        (PresetShape.Triangle, 112, 173, 71),
    ];
    foreach ((PresetShape preset, int red, int green, int blue) in slides)
    {
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        var bounds = new Rect2D(Length.FromInches(2), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(preset, bounds);
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb((byte)red, (byte)green, (byte)blue));
    }

    return presentation;
}
