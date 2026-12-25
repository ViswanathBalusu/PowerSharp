// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.SvgConversion;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SvgConversion;

/// <summary>
/// Ten pictures of the team as shapes, compared with the pictures themselves. With POWERSHARP_SVG_OUT set, the decks and the pictures are written there,
/// for a look in PowerPoint.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-570")]
public sealed class SvgPictureTests
{
    private const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" ";

    // Name, the numbers of text boxes, other shapes and pictures, the least similarity, and the picture.
    private static readonly (string Name, int Texts, int Shapes, int Pictures, double Least, string Svg)[] s_pictures =
    [
        ("house", 0, 2, 0, 0.98, Open + """
            width="96" height="96" viewBox="0 0 24 24"><path fill="#1f5fa8" d="M12 3 2 12h3v8h5v-6h4v6h5v-8h3z"/><rect x="16" y="4.5" width="2" height="4" fill="#c0392b"/></svg>
            """),
        ("gear", 0, 6, 0, 0.98, Open + """
            width="96" height="96" viewBox="0 0 100 100"><g fill="#455a64"><g id="t"><rect x="43" y="5" width="14" height="90" rx="3"/><rect x="5" y="43" width="90" height="14" rx="3"/></g>
            <use xlink:href="#t" transform="rotate(45 50 50)"/><circle cx="50" cy="50" r="33"/></g><circle cx="50" cy="50" r="14" fill="#fff"/></svg>
            """),
        ("star", 0, 3, 0, 0.98, Open + """
            width="200" height="100"><path fill="#f9a825" stroke="#5d4037" stroke-width="2" d="M50 5 78 90 5 38H95L22 90z"/><path fill="#7b1fa2" fill-rule="evenodd" d="M150 5 178 90 105 38H195L122 90z"/></svg>
            """),
        ("chart", 10, 7, 0, 0.97, Open + """
            width="240" height="160"><g stroke="#90a4ae" stroke-width="1"><path d="M40 20V120H230" fill="none"/><path d="M40 90H230M40 60H230" stroke-dasharray="4 3"/></g>
            <g fill="#1e88e5"><rect x="55" y="80" width="24" height="40"/><rect x="95" y="55" width="24" height="65"/><rect x="135" y="68" width="24" height="52"/><rect x="175" y="40" width="24" height="80"/></g>
            <polyline points="67,70 107,48 147,60 187,32" fill="none" stroke="#e53935" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"/>
            <g font-family="Arial" font-size="11" fill="#37474f"><g text-anchor="middle"><text x="67" y="134">North</text><text x="107" y="134">South</text><text x="147" y="134">East</text><text x="187" y="134">West</text>
            <text x="135" y="14" font-size="13" font-weight="bold">Sales by region</text><text transform="translate(12 70) rotate(-90)">Units sold</text></g>
            <g text-anchor="end"><text x="36" y="124">0</text><text x="36" y="94">50</text><text x="36" y="64">100</text></g><text x="40" y="152" font-size="9">Source: own numbers, 2026</text></g></svg>
            """),
        ("sunset", 0, 3, 0, 0.97, Open + """
            width="160" height="100"><defs><linearGradient id="s" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#1a237e"/><stop offset=".6" stop-color="#ff7043"/><stop offset="1" stop-color="#ffe082"/></linearGradient>
            <radialGradient id="r"><stop offset="0" stop-color="#fffde7"/><stop offset="1" stop-color="#ffb300"/></radialGradient></defs>
            <rect width="160" height="100" fill="url(#s)"/><circle cx="80" cy="62" r="18" fill="url(#r)"/><path d="M0 80Q40 60 80 80T160 78V100H0z" fill="#263238"/></svg>
            """),
        ("overlap", 0, 1, 1, 0.98, Open + """
            width="140" height="90"><rect y="35" width="140" height="20" fill="#cfd8dc"/><g opacity=".5"><circle cx="50" cy="45" r="35" fill="#e53935"/><circle cx="90" cy="45" r="35" fill="#1e88e5"/></g></svg>
            """),
        ("faded", 1, 4, 0, 0.97, Open + """
            width="200" height="90"><rect y="30" width="200" height="20" fill="#ffe0b2"/><g opacity=".5"><rect x="10" y="10" width="40" height="50" fill="#e53935"/><rect x="50" y="10" width="40" height="50" fill="#1e88e5"/>
            <circle cx="130" cy="35" r="25" fill="#43a047" stroke="#1b5e20" stroke-width="1.5"/><text x="10" y="80" font-family="Arial" font-size="16">Half as strong</text></g></svg>
            """),
        ("badge", 1, 1, 0, 0.97, Open + """
            width="180" height="60"><rect x="2" y="2" width="176" height="56" rx="28" fill="#00695c" stroke="#80cbc4" stroke-width="3"/>
            <text x="90" y="37" text-anchor="middle" font-family="Arial" font-size="20" fill="#fff">Save <tspan font-weight="bold" fill="#ffeb3b">40%</tspan> today</text></svg>
            """),
        // Wide enough for the font of a machine without Georgia: text that the edge of the picture cuts off is no text box.
        ("note", 7, 0, 0, 0.97, Open + """
            width="240" height="150"><g font-family="Georgia" fill="#263238"><text x="10" y="28" font-size="22">Quarterly <tspan fill="#c62828" text-decoration="underline">review</tspan></text>
            <text x="10" y="50" font-size="13" font-style="italic"><tspan>Numbers, plans, people</tspan><tspan x="10" dy="17">and what comes next</tspan></text>
            <text x="10" y="92" font-size="14" letter-spacing="2">WIDE TITLE</text><text x="10" y="114" font-size="16">E = mc<tspan dy="-6" font-size="10">2</tspan><tspan dy="6"> and H</tspan><tspan baseline-shift="sub" font-size="10">2</tspan>O</text>
            <text x="210" y="140" font-size="11" text-anchor="end" text-decoration="line-through">page 3</text><text x="10" y="140" font-size="11" xml:space="preserve">left   over</text></g></svg>
            """),
        ("clipped", 0, 1, 1, 0.97, Open + """
            width="100" height="100"><clipPath id="c"><circle cx="50" cy="50" r="40"/></clipPath><g clip-path="url(#c)"><rect width="100" height="100" fill="#ffb74d"/>
            <path d="M0 100 100 0V30L30 100zM0 55 55 0H25L0 25z" fill="#5d4037"/></g><circle cx="50" cy="50" r="40" fill="none" stroke="#3e2723" stroke-width="4"/></svg>
            """),
    ];

