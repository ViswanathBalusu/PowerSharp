// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Html;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Resources;

/// <summary>The resource policy and the pictures of the semantic layer (S30.09).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class ResourcePolicyTests
{
    private static Presentation CreateDeck()
    {
        Presentation deck = HtmlDeck.Create(["A"], ["B"]);
        PictureFrame picture = deck.Slides[1].Shapes.Shapes.AddPicture(HtmlDeck.AddImage(deck, HtmlDeck.Png(8, 4)), HtmlDeck.Box(100, 100, 72, 36));
        picture.AltText = "A <bar>";
        picture.Name = "Bar";
        return deck;
    }

    private static HtmlExportOptions With(HtmlResourceDecisionKind kind, string? url = null, params WebResourceKind[] only)
    {
        return new HtmlExportOptions { Layout = HtmlLayout.SlideShow, ResourcePolicy = resource => only.Length == 0 || only.Contains(resource.Kind) ? new HtmlResourceDecision(kind, url) : default };
    }

    [TestMethod]
    [Requirement("FR-WEB-121")]
    [Requirement("SR-WEB-004")]
    public void APicture_IsAnImage()
    {
        using Presentation deck = CreateDeck();

        (Dictionary<string, string> files, _) = HtmlDeck.ExportFiles(deck, new HtmlExportOptions());
        string page = files["index.html"];
        Match image = ImagePattern().Match(page);

        Assert.IsTrue(image.Success, HtmlDeck.Text(page));
        Assert.Contains("alt=\"A &lt;bar&gt;\"", image.Value);
        Assert.Contains("width=\"96\"", image.Value);
        Assert.Contains("height=\"48\"", image.Value);
        Assert.Contains("decoding=\"async\"", image.Value);
        Assert.Contains("loading=\"lazy\"", image.Value);
        Assert.IsTrue(files.ContainsKey(image.Groups[1].Value));
        Assert.DoesNotContain("role=\"img\"", HtmlDeck.Text(page));
    }

    [TestMethod]
    [Requirement("FR-WEB-120")]
    [Requirement("FR-WEB-121")]
    public void PicturesOfTheFirstSlide_LoadAtOnce_AndDecorativeOnesAreLeftOut()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        ImageReference image = HtmlDeck.AddImage(deck, HtmlDeck.Png(8, 4));
        _ = deck.Slides[0].Shapes.Shapes.AddPicture(image, HtmlDeck.Box(0, 0, 72, 36));
        deck.Slides[0].Shapes.Shapes.AddPicture(image, HtmlDeck.Box(100, 0, 72, 36)).IsDecorative = true;

        string page = HtmlDeck.Export(deck, new HtmlExportOptions { SemanticLayer = HtmlSemanticLayer.Visible });
        string text = HtmlDeck.Text(page);

        Assert.HasCount(1, Regex.Matches(text, "<img "));
        Assert.DoesNotContain("loading", text);
        Assert.Contains("src=\"data:image/png;base64,", text);

        // In the hidden layer of one file the picture has a name and no second copy of its bytes.
        string hidden = HtmlDeck.Text(HtmlDeck.Export(deck));
        Assert.HasCount(1, Regex.Matches(hidden, "role=\"img\""));
        Assert.DoesNotContain("data:", hidden);
    }

    [TestMethod]
    [Requirement("FR-WEB-111")]
    public void Resources_AreAskedForOnce_WithSequentialIds()
    {
        using Presentation deck = CreateDeck();
        var asked = new List<WebResource>();

        _ = HtmlDeck.ExportFiles(deck, new HtmlExportOptions { Layout = HtmlLayout.SlideShow, ResourcePolicy = resource => { asked.Add(resource); return default; } });

        CollectionAssert.AreEquivalent(asked.Select(static resource => resource.Id).Distinct().ToArray(), asked.Select(static resource => resource.Id).ToArray());
        CollectionAssert.AreEquivalent(Enumerable.Range(1, asked.Count).ToArray(), asked.Select(static resource => resource.Id).ToArray());
        CollectionAssert.AreEquivalent(
            new[] { WebResourceKind.Stylesheet, WebResourceKind.Script, WebResourceKind.SlideSvg, WebResourceKind.SlideSvg, WebResourceKind.Picture, WebResourceKind.Font },
            asked.Select(static resource => resource.Kind).ToArray());
        Assert.AreEqual("Bar", asked.Single(static resource => resource.Kind == WebResourceKind.Picture).SemanticName);
    }

    [TestMethod]
    [Requirement("FR-WEB-110")]
    public void Default_IsWhatTheExportDoesWithoutAPolicy()
    {
        using Presentation deck = CreateDeck();

        Assert.AreEqual(HtmlDeck.Export(deck, new HtmlExportOptions { Layout = HtmlLayout.SlideShow }), HtmlDeck.Export(deck, With(HtmlResourceDecisionKind.Default)));
        CollectionAssert.AreEquivalent(
            HtmlDeck.ExportFiles(deck, new HtmlExportOptions { Layout = HtmlLayout.SlideShow }).Files.ToArray(),
            HtmlDeck.ExportFiles(deck, With(HtmlResourceDecisionKind.Default)).Files.ToArray());
    }

    [TestMethod]
    [Requirement("FR-WEB-110")]
    public void Embed_LeavesOneFile()
    {
        using Presentation deck = CreateDeck();

        (Dictionary<string, string> files, WebExportResult result) = HtmlDeck.ExportFiles(deck, With(HtmlResourceDecisionKind.Embed));

        Assert.AreEqual("index.html", string.Join(',', files.Keys));
        Assert.Contains("<script>", files["index.html"]);
        Assert.Contains("url(data:font/woff2", files["index.html"]);
        HtmlDeck.AssertAllowed(files["index.html"], result.ContentSecurityPolicy);
    }

    [TestMethod]
    [Requirement("FR-WEB-110")]
    public void Link_WritesFiles_AlsoForSlides()
    {
        using Presentation deck = CreateDeck();

        (Dictionary<string, string> files, _) = HtmlDeck.ExportFiles(deck, With(HtmlResourceDecisionKind.Link));

        Assert.IsTrue(files.ContainsKey("slides/slide-1.svg"));
        Assert.Contains("src=\"slides/slide-2.svg\"", files["index.html"]);
        Assert.DoesNotContain("<svg", files["index.html"]);
    }

    [TestMethod]
    [Requirement("FR-WEB-110")]
    public void LinkWithAUrl_WritesNoFile_AndAllowsItsOrigin()
    {
        using Presentation deck = CreateDeck();

        (Dictionary<string, string> files, WebExportResult result) = HtmlDeck.ExportFiles(deck, With(HtmlResourceDecisionKind.Link, "https://cdn.example.com:8443/x"));
        string page = HtmlDeck.Export(deck, With(HtmlResourceDecisionKind.Link, "https://cdn.example.com:8443/x"));

        Assert.AreEqual("index.html", string.Join(',', files.Keys));
        foreach (string name in new[] { "img-src", "style-src", "script-src" })
        {
            Assert.Contains("https://cdn.example.com:8443", result.ContentSecurityPolicy.Split(';').Single(part => part.Trim().StartsWith(name, StringComparison.Ordinal)));
        }

        Assert.Contains("<script src=\"https://cdn.example.com:8443/x\">", page);
        Assert.DoesNotContain("<svg", page);
    }

    [TestMethod]
    [Requirement("FR-WEB-110")]
    public void Ignore_LeavesEverythingOut_AndSaysSoOnceForAKind()
    {
        using Presentation deck = CreateDeck();

        (Dictionary<string, string> files, WebExportResult result) = HtmlDeck.ExportFiles(deck, With(HtmlResourceDecisionKind.Ignore));
        string page = files["index.html"];

        Assert.AreEqual("index.html", string.Join(',', files.Keys));
        Assert.DoesNotContain("<img", page);
        Assert.DoesNotContain("<svg", page);
        Assert.DoesNotContain("<script", page);
        Assert.DoesNotContain("stylesheet", page);
        Assert.AreEqual(4, HtmlDeck.CountOf(result, "PS3006"));
        Assert.Contains("aria-label=\"A &lt;bar&gt;\"", page);
    }

    [TestMethod]
    [Requirement("FR-WEB-110")]
    public void IgnoredFonts_AreNamed()
    {
        using Presentation deck = CreateDeck();

        string page = HtmlDeck.Export(deck, With(HtmlResourceDecisionKind.Ignore, null, WebResourceKind.Font), out WebExportResult result);

        Assert.DoesNotContain("@font-face", page);
        Assert.Contains(HtmlDeck.Family, page);
        Assert.AreEqual(1, HtmlDeck.CountOf(result, "PS3006"));
    }

    [TestMethod]
    [Requirement("FR-WEB-112")]
    public void DangerousUrls_OfThePolicyAreDropped()
    {
        using Presentation deck = CreateDeck();

        (Dictionary<string, string> files, WebExportResult result) = HtmlDeck.ExportFiles(deck, With(HtmlResourceDecisionKind.Link, "javascript:x", WebResourceKind.Picture));

        Assert.DoesNotContain("javascript:", files["index.html"]);
        Assert.AreEqual(1, HtmlDeck.CountOf(result, "PS3002"));
        Assert.IsFalse(files.Keys.Any(static file => file.StartsWith("images/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ResourceUrl_OfAnotherSite_IsInThePolicy()
    {
        using Presentation deck = CreateDeck();

        (_, WebExportResult result) = HtmlDeck.ExportFiles(deck, new HtmlExportOptions { ResourceUrl = static (resource, _) => "https://cdn.example.com/" + resource.SuggestedPath });

        Assert.Contains("img-src data: https://cdn.example.com;", result.ContentSecurityPolicy);
        Assert.Contains("font-src https://cdn.example.com;", result.ContentSecurityPolicy);
    }

    [TestMethod]
    public void TheIcon_AsksForNothing()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);

        Assert.Contains("<link href=\"data:,\" rel=\"icon\">", HtmlDeck.Export(deck));
    }

    [TestMethod]
    public void SlidePictures_HaveNoLinks()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        HtmlDeck.Shape(deck, 0, 0).TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/");

        string inline = HtmlDeck.Export(deck);
        string external = HtmlDeck.ExportFiles(deck, new HtmlExportOptions { SlideEmbedding = HtmlSlideEmbedding.External }).Files["slides/slide-1.svg"];

        Assert.DoesNotContain("<a ", string.Concat(SvgPattern().Matches(inline).Select(static match => match.Value)));
        Assert.DoesNotContain("<a ", external);
        Assert.Contains("href=\"https://example.com/\"", HtmlDeck.Text(inline));
    }

    [TestMethod]
    [Requirement("FR-WEB-034")]
    [DataRow("p{color:red}", true)]
    [DataRow("@IMPORT 'a.css';", false)]
    [DataRow("p{background:url(a.png)}", false)]
    [DataRow("p{background:\\75rl(a.png)}", false)]
    [DataRow("p{background:image-set('a' 1x)}", false)]
    [DataRow("p{width:expression(1)}", false)]
    [DataRow("p{behavior:x}", false)]
    [DataRow("</style>", false)]
    public void CssCheck_RefusesWhatCouldLoadSomething(string css, bool expected)
    {
        Assert.AreEqual(expected, CssCheck.IsSafe(css));
    }

    [GeneratedRegex("<img [^>]*src=\"(images/[0-9a-f]{12}\\.png)\"[^>]*>")]
    private static partial Regex ImagePattern();

    [GeneratedRegex("<svg .*?</svg>", RegexOptions.Singleline)]
    private static partial Regex SvgPattern();
}
