// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Pictures;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Markdown;

/// <summary>Pictures and the callback that gives their links (T30.20.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-249")]
[Requirement("FR-WEB-250")]
[Requirement("SR-WEB-023")]
public sealed class MarkdownImageWriterTests
{
    private const string Script = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\" onload=\"alert(1)\"><script>alert(2)</script><rect width=\"96\" height=\"48\" fill=\"#C00000\"/></svg>";

    private static Presentation Deck(byte[] file, string? alt = "Alt", int count = 1)
    {
        Presentation deck = HtmlDeck.Create([[]]);
        for (int i = 0; i < count; i++)
        {
            deck.Slides[0].Shapes.Shapes.AddPicture(HtmlDeck.AddImage(deck, file), HtmlDeck.Box(10, 10 + (100 * i), 72, 36)).AltText = alt;
        }

        return deck;
    }

    private static MarkdownExportOptions Options(MarkdownImageSaving? saving = null)
    {
        return new MarkdownExportOptions { ImageSaving = saving, Rendering = HtmlDeck.Hermetic() };
    }

    private static string Save(Presentation deck, MarkdownExportOptions options, out MemoryExportOutput output, out MarkdownExportResult result)
    {
        output = new MemoryExportOutput();
        result = deck.SaveAsMarkdown(output, options);
        return Encoding.UTF8.GetString(output.Files[options.FileName].Span);
    }

    private static string NameOf(byte[] file, string extension)
    {
        return Convert.ToHexStringLower(SHA256.HashData(file))[..12] + extension;
    }

    [TestMethod]
    public void APicture_IsSavedOnce_UnderTheHashOfItsContent()
    {
        byte[] png = HtmlDeck.Png(4, 2);
        using Presentation deck = Deck(png, count: 2);

        string markdown = Save(deck, Options(), out MemoryExportOutput output, out MarkdownExportResult result);

        string path = "images/" + NameOf(png, ".png");
        CollectionAssert.AreEqual(new[] { "presentation.md", path }, result.Files.ToArray());
        CollectionAssert.AreEqual(png, output.Files[path].ToArray());
        Assert.AreEqual((long)output.Files["presentation.md"].Length + png.Length, result.Summary.BytesWritten);
        string image = "<img src=\"" + path + "\" alt=\"Alt\" width=\"96\" height=\"48\">";
        Assert.AreEqual("# Presentation\n\n## Slide 1\n\n" + image + "\n\n" + image + "\n", markdown);
    }

    [TestMethod]
    public void TheFolder_IsRelativeToTheMarkdownFile_AndTheLinkHasTheBaseUrl()
    {
        byte[] png = HtmlDeck.Png(4, 2);
        using Presentation deck = Deck(png);

        string markdown = Save(
            deck, Options() with { FileName = "docs/deck.md", ImagesFolder = "my pictures/\u00FC", BaseUrl = "https://example.org/a/", Flavor = MarkdownFlavor.Trello }, out _, out MarkdownExportResult result);

        string name = NameOf(png, ".png");
        CollectionAssert.AreEqual(new[] { "docs/deck.md", "docs/my pictures/\u00FC/" + name }, result.Files.ToArray());
        Assert.Contains("![Alt](https://example.org/a/my%20pictures/%C3%BC/" + name + ")", markdown);
    }

    [TestMethod]
    public void TheCallback_GetsEachPicture_AndItsLinkIsUsed()
    {
        byte[] png = HtmlDeck.Png(4, 2);
        using Presentation deck = Deck(png, alt: null, count: 2);
        deck.Slides[0].Shapes.Shapes[0].Name = "Photo\none";
        deck.Slides[0].Shapes.Shapes[1].AltText = "B";
        var seen = new List<MarkdownImageContext>();

        string markdown = Save(
            deck,
            Options(image =>
            {
                seen.Add(image);
                return seen.Count == 1 ? "https://example.org/1.png" : null;
            }),
            out _,
            out MarkdownExportResult result);

        Assert.HasCount(2, seen);
        Assert.AreEqual("image/png", seen[0].MediaType);
        Assert.IsFalse(seen[0].IsSvg);
        CollectionAssert.AreEqual(png, seen[0].Data.ToArray());
        Assert.AreEqual("images/" + NameOf(png, ".png"), seen[0].SuggestedPath);
        Assert.AreEqual("Photo one", seen[0].AltText);
        Assert.AreEqual("B", seen[1].AltText);
        Assert.AreNotEqual(seen[0].Source.ToString(), seen[1].Source.ToString());
        Assert.Contains("<img src=\"https://example.org/1.png\" alt=\"Photo one\"", markdown);
        Assert.HasCount(2, result.Files);
        Assert.Contains("<img src=\"" + seen[1].SuggestedPath + "\" alt=\"B\"", markdown);
    }

