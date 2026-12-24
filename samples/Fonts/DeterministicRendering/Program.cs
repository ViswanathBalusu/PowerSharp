// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The same pixels on every computer: the application names all fonts, and the fonts of the operating system are not used.

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using PowerSharp;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Samples.Fonts;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

const string Family = "Sample Sans";
var fonts = new FontOptions
{
    Sources = new FontSources { MemoryFonts = [SampleFont.Create(Family)], IncludeSystemFonts = false },
    DefaultRegularFont = Family,
};

byte[] deck = CreateDeck();
string first = Render(deck, fonts);
string second = Render(deck, fonts);
Console.WriteLine($"two renderings are the same: {first == second}");

// The transcript of the sample has this value, so CI compares it on every operating system.
Console.WriteLine($"SHA-256 of the pixels: {first}");

static string Render(byte[] deck, FontOptions fonts)
{
    using var presentation = Presentation.Load(new MemoryStream(deck), new LoadOptions { Fonts = fonts });
    using RenderedImage image = presentation.Slides[0].RenderToImage(new RasterOptions { Backend = RasterBackendKind.Managed }, new RenderOptions { Fonts = fonts });
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    int length = image.Width * image.Pixels.PixelFormat.GetBitsPerPixel() / 8;
    for (int row = 0; row < image.Height; row++)
    {
        hash.AppendData(image.Pixels.GetRowSpan(row)[..length]);
    }

    return Convert.ToHexString(hash.GetHashAndReset());
}

static byte[] CreateDeck()
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    foreach (Shape placeholder in slide.Shapes.Shapes.ToArray())
    {
        slide.Shapes.Shapes.Remove(placeholder);
    }

    AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, new Rect2D(Length.FromInches(2), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4)));
    shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(47, 111, 178));
    shape.EnsureTextBody().SetText("The same everywhere");
    using var output = new MemoryStream();
    presentation.Save(output, DocumentFormat.Pptx);
    return output.ToArray();
}
