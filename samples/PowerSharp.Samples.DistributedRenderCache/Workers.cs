// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Samples.DistributedRenderCache;

/// <summary>What a worker of the sample does.</summary>
internal static class Workers
{
    /// <summary>Makes a deck of three slides, as bytes of a PPTX file.</summary>
    internal static byte[] CreateDeck()
    {
        using var presentation = Presentation.Create();
        for (int i = 0; i < 3; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
            slide.Shapes.Shapes.Clear();
            var box = new Rect2D(Length.FromPoints(100 + (i * 150)), Length.FromPoints(150), Length.FromPoints(200), Length.FromPoints(120));
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, box);
            shape.Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent1));
        }

        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    /// <summary>Loads a deck and renders its slides to PNG files, from the store where another worker has rendered them before.</summary>
    internal static List<byte[]> Render(byte[] deck, IRenderCacheStore store)
    {
        using var stream = new MemoryStream(deck);
        using var presentation = Presentation.Load(stream);
        var options = new RenderOptions { Cache = store };
        var pictures = new List<byte[]>();
        foreach (Slide slide in presentation.Slides)
        {
            using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = 320 }, options);
            pictures.Add(image.Encode().ToArray());
        }

        return pictures;
    }
}
