// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Tests.Fonts;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using ImageFormat = PowerSharp.Graphics.Images.ImageFormat;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>An export whose one page is the display list that a test records: the parts of the package and its page.</summary>
internal sealed record XpsExported(XpsExportResult Result, Dictionary<string, byte[]> Parts)
{
    public const string PageName = "Documents/1/Pages/1.fpage";

    public XElement Page => XpsTestPackage.Load(Parts[PageName]);

    public string Markup => Encoding.UTF8.GetString(Parts[PageName]);

    public XElement[] All(string localName)
    {
        return [.. Page.Descendants().Where(e => e.Name.LocalName == localName)];
    }

    public XElement One(string localName)
    {
        return All(localName).Single();
    }

    public byte[][] ImageParts()
    {
        return [.. Parts.Where(p => p.Key.Contains("Images/", StringComparison.Ordinal)).Select(p => p.Value)];
    }
}

internal static class XpsTestExport
{
    public static XpsExported Run(Action<DisplayListBuilder, Presentation> draw, XpsExportOptions? options = null)
    {
        using Presentation presentation = XpsTestPackage.Deck(1);
        using var output = new MemoryStream();
        XpsExportOptions effective = options ?? new XpsExportOptions { Thumbnail = null };
        XpsExportResult result = XpsExportPipeline.Export(presentation, output, effective, effective.Variant, extensionMismatch: false, default, page =>
        {
            var builder = new DisplayListBuilder(page.PageSize);
            draw(builder, presentation);
            return builder.Build();
        });
        _ = XpsTestPackage.Check(output.ToArray());
        return new XpsExported(result, XpsTestPackage.Read(output.ToArray()));
    }

    public static Path Box(float x, float y, float width, float height)
    {
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2(x, y));
        _ = builder.LineTo(new Vector2(x + width, y));
        _ = builder.LineTo(new Vector2(x + width, y + height));
        _ = builder.LineTo(new Vector2(x, y + height));
        return builder.Close().ToPath();
    }

    public static void Fill(DisplayListBuilder builder, Paint paint, float x = 100f, float y = 100f, float width = 100f, float height = 50f)
    {
        builder.FillPath(builder.AddPath(Box(x, y, width, height)), builder.AddPaint(paint));
    }

    public static SolidPaint Red(float alpha = 1f)
    {
        return new SolidPaint(new ColorF(1f, 0f, 0f, alpha));
    }

    public static GradientStops Stops(ColorF first, ColorF last)
    {
        return GradientStops.Create([new GradientStop(0f, first), new GradientStop(1f, last)]);
    }

    public static byte[] Picture(int width, int height, bool jpeg, double dpi)
    {
        using var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < row.Length; x++)
            {
                row[x] = (byte)((x * 7) + (y * 3));
            }
        }

        using var output = new MemoryStream();
        if (jpeg)
        {
            image.Encode(output, new JpegEncoderOptions(Quality: 90, Dpi: dpi));
        }
        else
        {
            image.Encode(output, new PngEncoderOptions(Dpi: dpi));
        }

        return output.ToArray();
    }

    public static ImageResource Image(Presentation presentation, byte[] data, int width, int height, bool jpeg, float dpi, ImageColorSpace space = ImageColorSpace.Srgb, AddImageOptions? add = null)
    {
        PresentationImage stored = presentation.Images.Add(data, add);
        return ImageResource.CreateRaster(stored.Id, jpeg ? ImageFormat.Jpeg : ImageFormat.Png, new PowerSharp.Graphics.Geometry.Size2I(width, height), dpi, dpi, space);
    }

    /// <summary>A vector image whose content is a red square of 10 x 10 units.</summary>
    public static ImageResource Vector(DisplayListBuilder builder, Presentation presentation)
    {
        DisplayListBuilder content = builder.BeginSubList();
        Fill(content, Red(), 0f, 0f, 10f, 10f);
        PresentationImage stored = presentation.Images.Add(Picture(2, 2, jpeg: false, 96d));
        return ImageResource.CreateVector(stored.Id, ImageFormat.Svg, content.EndSubList(), new SizeF(10f, 10f));
    }

    public static FontFace Face(int fsType = 0)
    {
        return FontFace.Load(SyntheticTrueTypeFont.Build(fsType: fsType), new FontLoadOptions())[0];
    }

    /// <summary>A run of one character per glyph: A = 1 (600 units), B = 2 (600), C = 3 (700), D = 4 (550), space = 5 (300), glyph 0 (500), of 1000 units per em.</summary>
    public static GlyphRun Run(
        string text,
        uint[] glyphs,
        float[] advances,
        float em = 20f,
        float x = 100f,
        float y = 200f,
        int level = 0,
        SyntheticStyle style = default,
        GlyphOrientation orientation = GlyphOrientation.Horizontal,
        FontFace? face = null,
        PointF[]? offsets = null)
    {
        var clusters = new GlyphCluster[glyphs.Length];
        for (int i = 0; i < glyphs.Length; i++)
        {
            clusters[i] = new GlyphCluster(level % 2 == 0 ? i : glyphs.Length - 1 - i, 1);
        }

        return GlyphRun.Create(
            face ?? Face(), em, glyphs, GlyphPositions.Create(advances, offsets ?? new PointF[glyphs.Length]), new PointF(x, y), orientation, level, "en-US", text, clusters, new VerticalGlyphForm[glyphs.Length], style);
    }

    public static void Draw(DisplayListBuilder builder, GlyphRun run, Paint? fill = null)
    {
        builder.DrawGlyphRun(builder.AddGlyphRun(run), builder.AddPaint(fill ?? Red()));
    }
}
