// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Puts a picture into a placeholder, crops others to a shape and around their subject, and saves the deck (FR-IMG-118). The first argument is the folder of the file; without it a
// temporary folder is used.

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
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-pictures-").FullName;
string file = Path.Combine(folder, "pictures.pptx");
using (var presentation = Presentation.Create())
{
    PresentationImage photo = presentation.Images.Add(Photo());

    // The placeholder of the layout gives the frame its place, and the picture fills it.
    SlideLayout layout = presentation.Layouts.First(static one => one.Shapes.Shapes.Any(static shape => shape.Placeholder?.Type == PlaceholderType.Picture));
    Slide slide = presentation.Slides.Add(layout);
    Shape placeholder = slide.Shapes.Shapes.First(static shape => shape.Placeholder?.Type == PlaceholderType.Picture);
    PictureFrame inPlaceholder = slide.Shapes.Shapes.InsertPicture(placeholder, photo.Reference);
    inPlaceholder.Name = "In the placeholder";

    // A circle, and a square around what the picture shows, which is not in its middle.
    var square = new Rect2D(Length.FromInches(0.5), Length.FromInches(0.5), Length.FromInches(2), Length.FromInches(2));
    PictureFrame circle = slide.Shapes.Shapes.AddPicture(photo.Reference, square, PictureFit.Cover);
    circle.CropToShape(PresetShape.Ellipse);
    circle.Name = "Circle";
    PictureFrame subject = slide.Shapes.Shapes.AddPicture(photo.Reference, square with { Y = Length.FromInches(3) }, PictureFit.Stretch);
    subject.CropToFill(FocalPoint.Choose(photo, FocalPointMode.Auto, RenderingLayoutServices.Default.Images));
    subject.Name = "Subject";
    presentation.Save(file);
}

using var saved = Presentation.Load(file);
foreach (PictureFrame picture in saved.Slides[^1].Shapes.Shapes.OfType<PictureFrame>())
{
    RelativeRect crop = picture.Fill.SourceRect ?? RelativeRect.None;
    string shape = picture.Geometry is PresetGeometry preset ? preset.Preset.ToString() : "shape of the layout";
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{picture.Name}: {shape}, {crop.Left.Percent:F0}% cut on the left and {crop.Right.Percent:F0}% on the right"));
}

Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"images in the file: {saved.Images.Count}"));

// A striped balloon in the right half of a plain sky.
static byte[] Photo()
{
    using var image = RasterImage.Create(1200, 600, PixelFormat.Rgb24);
    for (int y = 0; y < image.Height; y++)
    {
        Span<byte> row = image.GetRowSpan(y);
        for (int x = 0; x < image.Width; x++)
        {
            bool balloon = ((x - 900) * (x - 900)) + ((y - 280) * (y - 280)) < 130 * 130;
            (byte red, byte green, byte blue) = !balloon ? ((byte)190, (byte)215, (byte)240) : x / 20 % 2 == 0 ? ((byte)200, (byte)30, (byte)40) : ((byte)250, (byte)240, (byte)220);
            (row[x * 3], row[(x * 3) + 1], row[(x * 3) + 2]) = (red, green, blue);
        }
    }

    using var output = new MemoryStream();
    image.Encode(output, new JpegEncoderOptions(Quality: 90));
    return output.ToArray();
}
