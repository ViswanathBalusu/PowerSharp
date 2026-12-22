// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Export.Pdf.Tests.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>T27.10.08: runs in fonts that may not be embedded, as pixels with text in another font.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RestrictedRunRasterizerTests
{
    private const float Dpi = 192f;

    [TestMethod]
    [Requirement("RR-PDF-013")]
    public void Island_LooksLikeTheRunAndExtracts()
    {
        GlyphRun run = TextFiles.Run([1, 2, 3, 4], "ABCD", face: TextFiles.Load(fsType: 2), size: 24f, advances: [14f, 15f, 17f, 13f]);
        byte[] file = TextFiles.Write(TextFiles.Page(run), new PdfFontOptions { Restricted = RestrictedFontHandling.Raster }, fallbacks: [TextFiles.Face]);

        PageText page = TextFiles.Extract(file);
        Assert.AreEqual("ABCD", page.Text.Trim());
        Assert.IsTrue(page.Codes.All(static code => code.Mode == 3));
        Assert.AreEqual(1, page.Codes.Select(static code => code.Font).Distinct().Count());
        double[] expected = [50, 64, 79, 96];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], page.Codes[i].X, 0.001);
        }

        // Only the program of the other font is in the file.
        Assert.Contains("+Synth-0", TestDeck.ExportedPdfText(file));
        Assert.DoesNotContain("Synth-2", TestDeck.ExportedPdfText(file));

        // The placement of the picture is the matrix before Do: width 0 0 -height x y, the image flipped into the y-down space of the content.
        Match place = Regex.Match(TextFiles.Content(file), "(\\S+) 0 0 (\\S+) (\\S+) (\\S+) cm\\n/\\S+ Do");
        Assert.IsTrue(place.Success, TextFiles.Content(file));
        double[] m = [.. place.Groups.Values.Skip(1).Select(static group => double.Parse(group.Value, CultureInfo.InvariantCulture))];
        (Dictionary<string, object?> image, _) = PdfTextExtractor.Images(file).Single(static item => item.Dictionary.ContainsKey("SMask"));
        byte[] mask = PdfTextExtractor.Images(file).Single(static item => !item.Dictionary.ContainsKey("SMask")).Data;
        int width = (int)(double)image["Width"]!;
        int height = (int)(double)image["Height"]!;
        Assert.AreEqual(m[0] * Dpi / 72, width, 0.01);

        // The run rendered by the raster backend on a page that starts at the corner of the picture.
        double top = m[3] + Math.Min(m[1], 0);
        DisplayList moved = TextFiles.Page(builder =>
        {
            using (builder.Transform(Matrix3x2.CreateTranslation((float)-m[2], (float)-top)))
            {
                TextFiles.Draw(builder, run, TextFiles.Red);
            }
        });
        var request = IslandRequest.ForCommandRange(moved, 0, moved.CommandCount, new RectangleF(0f, 0f, width * 72f / Dpi, height * 72f / Dpi), Dpi, IslandBackground.Transparent);
        using RasterIsland rendered = new ManagedRasterBackend().Render(request, CancellationToken.None);
        Assert.AreEqual(width, rendered.PixelSize.Width);
        Assert.AreEqual(height, rendered.PixelSize.Height);
        byte[] alpha = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                alpha[(y * width) + x] = rendered.Image.Pixels[(y * rendered.Image.Stride) + (4 * x) + 3];
            }
        }

        Assert.IsGreaterThan(1000, alpha.Count(static value => value == 255));
        Assert.IsGreaterThanOrEqualTo(0.995, Ssim(alpha, mask, width, height));
    }

    [TestMethod]
    public void Substitute_KeepsTheTextOfCharactersThatTheFontDoesNotHave()
    {
        // E is not in the font: it becomes a space whose text comes from a span, so that spaces stay spaces.
        GlyphRun run = TextFiles.Run([1, 6, 5], "AE ", face: TextFiles.Load(fsType: 2));
        byte[] file = TextFiles.Write(TextFiles.Page(run), new PdfFontOptions { Restricted = RestrictedFontHandling.Raster }, fallbacks: [TextFiles.Face]);
        PageText page = TextFiles.Extract(file);
        Assert.AreEqual("AE ", page.Text.Replace("\n", string.Empty, StringComparison.Ordinal));
        Assert.AreEqual(" ", page.Codes[^1].Text);
    }

    // The mean structural similarity over windows of 8 x 8 pixels (Wang et al. 2004) of two gray pictures.
    private static double Ssim(byte[] a, byte[] b, int width, int height)
    {
        const double C1 = 6.5025;
        const double C2 = 58.5225;
        double sum = 0;
        int windows = 0;
        for (int top = 0; top + 8 <= height; top += 4)
        {
            for (int left = 0; left + 8 <= width; left += 4)
            {
                double sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0;
                for (int i = 0; i < 64; i++)
                {
                    int at = ((top + (i / 8)) * width) + left + (i % 8);
                    double p = a[at];
                    double q = b[at];
                    sa += p;
                    sb += q;
                    saa += p * p;
                    sbb += q * q;
                    sab += p * q;
                }

                double ma = sa / 64, mb = sb / 64;
                double va = (saa / 64) - (ma * ma), vb = (sbb / 64) - (mb * mb), cov = (sab / 64) - (ma * mb);
                sum += ((2 * ma * mb) + C1) * ((2 * cov) + C2) / (((ma * ma) + (mb * mb) + C1) * (va + vb + C2));
                windows++;
            }
        }

        return sum / windows;
    }
}
