// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Imaging;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Web.Tests.Xaml;

/// <summary>T30.24.02: the text, fonts and images of the XAML export.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-282")]
[Requirement("FR-WEB-283")]
public sealed partial class XamlResourceWriterTests
{
    [TestMethod]
    public void Text_IsGlyphsOfAPlainSubset()
    {
        using Presentation deck = HtmlDeck.Create(["ABAB"], ["AB"], ["CD"]);

        Dictionary<string, byte[]> files = XamlPageWriterTests.Export(deck, XamlPageWriterTests.Options, out WebExportResult result);

        // All pages share the font, which has the glyphs of all of them.
        string font = files.Keys.Single(static name => name.StartsWith("fonts/", StringComparison.Ordinal));
        Assert.MatchesRegex(FontPattern(), font);
        FontFace face = FontFace.Load(files[font], new FontLoadOptions()).Single();
        Assert.IsGreaterThan(4, face.GlyphCount);
        Assert.AreEqual("slide-1.xaml slide-2.xaml slide-3.xaml " + font, string.Join(' ', result.Files));
        for (int i = 1; i <= 3; i++)
        {
            XElement glyphs = Page(files, $"slide-{i}.xaml").Descendants().Single(static element => element.Name.LocalName == "Glyphs");
            Assert.AreEqual(font, glyphs.Attribute("FontUri")!.Value);
            Assert.AreEqual(i switch { 1 => "ABAB", 2 => "AB", _ => "CD" }, glyphs.Attribute("UnicodeString")!.Value);
            Assert.IsNotNull(glyphs.Attribute("Indices"));
        }
    }

    [TestMethod]
    [DataRow(0x0000, true)]
    [DataRow(0x0008, true)]
    [DataRow(0x0002, false)]
    [DataRow(0x0004, false)]
    [DataRow(0x0200, false)]
    public void AFontWhoseLicenseAllowsNoPlainFile_IsDrawn(int fsType, bool isFile)
    {
        using Presentation deck = HtmlDeck.Create(["AB"]);

        Dictionary<string, byte[]> files = XamlPageWriterTests.Export(deck, XamlPageWriterTests.Options with { Rendering = HtmlDeck.Hermetic(fsType) }, out _);

        XDocument page = Page(files, "slide-1.xaml");
        Assert.AreEqual(isFile, files.Keys.Any(static name => name.StartsWith("fonts/", StringComparison.Ordinal)));
        Assert.AreEqual(isFile, page.Descendants().Any(static element => element.Name.LocalName == "Glyphs"));
        Assert.AreEqual(isFile ? 1 : 2, Math.Min(2, page.Descendants().Count(static element => element.Name.LocalName == "Path")));
    }

    [TestMethod]
    public void Outlines_NeedNoFont()
    {
        using Presentation deck = HtmlDeck.Create(["AB"]);

        Dictionary<string, byte[]> files = XamlPageWriterTests.Export(deck, XamlPageWriterTests.Options with { Text = XamlTextMode.Outlines }, out _);

        XDocument page = Page(files, "slide-1.xaml");
        Assert.HasCount(1, files);
        Assert.IsFalse(page.Descendants().Any(static element => element.Name.LocalName == "Glyphs"));
        Assert.IsGreaterThan(1, page.Descendants().Count(static element => element.Name.LocalName == "Path"));
    }

    [TestMethod]
    [DataRow("slide-{0}.xaml", "")]
    [DataRow("a/b/{0}.xaml", "../../")]
    public void Images_AreFilesBesideThePages(string pattern, string root)
    {
        using Presentation deck = HtmlDeck.Create([[], []]);
        PowerSharp.Pictures.ImageReference image = HtmlDeck.AddImage(deck, HtmlDeck.Png(40, 20));
        foreach (Slide slide in deck.Slides)
        {
            _ = slide.Shapes.Shapes.AddPicture(image, HtmlDeck.Box(10, 10, 72, 36));
        }

        Dictionary<string, byte[]> files = XamlPageWriterTests.Export(deck, XamlPageWriterTests.Options with { FileNamePattern = pattern }, out _);

        string name = files.Keys.Single(static file => file.StartsWith("images/", StringComparison.Ordinal));
        Assert.MatchesRegex(ImagePattern(), name);
        using var decoded = RasterImage.Decode(files[name]);
        Assert.AreEqual((40, 20), (decoded.Width, decoded.Height));
        Assert.HasCount(3, files);
        foreach (string file in files.Keys.Where(static file => file.EndsWith(".xaml", StringComparison.Ordinal)))
        {
            XElement brush = Page(files, file).Descendants().Single(static element => element.Name.LocalName == "ImageBrush");
            Assert.AreEqual(root + name, brush.Attribute("ImageSource")!.Value);
            Assert.AreEqual("0,0,40,20", brush.Attribute("Viewbox")!.Value);
            Assert.AreEqual("Absolute", brush.Attribute("ViewboxUnits")!.Value);
        }
    }

    private static XDocument Page(Dictionary<string, byte[]> files, string name)
    {
        return XamlPageWriterTests.Check(Encoding.UTF8.GetString(files[name]));
    }

    [GeneratedRegex("^fonts/[0-9A-Fa-f]{8}(-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}\\.ttf$")]
    private static partial Regex FontPattern();

    [GeneratedRegex("^images/[0-9A-Za-z]+\\.png$")]
    private static partial Regex ImagePattern();
}
