// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Web.Tests.Fonts;

/// <summary>The fonts of a page (T30.05.01, T30.05.02, T30.05.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PageFontTests
{
    private static string[] Rules(string page)
    {
        return [.. Regex.Matches(page, "@font-face\\{[^}]*\\}").Select(static match => match.Value)];
    }

    private static HtmlExportOptions With(HtmlFontOptions fonts)
    {
        return new HtmlExportOptions { Fonts = fonts };
    }

    [TestMethod]
    [Requirement("FR-WEB-070")]
    public void OnePage_DeclaresAFaceOnce_WithTheCharactersOfAllSlides()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"]);

        string page = HtmlDeck.Export(deck);
        string rule = Rules(page).Single();

        // T30.27.01: a style element may not stand in the body, but in a picture there.
        Assert.EndsWith("<svg aria-hidden=\"true\" display=\"none\"><style>" + rule + "\n</style></svg>\n</body>\n</html>\n", page);
        FontFace font = FontFace.Load(Woff2Codec.Decode(Convert.FromBase64String(Regex.Match(rule, "base64,([^)]*)\\)").Groups[1].Value))).Single();
        Assert.IsTrue(font.TryGetGlyph('A', out ushort a) && a != 0);
        Assert.IsTrue(font.TryGetGlyph('B', out ushort b) && b != 0);
        Assert.IsFalse(font.TryGetGlyph('C', out ushort c) && c != 0);
        Assert.Contains("font-display:block", rule);
    }

    [TestMethod]
    public void WithoutSubsetting_TheFontHasAllItsCharacters()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);

        string rule = Rules(HtmlDeck.Export(deck, With(new HtmlFontOptions { Subset = false }))).Single();

        FontFace font = FontFace.Load(Woff2Codec.Decode(Convert.FromBase64String(Regex.Match(rule, "base64,([^)]*)\\)").Groups[1].Value))).Single();
        Assert.IsTrue(font.TryGetGlyph('F', out ushort f) && f != 0);
    }

    [TestMethod]
    [Requirement("FR-WEB-071")]
    public void Files_AreWrittenOnce_InTheFormatsOfTheMode()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"]);
        (HtmlFontEmbedding Mode, string[] Extensions, string[] Formats)[] modes =
        [
            (HtmlFontEmbedding.Woff2, [".woff2"], ["woff2"]),
            (HtmlFontEmbedding.Link, [".woff2"], ["woff2"]),
            (HtmlFontEmbedding.Woff, [".woff"], ["woff"]),
            (HtmlFontEmbedding.Eot, [".eot", ".woff2"], ["embedded-opentype", "woff2"]),
            (HtmlFontEmbedding.None, [], []),
        ];
        foreach ((HtmlFontEmbedding mode, string[] extensions, string[] formats) in modes)
        {
            var output = new MemoryExportOutput();
            WebExportResult result = deck.SaveAsHtml(output, With(new HtmlFontOptions { Embedding = mode }) with { Layout = HtmlLayout.SlidePerFile, Rendering = HtmlDeck.Hermetic() });

            string[] fonts = [.. result.Files.Where(static file => file.StartsWith("fonts/", StringComparison.Ordinal))];
            CollectionAssert.AreEqual(extensions, fonts.Select(Path.GetExtension).ToArray(), mode.ToString());
            string page = System.Text.Encoding.UTF8.GetString(output.Files["slide-2.html"].Span);
            CollectionAssert.AreEqual(formats, Regex.Matches(page, "format\\(\"([^\"]*)\"\\)").Select(static match => match.Groups[1].Value).ToArray(), mode.ToString());
            foreach (string font in fonts)
            {
                Assert.Contains("url(\"" + font + "\")", page);
                Assert.IsFalse(output.Files[font].IsEmpty);
            }

            HtmlDeck.AssertAllowed(page, result.ContentSecurityPolicy);
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-072")]
    [Requirement("FR-WEB-073")]
    public void ExcludedFamilies_AreNamed_AndForbiddenOnesAreOutlines()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);

        string excluded = HtmlDeck.Export(deck, With(new HtmlFontOptions { ExcludedFamilies = ["SYNTH"] }));
        string restricted = HtmlDeck.Export(deck, new HtmlExportOptions { Rendering = HtmlDeck.Hermetic(fsType: 2) }, out WebExportResult result);

        Assert.IsEmpty(Rules(excluded));
        Assert.Contains("font-family=\"'Synth'", excluded.Replace("&quot;", "'", StringComparison.Ordinal).Replace("&#39;", "'", StringComparison.Ordinal).Replace("font-family=\"Synth", "font-family=\"'Synth'", StringComparison.Ordinal));
        Assert.IsEmpty(Rules(restricted));
        Assert.DoesNotContain("<text", restricted);
        Assert.IsTrue(result.Summary.Diagnostics.Any(static item => item.Code.ToString() == "PS2911"));
    }

    [TestMethod]
    [Requirement("FR-WEB-074")]
    public void Hook_IsAskedOnceForEachFace_AndCanRefuse()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"]);
        var asked = new List<string>();
        HtmlExportOptions Hook(bool answer)
        {
            return new HtmlExportOptions
            {
                Hooks = new HtmlHooks(Font: font =>
            {
                asked.Add(font.Family + " " + font.Style + " " + font.MediaType + " " + !font.Data.IsEmpty);
                return answer;
            })
            };
        }

        Assert.HasCount(1, Rules(HtmlDeck.Export(deck, Hook(true))));
        Assert.IsEmpty(Rules(HtmlDeck.Export(deck, Hook(false))));
        Assert.AreEqual("Synth Regular font/ttf True,Synth Regular font/ttf True", string.Join(",", asked));
    }

    [TestMethod]
    public void HookThatThrowsOrChangesTheDeck_EndsTheExport()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        var throws = new HtmlExportOptions { Hooks = new HtmlHooks(Font: static _ => throw new InvalidOperationException("secret")) };
        var changes = new HtmlExportOptions { Hooks = new HtmlHooks(Font: _ => { deck.Slides[0].Hidden = true; return true; }) };

        WebExportException thrown = Assert.ThrowsExactly<WebExportException>(() => HtmlDeck.Export(deck, throws));
        WebExportException changed = Assert.ThrowsExactly<WebExportException>(() => HtmlDeck.Export(deck, changes));

        Assert.AreEqual("PS3005", thrown.Code.ToString());
        Assert.DoesNotContain("secret", thrown.Message);
        _ = Assert.IsInstanceOfType<InvalidOperationException>(thrown.InnerException);
        Assert.AreEqual("PS3001", changed.Code.ToString());
    }
}
