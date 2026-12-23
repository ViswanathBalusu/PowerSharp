// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/guides/pictures.md</c> (T14.30.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PicturesGuideSnippets
{
    [TestMethod]
    public void TheCodeOfTheGuide_IsTheCodeThatRunsHere()
    {
        GuideDocument.AssertCompiled("pictures.md", "PicturesGuideSnippets.cs");
        GuideDocument.AssertLinks("pictures.md");
    }

    [TestMethod]
    public void TheProgramOfTheGuide_Runs()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-guide-");
        try
        {
            string photoPath = Path.Combine(directory.FullName, "photo.png");
            File.WriteAllBytes(photoPath, Photo());
            Run(photoPath);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static byte[] Photo()
    {
        using var image = RasterImage.Create(320, 200, PixelFormat.Rgb24);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                row[x * 3] = (byte)x;
                row[(x * 3) + 1] = (byte)y;
                row[(x * 3) + 2] = 128;
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return stream.ToArray();
    }

    private static void Run(string photoPath)
    {
        // Adding a picture.
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        PresentationImage photo = presentation.Images.AddFile(photoPath);

        var box = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(400), Length.FromPoints(300));
        PictureFrame natural = slide.Shapes.Shapes.AddPicture(photo.Reference);
        PictureFrame covering = slide.Shapes.Shapes.AddPicture(photo.Reference, box, PictureFit.Cover, new FocalPoint(0.5, 0.2));
        PictureFrame contained = slide.Shapes.Shapes.AddPicture(photo.Reference, box, PictureFit.Contain);

        // Picture placeholders.
        SlideLayout withPicture = presentation.Layouts.First(layout => layout.Shapes.Shapes.Any(shape => shape.Placeholder?.Type == PlaceholderType.Picture));
        Slide captioned = presentation.Slides.Add(withPicture);
        Shape placeholder = captioned.Shapes.Shapes.First(shape => shape.Placeholder?.Type == PlaceholderType.Picture);
        PictureFrame inPlaceholder = captioned.Shapes.Shapes.InsertPicture(placeholder, photo.Reference);

        // Crops.
        covering.CropToFill(FocalPoint.Center);
        covering.CropToAspectRatio(16.0 / 9);
        covering.SetCrop(new CropInsets(new Ratio(10_000), Ratio.Zero, new Ratio(10_000), Ratio.Zero));
        covering.CropToShape(PresetShape.Ellipse);
        contained.CropToFit();
        covering.ResetCrop();
        natural.ResetSize(ResetSizeMode.NaturalSizeFitToSlide);

        // SVG with a fallback.
        var svg = SvgImage.FromText("<svg xmlns='http://www.w3.org/2000/svg' width='80' height='80'><circle cx='40' cy='40' r='30' fill='teal'/></svg>");
        SvgImagePair pair = presentation.Images.AddSvg(svg, new AddSvgOptions(Fallback: File.ReadAllBytes(photoPath)));
        PictureFrame vector = slide.Shapes.Shapes.AddPicture(pair.Fallback.Reference, box);
        vector.Fill = vector.Fill with { Blip = presentation.Images.CreateBlip(pair.Svg) };

        // Linked images.
        var link = new Uri("https://example.com/photo.png");
        covering.SetLink(link);
        IResourceResolver resolver = ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent>
        {
            [link] = new ResourceContent(_ => new(File.OpenRead(photoPath)), Length: null, MediaType: "image/png"),
        });
        IReadOnlyList<LinkedImageResult> embedded = presentation.Images.EmbedLinkedImages(resolver);

        // Compression.
        CompressionReport report = presentation.CompressImages(new PictureCompressionOptions(PictureResolution.Ppi150));
        int removed = presentation.Images.RemoveUnused();

        // The same changes as operations.
        string target = ElementRef.Of(contained).ToString();
        ApplyResult result = presentation.Apply(
        [
            new CropImageOperation { Target = target, Mode = CropMode.Fill },
            new SetPictureLocksOperation { Target = target, Locks = new PictureLocksJson { NoChangeAspect = true } },
        ]);

        Assert.IsTrue(result.Succeeded, string.Join("; ", result.Errors.Select(static error => error.Message)));
        Assert.IsTrue(embedded.All(static one => one.IsEmbedded));
        Assert.IsNotNull(inPlaceholder);
        Assert.IsNotNull(vector);
        Assert.IsGreaterThanOrEqualTo(0, removed + report.Images.Count);
    }
}
