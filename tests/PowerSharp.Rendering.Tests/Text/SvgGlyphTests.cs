// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.IO.Compression;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using static PowerSharp.Testing.Fonts.ColorTestFont;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>Glyphs of the <c>SVG</c> table (T12.16.03, FR-LYT-336, FR-LYT-432). The y axis of the documents points down from the baseline.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgGlyphTests
{
    private const string Start = "<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink'>";

    [TestMethod]
    [Requirement("FR-LYT-336")]
    [DataRow(false)]
    [DataRow(true)]
    public void Element_IsDrawnInFontUnits(bool compressed)
    {
        using ColorGlyphScene scene = Draw(Start + "<g id='glyph5'><rect width='9' height='9'/></g><g id='glyph4'><rect x='100' y='-300' width='400' height='500' fill='#f00'/></g></svg>", compressed);

        Assert.AreEqual((255, 0, 0), scene.At(15, 25));
        Assert.AreEqual((255, 0, 0), scene.At(45, -15));
        Assert.AreEqual((255, 255, 255), scene.At(15, 35));
        Assert.AreEqual((255, 255, 255), scene.At(55, 25));
    }

    /// <summary>The text is green. The palette is red, green, blue and white; entry 9 does not exist.</summary>
    [TestMethod]
    [Requirement("FR-LYT-336")]
    [DataRow("fill='currentColor'", 0, 255, 0)]
    [DataRow("fill='context-fill'", 0, 255, 0)]
    [DataRow("style='fill:context-fill'", 0, 255, 0)]
    [DataRow("fill='var(--color2, #ff0)'", 0, 0, 255)]
    [DataRow("fill='var(--color9, #ff0)'", 255, 255, 0)]
    [DataRow("fill='var(--color9, var(--color0))'", 255, 0, 0)]
    [DataRow("fill='red' stroke='context-stroke' stroke-width='2000'", 255, 0, 0)]
    [DataRow("fill='url(#g)'", 0, 255, 0)]
    public void Paints_TakeTheColorsOfTheTextAndThePalette(string paint, int red, int green, int blue)
    {
        string svg = Start + "<defs><linearGradient id='g'><stop stop-color='currentColor'/></linearGradient></defs><rect id='glyph4' y='-1000' width='1000' height='1000' " + paint + "/></svg>";
        using var scene = new ColorGlyphScene(ColorGlyphScene.Blank, [("SVG ", Table(Encoding.UTF8.GetBytes(svg))), ("CPAL", Palette)], format: static run => run.Fill = Fill.Solid(ColorSpec.FromSrgb(0, 255, 0)));

        Assert.AreEqual((red, green, blue), scene.At(50, 50));
    }

    /// <summary>The root element may be the glyph; its view box is scaled to the em square, and nothing is clipped to that.</summary>
    [TestMethod]
    [Requirement("FR-LYT-336")]
    public void Root_ScalesItsViewBox()
    {
        using ColorGlyphScene scene = Draw("<svg xmlns='http://www.w3.org/2000/svg' id='glyph4' viewBox='0 0 10 10'><rect x='5' y='-4' width='10' height='4' fill='blue'/></svg>");

        Assert.AreEqual((0, 0, 255), scene.At(55, 35));
        Assert.AreEqual((0, 0, 255), scene.At(140, 5));
        Assert.AreEqual((255, 255, 255), scene.At(45, 20));
    }

    /// <summary>A document that is not SVG, or has no such element, leaves the outline of the font; scripts, text and pictures of others are not drawn.</summary>
    [TestMethod]
    [Requirement("FR-LYT-432")]
    [DataRow("<svg")]
    [DataRow(Start + "<rect id='glyph7' width='9' height='9'/></svg>")]
    [DataRow(Start + "<g id='glyph4'><script>x</script><text>a</text><image xlink:href='https://example.com/a.png' width='900' height='900'/><use xlink:href='https://example.com/a.svg#a'/></g></svg>")]
    public void DocumentWithoutContent_LeavesTheOutline(string svg)
    {
        using ColorGlyphScene scene = Draw(svg);

        Assert.IsNotNull(scene.Runs[0].FillPaint);
        Assert.AreEqual((255, 255, 255), scene.At(50, 50));
    }

    private static ColorGlyphScene Draw(string svg, bool compressed = false)
    {
        byte[] data = Encoding.UTF8.GetBytes(svg);
        if (compressed)
        {
            using var stream = new MemoryStream();
            using (var gzip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true))
            {
                gzip.Write(data);
            }

            data = stream.ToArray();
        }

        return new ColorGlyphScene(ColorGlyphScene.Blank, [("SVG ", Table(data))]);
    }

    private static byte[] Table(byte[] document)
    {
        return [.. U16(0), .. U32(10, 0), .. U16(1, 4, 5), .. U32(14, document.Length), .. document];
    }
}
