// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Conversion;

/// <summary>Tests of where images come from (T31.25.05, FR-IMP-400 to FR-IMP-404).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ResourceLoaderTests
{
    private static readonly byte[] s_png = Convert.FromBase64String(HtmlDeck.Pixel[22..]);

    // The addresses that the resolver was asked for, the number of pictures and the diagnostics.
    private static (string Asked, int Pictures, string Codes) Load(string html, HtmlDeck.Resolver? resolver, string? baseUri = null, HtmlImportLimits? limits = null)
    {
        using var deck = new HtmlDeck();
        HtmlSlidesImportResult result = HtmlImporter.ImportSlides(deck.Presentation, html, new HtmlSlideImportOptions
        {
            Content = new HtmlImportOptions
            {
                Images = HtmlImagePolicy.Pictures,
                Resources = resolver,
                BaseUri = baseUri is null ? null : new Uri(baseUri),
                Limits = limits ?? HtmlImportLimits.Default,
                Diagnostics = new DiagnosticsOptions { Sink = deck.Sink },
            },
        });
        return (string.Join(' ', resolver?.Asked ?? []), result.Slides.Sum(static slide => slide.Shapes.Shapes.OfType<PictureFrame>().Count()), HtmlDeck.Codes(deck.Sink));
    }

    [TestMethod]
    [DataRow("<img src=\"https://example.org/a.png\">", null, "https://example.org/a.png")]
    [DataRow("<img src=\"a.png\">", "https://example.org/b/c", "https://example.org/b/a.png")]
    [DataRow("<img src=\"\" srcset=\", a.png 1x, b.png 2x\">", "https://example.org/", "https://example.org/a.png")]
    [DataRow("<base href=\"https://example.org/\"><img src=\"a.png\">", null, "https://example.org/a.png")]
    [DataRow("<img src=\"https://example.org/a.png\"><img src=\"https://example.org/a.png\">", null, "https://example.org/a.png", DisplayName = "one address is asked for once")]
    [Requirement("FR-IMP-400")]
    [Requirement("FR-IMP-402")]
    public void TheResolver_GetsAbsoluteAddresses(string html, string? baseUri, string expected)
    {
        (string asked, int pictures, string codes) = Load(html, new HtmlDeck.Resolver(("https://example.org/a.png", s_png), ("https://example.org/b/a.png", s_png)), baseUri);
        Assert.AreEqual(expected, asked);
        Assert.IsGreaterThan(0, pictures);
        Assert.AreEqual(string.Empty, codes);
    }

    [TestMethod]
    [DataRow("<img src=\"" + HtmlDeck.Pixel + "\">", 1)]
    [DataRow("<img src=\"DATA:,x\">", 0, DisplayName = "no image")]
    [DataRow("<img src=\"data:image/png;base64,%%%\">", 0, DisplayName = "damaged base64")]
    [DataRow("<img src=\"data:image/png\">", 0, DisplayName = "no comma")]
    [DataRow("<img src=\"a.png\">", 0)]
    [DataRow("<img src=\"https://example.org/a.png\">", 0)]
    [DataRow("<img src=\"file:///etc/passwd\">", 0)]
    [Requirement("FR-IMP-401")]
    [Requirement("FR-IMP-403")]
    public void WithoutAResolver_OnlyDataUrlsAreRead(string html, int expected)
    {
        (_, int pictures, string codes) = Load(html + "x", null);
        Assert.AreEqual(expected, pictures);
        Assert.AreEqual(expected == 0, codes.StartsWith("PS3135", StringComparison.Ordinal), codes);
    }

    [TestMethod]
    [Requirement("FR-IMP-403")]
    [Requirement("TR-IMP-016")]
    public void DataUrls_HaveALimit()
    {
        (_, int pictures, string codes) = Load("<img src=\"" + HtmlDeck.Pixel + "\">", null, limits: new HtmlImportLimits { MaxResourceBytes = s_png.Length - 1 });
        Assert.AreEqual(0, pictures);
        Assert.StartsWith("PS3135", codes);
        (_, pictures, _) = Load("<img src=\"" + HtmlDeck.Pixel + "\">", null, limits: new HtmlImportLimits { MaxResourceBytes = s_png.Length });
        Assert.AreEqual(1, pictures);
    }

    [TestMethod]
    [Requirement("FR-IMP-403")]
    [Requirement("TR-IMP-016")]
    public void LargeAndManyResources_AreRefused()
    {
        var resolver = new HtmlDeck.Resolver(("https://example.org/a.png", new byte[2000]), ("https://example.org/b.png", s_png), ("https://example.org/c.png", s_png));
        (string asked, int pictures, string codes) = Load("<base href=\"https://example.org/\"><img src=a.png><img src=b.png><img src=c.png>", resolver, limits: new HtmlImportLimits { MaxResourceBytes = 1000, MaxResourceCount = 2 });
        Assert.AreEqual("https://example.org/a.png https://example.org/b.png", asked);
        Assert.AreEqual(1, pictures);
        Assert.StartsWith("PS3135(https://example.org/a.png)", codes);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Requirement("FR-IMP-404")]
    public void ARefusal_IsReportedWithoutSecretsAndNotRepeated(bool throws)
    {
        var resolver = new HtmlDeck.Resolver { Throws = throws };
        (string asked, int pictures, string codes) = Load("<p>x<img src=\"https://user:pw@example.org/a.png?key=1#f\" srcset=\"https://example.org/b.png\">", resolver);
        Assert.AreEqual(1, resolver.Asked.Count, asked);
        Assert.AreEqual(0, pictures);
        Assert.AreEqual("PS3135(https://example.org/a.png)|PS3136()", codes);
    }

    [TestMethod]
    [Requirement("FR-IMP-403")]
    public void WhatIsNoImage_IsRefused()
    {
        (_, int pictures, string codes) = Load("<img alt=A src=\"https://example.org/a.png\">", new HtmlDeck.Resolver(("https://example.org/a.png", "<html>"u8.ToArray())));
        Assert.AreEqual(0, pictures);
        Assert.AreEqual("PS3135(https://example.org/a.png)", codes);
    }
}
