// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Export.Svg;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Visual;

/// <summary>SVG and bitmap slides and their containers (T30.04.01, T30.04.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SlideVisualTests
{
    [TestMethod]
    [Requirement("FR-WEB-053")]
    [Requirement("FR-WEB-055")]
    public void InlineSlides_ScaleWithTheirProportions_AndHaveIdsOfTheirOwn()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["A"]);

        string page = HtmlDeck.Export(deck);

        Assert.AreEqual(2, page.Split("<div class=\"ps-slide-box\" style=\"aspect-ratio:1280/720\">").Length - 1);
        string[] ids = [.. Regex.Matches(page, " id=\"([^\"]+)\"").Select(static match => match.Groups[1].Value)];
        Assert.HasCount(ids.Length, ids.Distinct().ToArray());
        Assert.IsTrue(ids.Any(static id => id.StartsWith("s2-", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void NotResponsive_IsTheSizeOfTheSlide()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);

        Assert.Contains("style=\"width:1280px;height:720px;max-width:none\"", HtmlDeck.Export(deck, new HtmlExportOptions { Responsive = false }));
    }

    [TestMethod]
    [Requirement("FR-WEB-051")]
    public void ExternalSvg_IsAFile_AndADataUrlInOneStream()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        var options = new HtmlExportOptions { SlideEmbedding = HtmlSlideEmbedding.External };

        (Dictionary<string, string> files, WebExportResult result) = HtmlDeck.ExportFiles(deck, options);
        string page = HtmlDeck.Export(deck, options);

        Assert.Contains("<img alt=\"\" height=\"720\" src=\"slides/slide-1.svg\" width=\"1280\">", files["index.html"]);
        Assert.Contains("data:font/woff2", files["slides/slide-1.svg"]);
        Assert.Contains("img-src 'self'", result.ContentSecurityPolicy);
        Assert.Contains(" src=\"data:image/svg+xml;base64,", page);
    }

    [TestMethod]
    [Requirement("FR-WEB-052")]
    public void Bitmaps_HaveASizeAndTwiceTheResolution()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        var output = new MemoryExportOutput();

        _ = deck.SaveAsHtml(output, new HtmlExportOptions { SlideImages = SlideImageFormat.Bitmap(), SlideEmbedding = HtmlSlideEmbedding.External, Rendering = HtmlDeck.Hermetic() });

        string page = System.Text.Encoding.UTF8.GetString(output.Files["index.html"].Span);
        Match image = Regex.Match(page, "<img alt=\"\" height=\"720\" src=\"([^\"]+)\" srcset=\"([^\"]+) 2x\" width=\"1280\">");
        Assert.IsTrue(image.Success);
        Assert.AreEqual((1280, 720), PngSize(output.Files[image.Groups[1].Value].Span));
        Assert.AreEqual((2560, 1440), PngSize(output.Files[image.Groups[2].Value].Span));
    }

    [TestMethod]
    [Requirement("FR-WEB-025")]
    public void WithoutTheLayer_ThePictureHasTheTextAsItsAlternative()
    {
        using Presentation deck = HtmlDeck.Create([new string('A', 1500)], ["B", "C"]);

        string page = HtmlDeck.Export(deck, new HtmlExportOptions { SlideImages = SlideImageFormat.Bitmap(), SemanticLayer = HtmlSemanticLayer.None });

        string[] texts = [.. Regex.Matches(page, " alt=\"([^\"]*)\"").Select(static match => match.Groups[1].Value)];
        Assert.AreEqual(1000, texts[0].Length);
        Assert.AreEqual("Slide 2. B C", texts[1]);
    }

    private static (int Width, int Height) PngSize(ReadOnlySpan<byte> file)
    {
        return (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(file[16..]), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(file[20..]));
    }
}

/// <summary>The links over a slide (T30.04.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-054")]
public sealed class LinkOverlayWriterTests
{
    private static string[] Overlays(string page)
    {
        return [.. Regex.Matches(page, "<a class=\"ps-link\"[^>]*>").Select(static match => match.Value)];
    }

    [TestMethod]
    public void ShapeLink_CoversItsBoxInPercent()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"]);

        // The box is 36, 36, 400, 50 points on a slide of 960 by 540.
        HtmlDeck.Shape(deck, 0, 0).ClickAction = Hyperlink.ToSlide(deck.Slides[1]);

        string page = HtmlDeck.Export(deck);
        string keyboard = HtmlDeck.Export(deck, new HtmlExportOptions { SemanticLayer = HtmlSemanticLayer.None });

        string overlay = Overlays(page).Single();
        Assert.Contains("style=\"left:3.75%;top:6.667%;width:41.667%;height:9.259%\"", overlay);
        Assert.Contains("href=\"#slide-2\"", overlay);
        Assert.Contains("tabindex=\"-1\"", overlay);
        Assert.Contains("<div class=\"ps-links\" aria-hidden=\"true\">", page);
        Assert.DoesNotContain("tabindex", Overlays(keyboard).Single());
        Assert.Contains("aria-label=\"", Overlays(keyboard).Single());
    }

    [TestMethod]
    public void NextAndPrevious_GoToTheNeighbours_AndNowhereAtTheEnds()
    {
        using Presentation deck = HtmlDeck.Create(["A", "B"], ["A", "B"]);
        foreach (int slide in new[] { 0, 1 })
        {
            HtmlDeck.Shape(deck, slide, 0).ClickAction = Hyperlink.PreviousSlide;
            HtmlDeck.Shape(deck, slide, 1).ClickAction = Hyperlink.NextSlide;
        }

        string[] targets = [.. Overlays(HtmlDeck.Export(deck)).Select(static link => Regex.Match(link, "href=\"([^\"]*)\"").Groups[1].Value)];

        Assert.AreEqual("#slide-2,#slide-1", string.Join(",", targets));
    }

    [TestMethod]
    public void ExternalLinks_OpenInANewTabOnlyWhenAsked()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        HtmlDeck.Shape(deck, 0, 0).ClickAction = Hyperlink.ToUrl("https://example.org/");

        Assert.DoesNotContain("target=", Overlays(HtmlDeck.Export(deck)).Single());
        string overlay = Overlays(HtmlDeck.Export(deck, new HtmlExportOptions { OpenExternalLinksInNewTab = true })).Single();
        Assert.Contains("target=\"_blank\"", overlay);
        Assert.Contains("noopener", overlay);
    }
}