    [TestMethod]
    [DataRow("javascript:alert(1)")]
    [DataRow("data:text/html,x")]
    [DataRow("")]
    public void ALinkOfTheCallback_WithAForbiddenScheme_LeavesTheAlternateText(string link)
    {
        using Presentation deck = Deck(HtmlDeck.Png(4, 2), alt: "# [Alt]");

        string markdown = Save(deck, Options(_ => link), out _, out MarkdownExportResult result);

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\n\\# \\[Alt\\]\n", markdown);
        Assert.HasCount(1, result.Files);
        Assert.HasCount(link.Length == 0 ? 0 : 1, result.Summary.Diagnostics.Where(static item => item.Code.ToString() == "PS3002"));
        StringAssert.Contains(deck.ToMarkdown(Options(_ => "data:image/png;base64,AAAA")), "src=\"data:image/png;base64,AAAA\"");
    }

    [TestMethod]
    public void AnSvgPicture_IsDrawnAgain_AndNeverCopied()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        SvgImagePair pair = deck.Images.AddSvg(SvgImage.FromText(Script), new AddSvgOptions(Policy: SvgFallbackPolicy.Placeholder));
        PictureFrame frame = deck.Slides[0].Shapes.Shapes.AddPicture(pair.Fallback.Reference, HtmlDeck.Box(10, 10, 72, 36));
        frame.Fill = frame.Fill with { Blip = deck.Images.CreateBlip(pair.Svg) };
        MarkdownImageContext? seen = null;

        string markdown = Save(
            deck,
            Options(image =>
            {
                seen = image;
                return null;
            }),
            out MemoryExportOutput output,
            out MarkdownExportResult result);

        Assert.IsNotNull(seen);
        Assert.IsTrue(seen.IsSvg);
        Assert.AreEqual("image/svg+xml", seen.MediaType);
        Assert.EndsWith(".svg", result.Files[1]);
        string svg = Encoding.UTF8.GetString(output.Files[result.Files[1]].Span);
        Assert.Contains("<svg", svg);
        Assert.DoesNotContain("alert", svg);
        Assert.Contains("src=\"" + result.Files[1] + "\"", markdown);
    }

    [TestMethod]
    public void APictureThatBrowsersDoNotShow_IsSavedAsPng()
    {
        using Presentation tiff = Deck(Tiff());

        _ = Save(tiff, Options(), out MemoryExportOutput output, out MarkdownExportResult result);

        Assert.EndsWith(".png", result.Files[1]);
        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, output.Files[result.Files[1]][..4].ToArray());
    }

    [TestMethod]
    [DataRow(MarkdownFlavor.Default)]
    [DataRow(MarkdownFlavor.Gruber)]
    [DataRow(MarkdownFlavor.Trello)]
    [DataRow(MarkdownFlavor.Kramdown)]
    public void TheAlternateTextAndTheTitle_CannotLeaveThePicture(MarkdownFlavor flavor)
    {
        using Presentation deck = Deck(HtmlDeck.Png(4, 2), alt: "a](x) \" onerror=\"alert(1)\r\n\r\n# <script> `[x](y onerror=alert(1) )");
        deck.Slides[0].Shapes.Shapes[0].AltTextTitle = "t\") [y](javascript:z) <b>";

        string markdown = deck.ToMarkdown(Options(static _ => "a.png") with { Flavor = flavor });
        string image = markdown.Split('\n')[4];

        Assert.HasCount(6, markdown.Split('\n'));
        Assert.DoesNotContain("](x)", image.Replace("\\]", "\\", StringComparison.Ordinal));
        if (image.StartsWith("<img", StringComparison.Ordinal))
        {
            // Nothing between the quotes can end the tag, and nothing in it is Markdown for a reader that looks for that first.
            Assert.HasCount(11, image.Split('"'));
            Assert.AreEqual(1, image.Count(static c => c == '<'));
            Assert.AreEqual(-1, image.IndexOfAny(['[', ']', '`', '(']));
        }
        else
        {
            Assert.StartsWith("![a\\](x) \" onerror=", image);
            Assert.Contains(flavor == MarkdownFlavor.Trello ? "](a.png \"t\\\") [y](javascript:z) <b>\")" : "](a.png \"t&quot;&#41; &#91;y&#93;&#40;javascript:z&#41; &lt;b&gt;\")", image);
        }
    }

    [TestMethod]
    public void WithoutAFileOrACallback_OnlyTheAlternateTextIsWritten()
    {
        using Presentation deck = Deck(HtmlDeck.Png(4, 2));

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\nAlt\n", deck.ToMarkdown(Options()));
    }

    // One black pixel: a header, the tags of the size and where the pixel is.
    private static byte[] Tiff()
    {
        ushort[][] tags = [[256, 3, 1], [257, 3, 1], [258, 3, 8], [259, 3, 1], [262, 3, 1], [273, 4, 122], [277, 3, 1], [278, 3, 1], [279, 4, 1]];
        var file = new List<byte> { 0x49, 0x49, 42, 0, 8, 0, 0, 0, (byte)tags.Length, 0 };
        foreach (ushort[] tag in tags)
        {
            file.AddRange([(byte)tag[0], (byte)(tag[0] >> 8), (byte)tag[1], 0, 1, 0, 0, 0, (byte)tag[2], 0, 0, 0]);
        }

        file.AddRange([0, 0, 0, 0, 0]);
        return [.. file];
    }
}
