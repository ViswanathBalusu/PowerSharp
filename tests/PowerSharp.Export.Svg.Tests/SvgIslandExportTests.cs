// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Svg.Tests.Images;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using BlendMode = PowerSharp.Graphics.Layers.BlendMode;

namespace PowerSharp.Export.Svg.Tests;

/// <summary>Pictures that stand for constructs of a page: blends over their backdrop (FR-SVG-041) and cropped vector pictures (FR-SVG-054).</summary>
[TestClass]
public sealed class SvgIslandExportTests
{
    private static readonly ColorF s_yellow = new(1f, 1f, 0f, 1f);
    private static readonly ColorF s_cyan = new(0f, 1f, 1f, 1f);

    [TestMethod]
    [Requirement("FR-SVG-041")]
    [DataRow(false)]
    [DataRow(true)]
    public void AMultiplyLayerUnderSvg11_IsAPictureOverItsBackdrop(bool insideAGroup)
    {
        var scene = new SvgPictureScene();
        DisplayListBuilder builder = scene.Builder;
        SvgPictureScene.Fill(builder, 0f, 0f, 200f, 100f, s_yellow);
        if (insideAGroup)
        {
            builder.PushLayer(new LayerParams(0.5f, BlendMode.Normal, false));
        }

        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply, false));
        SvgPictureScene.Fill(builder, 10f, 10f, 20f, 20f, s_cyan);
        builder.PopLayer();
        if (insideAGroup)
        {
            builder.PopLayer();
        }

        string svg = scene.Emit();

        Assert.DoesNotContain("opacity=", svg);
        Assert.Contains("<image", svg);
        byte[] pixels = SvgPictureScene.Pixels(scene.Written.Single(), out int width, out int height);
        int middle = 4 * ((height / 2 * width) + (width / 2));

        // Cyan times yellow is green; at half opacity over yellow it is half way from yellow to green.
        Assert.AreEqual(insideAGroup ? 128d : 0d, pixels[middle], 1d);
        Assert.AreEqual(255, pixels[middle + 1]);
        Assert.AreEqual(0, pixels[middle + 2]);
    }

    [TestMethod]
    [Requirement("FR-SVG-054")]
    public void TheHiddenPartOfACroppedVectorPicture_IsNowhereInTheFile()
    {
        // The left half is shown: green. The right half is cropped away: magenta, a word and an ID.
        const string Picture =
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"200\" height=\"100\" viewBox=\"0 0 200 100\">"
            + "<rect width=\"100\" height=\"100\" fill=\"#00ff00\"/>"
            + "<rect x=\"100\" width=\"100\" height=\"100\" fill=\"#ff00ff\"/>"
            + "<text x=\"120\" y=\"50\" font-family=\"Arial\" font-size=\"12\">QZXSECRET</text></svg>";
        using var presentation = Presentation.Create();
        ImageReference raster = presentation.Images.Add(Red()).Reference;
        ImageReference vector = presentation.Images.Add(Encoding.UTF8.GetBytes(Picture)).Reference;
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        foreach (Shape placeholder in slide.Shapes.Shapes.ToArray())
        {
            _ = slide.Shapes.Shapes.Remove(placeholder);
        }

        AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, ExportDecks.Box(100, 100, 201.3, 201.3));
        box.Format.Fill = new PictureFill(new Blip(raster, svgImage: vector), new RelativeRect(new Ratio(0), new Ratio(0), new Ratio(50_000), new Ratio(0)), new StretchMode(null));

        string cropped = slide.ToSvgString();
        string whole = slide.ToSvgString(SvgExportOptions.Default with { DeleteCroppedAreas = false });

        Assert.Contains("#ff00ff", whole);
        Assert.DoesNotContain("ff00ff", cropped);
        Assert.DoesNotContain("QZX", cropped);
        Assert.DoesNotContain(">Q<", cropped);
        Match[] pictures = [.. Regex.Matches(cropped, "base64,([A-Za-z0-9+/=]+)", RegexOptions.None, TimeSpan.FromSeconds(5)).Cast<Match>()];
        Assert.IsNotEmpty(pictures);
        bool green = false;
        foreach (Match match in pictures)
        {
            byte[] file = Convert.FromBase64String(match.Groups[1].Value);
            if (!file.AsSpan(0, 4).SequenceEqual<byte>([0x89, 0x50, 0x4E, 0x47]))
            {
                continue;
            }

            byte[] pixels = SvgPictureScene.Pixels(file, out _, out _);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                Assert.IsFalse(pixels[i + 3] > 0 && pixels[i] > 128 && pixels[i + 2] > 128, "A picture holds a magenta pixel.");
                green |= pixels[i + 3] > 0 && pixels[i + 1] > 200 && pixels[i] < 50;
            }
        }

        Assert.IsTrue(green, "The visible half is drawn.");
    }

    private static byte[] Red()
    {
        using var image = RasterImage.Create(2, 2, PixelFormat.Rgba32);
        for (int y = 0; y < 2; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            row.Clear();
            (row[0], row[3], row[4], row[7]) = (255, 255, 255, 255);
        }

        using var file = new MemoryStream();
        image.Encode(file, new PngEncoderOptions());
        return file.ToArray();
    }
}
