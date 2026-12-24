// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Writes every image of a deck to a file of its own, as it is stored, and says where the deck uses it. The first argument is the folder of the files; without it a temporary folder is
// used. A second argument names a deck of your own.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-images-").FullName;
using Presentation presentation = args.Length > 1 ? Presentation.Load(args[1]) : Example();
int number = 0;
foreach (PresentationImage image in presentation.Images)
{
    number++;
    string extension = image.Format.ToString().ToLowerInvariant();
    string file = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"image-{number}.{extension}"));
    File.WriteAllBytes(file, image.ReadAllBytes().Span);

    // The files are the bytes of the deck, so an image program can open them.
    using var pixels = RasterImage.Decode(File.ReadAllBytes(file));
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"{Path.GetFileName(file)}: {pixels.Width} x {pixels.Height} pixels, used {image.Usages.Count} times"));
}

Console.WriteLine(number == Directory.GetFiles(folder, "image-*").Length ? "every image is a file" : "files are missing");

static Presentation Example()
{
    var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    var box = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(3), Length.FromInches(2));
    PresentationImage chart = presentation.Images.Add(Picture(300, 200, new PngEncoderOptions()));
    PresentationImage photo = presentation.Images.Add(Picture(640, 480, new JpegEncoderOptions(Quality: 85)));
    PresentationImage icon = presentation.Images.Add(Picture(48, 48, new GifEncoderOptions()));
    foreach (PresentationImage image in new[] { chart, photo, photo, icon })
    {
        _ = slide.Shapes.Shapes.AddPicture(image.Reference, box, PictureFit.Contain);
    }

    return presentation;
}

static byte[] Picture(int width, int height, EncoderOptions options)
{
    using var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
    for (int y = 0; y < height; y++)
    {
        image.GetRowSpan(y).Fill((byte)(y * 255 / height));
    }

    using var output = new MemoryStream();
    image.Encode(output, options);
    return output.ToArray();
}
