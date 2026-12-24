// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Reduces the pictures of a deck to what the slides show and saves it (FR-IMG-130). The first argument is the folder of the files; without it a temporary folder is used.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Images.Compression;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-compress-").FullName;
string before = Path.Combine(folder, "before.pptx");
string after = Path.Combine(folder, "after.pptx");
using (Presentation presentation = Example())
{
    presentation.Save(before);

    // ContentAware lets a photograph that is stored as PNG become a JPEG file, and a screenshot a PNG file.
    CompressionReport report = presentation.CompressImages(new PictureCompressionOptions(PictureResolution.Ppi150) { ContentAware = true });
    presentation.Save(after);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"images changed: {report.Images.Count}"));
}

using var original = Presentation.Load(before);
using var smaller = Presentation.Load(after);
foreach ((PictureFrame old, PictureFrame now) in original.Slides[^1].Shapes.Shapes.OfType<PictureFrame>().Zip(smaller.Slides[^1].Shapes.Shapes.OfType<PictureFrame>()))
{
    Console.WriteLine($"{old.Name}: {Describe(original, old)} -> {Describe(smaller, now)}");
}

Console.WriteLine(new FileInfo(after).Length * 2 < new FileInfo(before).Length ? "the file is less than half as large" : "the file is not much smaller");

static string Describe(Presentation presentation, PictureFrame picture)
{
    PresentationImage image = picture.Image!.Value.Resolve(presentation);
    return string.Create(CultureInfo.InvariantCulture, $"{image.Info.PixelWidth} x {image.Info.PixelHeight} {image.Format}");
}

static Presentation Example()
{
    var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    PresentationImage photo = presentation.Images.Add(Photo());

    // The slide shows 1600 pixels on four inches, and of the second picture only the left half.
    var box = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(3));
    slide.Shapes.Shapes.AddPicture(photo.Reference, box, PictureFit.Stretch).Name = "Whole";
    PictureFrame half = slide.Shapes.Shapes.AddPicture(photo.Reference, box with { X = Length.FromInches(6), Width = Length.FromInches(2) }, PictureFit.Stretch);
    half.SetCrop(new CropInsets(Ratio.Zero, Ratio.Zero, Ratio.FromFraction(0.5), Ratio.Zero));
    half.Name = "Left half";
    return presentation;
}

// Soft light with a little noise, as a camera gives it, in a format that suits it badly.
static byte[] Photo()
{
    using var image = RasterImage.Create(1600, 1200, PixelFormat.Rgb24);
    uint noise = 1;
    for (int y = 0; y < image.Height; y++)
    {
        Span<byte> row = image.GetRowSpan(y);
        for (int x = 0; x < image.Width * 3; x++)
        {
            noise = (noise * 1_103_515_245) + 12_345;
            row[x] = (byte)(40 + (x * 90 / row.Length) + (y * (60 + (x % 3 * 20)) / image.Height) + (noise >> 29));
        }
    }

    using var output = new MemoryStream();
    image.Encode(output, new PngEncoderOptions());
    return output.ToArray();
}
