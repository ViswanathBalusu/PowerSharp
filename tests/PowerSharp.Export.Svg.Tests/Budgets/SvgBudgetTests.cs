// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Budgets;

/// <summary>Memory and concurrency of SVG and EMF exports (T29.17.02, NFR-SVG-005, NFR-SVG-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SVG-007")]
public sealed class SvgBudgetTests
{
    [TestMethod]
    public void ConcurrentExports_GiveTheBytesOfSequentialOnes()
    {
        using Presentation presentation = Deck(3, shapes: 4);
        byte[][] sequential = [.. presentation.Slides.Select(static slide => Svg(slide))];
        byte[][] metafiles = [.. presentation.Slides.Select(static slide => Emf(slide))];

        byte[][] svg = new byte[12][];
        byte[][] emf = new byte[12][];
        _ = Parallel.For(0, svg.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            svg[i] = Svg(presentation.Slides[i % 3]);
            emf[i] = Emf(presentation.Slides[i % 3]);
        });

        for (int i = 0; i < svg.Length; i++)
        {
            CollectionAssert.AreEqual(sequential[i % 3], svg[i]);
            CollectionAssert.AreEqual(metafiles[i % 3], emf[i]);
        }
    }

    [TestMethod]
    [Requirement("NFR-SVG-005")]
    [DataRow(false, DisplayName = "SVG")]
    [DataRow(true, DisplayName = "EMF")]
    public void ExportOfATypicalSlide_AllocatesAtMostFourTimesItsOutputAndThePictures(bool metafile)
    {
        // 40 shapes, two pictures and about 500 glyphs, as NFR-SVG-001 describes the typical slide. The bytes allocated are more than what is in use at any one time, so the limit holds
        // for that too.
        const int Width = 480;
        const int Height = 320;
        using Presentation presentation = Deck(1, shapes: 38);
        Slide slide = presentation.Slides[0];
        for (int i = 0; i < 2; i++)
        {
            _ = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(Photograph(Width, Height, seed: i)).Reference, ExportDecks.Box(40 + (i * 450), 300, 400, 200));
        }

        using var output = new MemoryStream();
        long allocated = long.MaxValue;
        for (int i = 0; i < 6; i++)
        {
            output.SetLength(0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            _ = metafile ? (object)slide.SaveAsEmf(output) : slide.SaveAsSvg(output);
            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        long limit = (4 * output.Length) + (2 * 4 * Width * Height);
        Assert.IsLessThanOrEqualTo(limit, allocated, $"{output.Length} bytes of output");
    }

    // Smooth with a little noise, which compresses like a photograph.
    private static ReadOnlyMemory<byte> Photograph(int width, int height, int seed)
    {
        var random = new Random(seed);
        using var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 3 * width; x++)
            {
                row[x] = (byte)(((x + y) / 8) + random.Next(8));
            }
        }

        using var file = new MemoryStream();
        image.Encode(file, new PngEncoderOptions());
        return file.ToArray();
    }

    private static byte[] Svg(Slide slide)
    {
        using var output = new MemoryStream();
        _ = slide.SaveAsSvg(output);
        return output.ToArray();
    }

    private static byte[] Emf(Slide slide)
    {
        using var output = new MemoryStream();
        _ = slide.SaveAsEmf(output);
        return output.ToArray();
    }

    private static Presentation Deck(int slides, int shapes)
    {
        var presentation = Presentation.Create();
        for (int s = 0; s < slides; s++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
            for (int i = 0; i < shapes; i++)
            {
                _ = slide.Shapes.Shapes.AddTextBox(ExportDecks.Box((i % 10) * 90, (i / 10) * 25, 85, 22), $"Shape {s} {i}");
            }
        }

        return presentation;
    }
}