    public static IEnumerable<object[]> Names => s_pictures.Select(static each => new object[] { each.Name });

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void ToShapes_LooksLikeThePicture(string name)
    {
        (_, int texts, int shapes, int pictures, double least, string source) = s_pictures.Single(each => each.Name == name);
        var image = SvgImage.FromText(source);
        using var deck = new CompressionDeck();
        long slideWidth = deck.Presentation.SlideSize.Width.Emu;
        long slideHeight = deck.Presentation.SlideSize.Height.Emu;

        // The picture as large as the slide allows, in the upper left corner.
        string[] size = source.Split('"').Where((_, i) => i is 5 or 7).ToArray();
        double width = double.Parse(size[0], CultureInfo.InvariantCulture);
        double height = double.Parse(size[1], CultureInfo.InvariantCulture);
        double emu = Math.Floor(Math.Min(slideWidth / width, slideHeight / height));
        var bounds = new Rect2D(new Length(0), new Length(0), new Length((long)(width * emu)), new Length((long)(height * emu)));
        GroupShape group = PowerSharp.Rendering.SvgConversion.SvgConversion.ToShapes(image, deck.Slide.Shapes.Shapes, bounds);

        int pixelWidth = (int)(slideWidth / CompressionDeck.Px);
        int pixelHeight = (int)(slideHeight / CompressionDeck.Px);
        int across = (int)(bounds.Width.Emu / CompressionDeck.Px);
        int down = (int)(bounds.Height.Emu / CompressionDeck.Px);
        using RasterImage expected = SvgFallbackRenderer.Draw(image.Data, across, down, null, default);
        using RenderedImage actual = deck.Slide.RenderToImage(new RasterOptions { Width = pixelWidth, Height = pixelHeight, Backend = RasterBackendKind.Managed });
        if (Environment.GetEnvironmentVariable("POWERSHARP_SVG_OUT") is { Length: > 0 } folder)
        {
            deck.Presentation.Save(Path.Combine(folder, name + ".pptx"));
            using FileStream wanted = File.Create(Path.Combine(folder, name + ".svg.png"));
            expected.Encode(wanted, new PngEncoderOptions());
            using FileStream ours = File.Create(Path.Combine(folder, name + ".ours.png"));
            actual.Pixels.Encode(ours, new PngEncoderOptions());
        }

        double similarity = SvgCase.Similarity(expected, actual.Pixels, across, down);
        Shape[] leaves = [.. SvgCase.Walk(group)];
        int foundTexts = leaves.Count(static shape => shape is AutoShape { IsTextBox: true });
        int foundPictures = leaves.Count(static shape => shape is PictureFrame);
        TestContext.WriteLine(FormattableString.Invariant($"{name}: {similarity:F4}, {foundTexts} text boxes, {leaves.Length - foundTexts - foundPictures} shapes, {foundPictures} pictures."));
        Assert.AreEqual((texts, shapes, pictures), (foundTexts, leaves.Length - foundTexts - foundPictures, foundPictures));
        Assert.IsGreaterThanOrEqualTo(least, similarity);
    }
}
