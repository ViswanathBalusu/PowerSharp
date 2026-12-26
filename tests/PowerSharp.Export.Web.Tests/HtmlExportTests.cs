// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Export.Web.Tests;

/// <summary>The entry points and options of the static HTML export (T30.02.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class HtmlExportTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Requirement("FR-WEB-001")]
    public void ToOneStream_IsOnePageThatNeedsNothingElse()
    {
        using Presentation deck = HtmlDeck.Create(["A B"], ["C D"]);
        deck.Properties.Core.Title = "Q & A <1>";

        string page = HtmlDeck.Export(deck, null, out WebExportResult result);

        Assert.StartsWith("<!DOCTYPE html>\n<html lang=\"", page);
        Assert.Contains("<title>Q &amp; A &lt;1&gt;</title>", page);
        Assert.IsEmpty(result.Files);
        Assert.AreEqual(2, result.Summary.PageCount);
        Assert.AreEqual((long)Encoding.UTF8.GetByteCount(page), result.Summary.BytesWritten);
        Assert.DoesNotContain("stylesheet", page);
        Assert.DoesNotContain("src=\"", page);
        HtmlDeck.AssertAllowed(page, result.ContentSecurityPolicy);
        Assert.AreEqual(page, HtmlDeck.Export(deck));
    }

    [TestMethod]
    public void AnyDegreeOfParallelism_WritesTheSamePage()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"], ["C"], ["D"], ["F"], ["A B"]);

        Assert.AreEqual(HtmlDeck.Export(deck), HtmlDeck.Export(deck, new HtmlExportOptions { Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 4 } }));
    }

    [TestMethod]
    public void DeckText_NeverBecomesMarkup()
    {
        const string Attack = "</style></svg><script>alert(1)</script>\"' onload=x";
        using Presentation deck = HtmlDeck.Create([Attack]);
        deck.Properties.Core.Title = Attack;
        deck.Properties.Core.Subject = Attack;
        Shape shape = HtmlDeck.Shape(deck, 0, 0);
        shape.AltText = Attack;
        shape.Name = Attack;

        foreach (HtmlSemanticLayer layer in Enum.GetValues<HtmlSemanticLayer>())
        {
            string page = HtmlDeck.Export(deck, new HtmlExportOptions { SemanticLayer = layer });

            Assert.DoesNotContain("<script", page);
            Assert.DoesNotContain("\" onload", page);
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-054")]
    public void ProgramsMacrosAndScripts_AreNotLinked()
    {
        using Presentation deck = HtmlDeck.Create(["A", "B", "C"]);
        HtmlDeck.Shape(deck, 0, 0).ClickAction = Hyperlink.RunProgram("C:\\evil.exe");
        HtmlDeck.Shape(deck, 0, 1).ClickAction = Hyperlink.RunMacro("Evil");
        HtmlDeck.Shape(deck, 0, 2).ClickAction = Hyperlink.ToUrl("javascript:evil()", allowUnsafeScheme: true);

        string page = HtmlDeck.Export(deck);

        Assert.DoesNotContain("vil", page);
        Assert.AreEqual(2, page.Split("<a ").Length - 1, "the skip link and the link of the list");
    }

    [TestMethod]
    public void NoPage_FailsWithPs3021_AndWritesNothing()
    {
        using var deck = Presentation.Create();
        using var output = new MemoryStream();

        WebExportException error = Assert.ThrowsExactly<WebExportException>(() => deck.SaveAsHtml(output));

        Assert.AreEqual("PS3021", error.Code.ToString());
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    public void HiddenSlides_AreLeftOutUnlessAskedFor()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"], ["C"]);
        deck.Slides[1].Hidden = true;

        string without = HtmlDeck.Export(deck);
        string with = HtmlDeck.Export(deck, new HtmlExportOptions { Pages = ExportPageSelection.All with { IncludeHidden = true } });

        Assert.DoesNotContain("id=\"slide-2\"", without);
        Assert.Contains("id=\"slide-3\"", without);
        Assert.Contains("id=\"slide-2\"", with);
    }

    [TestMethod]
    public void OptionsThatCannotWork_AreRefused()
    {
        HtmlExportOptions valid = new();
        valid.Validate();
        (HtmlExportOptions Options, string Name)[] refused =
        [
            (valid with { Layout = (HtmlLayout)9 }, "Layout"),
            (valid with { Language = "not a tag" }, "Language"),
            (valid with { SlideImages = SlideImageFormat.Bitmap(1f, RasterFormat.Bmp) }, "SlideImages"),
            (valid with { Images = new HtmlImageOptions(JpegQuality: 0) }, "Images"),
            (valid with { Fonts = new HtmlFontOptions { ExcludedFamilies = [" "] } }, "Fonts"),
            (valid with { Media = new HtmlMediaOptions { MaxEmbeddedBytes = -1 } }, "Media"),
            (valid with { Media = new HtmlMediaOptions { BaseUri = "javascript:x" } }, "Media"),
            (valid with { Media = new HtmlMediaOptions { BaseUri = "https://example.com/?a" } }, "Media"),
            (valid with { Notes = null! }, "Notes"),
        ];
        foreach ((HtmlExportOptions options, string name) in refused)
        {
            Assert.AreEqual(name, Assert.ThrowsExactly<ArgumentException>(options.Validate).ParamName);
        }

        using Presentation deck = HtmlDeck.Create(["A"]);
        _ = Assert.ThrowsExactly<ArgumentException>(() => HtmlDeck.Export(deck, valid with { Layout = HtmlLayout.SlidePerFile }));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-LYT-401")]
    public void SaveAsHtml_DeckLoadedWithAMemoryFont_IsThePageOfThatFont()
    {
        using Presentation created = HtmlDeck.Create(["ABBA"]);
        using var stream = new MemoryStream();
        created.Save(stream, DocumentFormat.Pptx);
        using var plain = Presentation.Load(stream.ToArray());
        using var loaded = Presentation.Load(stream.ToArray(), new LoadOptions { Fonts = HtmlDeck.Hermetic().Fonts });

        string expected = Export(plain, new HtmlExportOptions { Rendering = HtmlDeck.Hermetic() });

        Assert.AreEqual(expected, Export(loaded, new HtmlExportOptions()));
        Assert.AreNotEqual(expected, Export(plain, new HtmlExportOptions()));

        static string Export(Presentation presentation, HtmlExportOptions options)
        {
            using var page = new MemoryStream();
            _ = presentation.SaveAsHtml(page, options);
            return Encoding.UTF8.GetString(page.ToArray());
        }
    }

    [TestMethod]
    public void ToHtml_IsTheSectionOfOneSlide_EvenOfAHiddenOne()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"]);
        deck.Slides[1].Hidden = true;

        string markup = HtmlDeck.Markup(deck.Slides[1].ToHtml(new HtmlExportOptions { Rendering = HtmlDeck.Hermetic() }));

        Assert.StartsWith("[style]\n<section id=\"slide-2\"", markup);
        Assert.EndsWith("</section>\n[fonts]\n", markup);
        Assert.DoesNotContain("<html", markup);
        Assert.DoesNotContain("slide-1", markup);
    }

    [TestMethod]
    public void Css_IsAppended_AndLeftOutWithPs3003WhenItCouldLoadSomething()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);

        string safe = HtmlDeck.Export(deck, new HtmlExportOptions { Css = "h1{color:red}" }, out WebExportResult first);
        Assert.Contains("h1{color:red}\n</style>", safe);
        Assert.IsFalse(first.Summary.Diagnostics.Any(static item => item.Code.ToString() == "PS3003"));
        foreach (string css in new[] { "@IMPORT 'x';", "a{background:URL(x)}", "</style><script>", "a{background:u\\72l(x)}" })
        {
            string page = HtmlDeck.Export(deck, new HtmlExportOptions { Css = css }, out WebExportResult result);

            Assert.DoesNotContain(css, page);
            Assert.IsTrue(result.Summary.Diagnostics.Any(static item => item.Code.ToString() == "PS3003"));
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-029")]
    public void Exporter_WritesTheSamePage()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        var options = new HtmlExportOptions { Rendering = HtmlDeck.Hermetic() };
        var exporter = new HtmlPageExporter(options);
        using var output = new MemoryStream();

        exporter.Export(deck, output);

        Assert.AreEqual("html", exporter.Format);
        Assert.AreEqual(HtmlDeck.Export(deck, options), Encoding.UTF8.GetString(output.ToArray()));
    }

    [TestMethod]
    [Timeout(300_000)]
    public void EveryCorpusDeck_IsAPageWithAllItsSlides()
    {
        CorpusFile[] files = [.. Corpus.Default.Files.Where(static f => f.Format == "pptx" && f.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        int exported = 0;
        foreach (CorpusFile file in files)
        {
            Presentation deck;
            try
            {
                deck = Presentation.Load(file.CachePath);
            }
            catch (PowerSharpException)
            {
                continue;
            }

            using (deck)
            {
                int visible = deck.Slides.Count(static slide => !slide.Hidden);
                if (visible == 0)
                {
                    continue;
                }

                using var output = new MemoryStream();
                WebExportResult result = deck.SaveAsHtml(output);
                string page = Encoding.UTF8.GetString(output.ToArray());
                Assert.AreEqual(visible, page.Split(" class=\"ps-slide\"").Length - 1, file.Id);
                Assert.DoesNotContain("<script", page, file.Id);
                HtmlDeck.AssertAllowed(HtmlDeck.Markup(page), result.ContentSecurityPolicy);
                exported++;
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"{exported} of {files.Length} decks exported."));
        Assert.IsGreaterThan(0, exported);
    }

    [TestMethod]
    [Requirement("FR-WEB-012")]
    public void Cancelling_EndsTheExport_AndWritesNoPage()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"], ["C"]);
        using var before = new CancellationTokenSource();
        before.Cancel();
        using var stream = new MemoryStream();
        _ = Assert.Throws<OperationCanceledException>(() => deck.SaveAsHtml(stream, new HtmlExportOptions { Rendering = HtmlDeck.Hermetic() }, before.Token));

        // Between two slides: the slide that is done is reported, and then the export stops.
        using var between = new CancellationTokenSource();
        var done = new List<int>();
        var options = new HtmlExportOptions
        {
            Rendering = HtmlDeck.Hermetic(),
            Hooks = new HtmlHooks(SlideEnd: (context, _) =>
            {
                done.Add(context.SlideIndex);
                between.Cancel();
            }),
        };

        _ = Assert.Throws<OperationCanceledException>(() => deck.SaveAsHtml(stream, options, between.Token));
        var files = new MemoryExportOutput();
        using var single = new CancellationTokenSource();
        var perFile = new HtmlExportOptions { Layout = HtmlLayout.SlidePerFile, Rendering = HtmlDeck.Hermetic(), Hooks = new HtmlHooks(SlideStart: (_, _) => single.Cancel()) };
        _ = Assert.Throws<OperationCanceledException>(() => deck.SaveAsHtml(files, perFile, single.Token));

        Assert.AreEqual(0, stream.Length);
        Assert.AreEqual("0", string.Join(',', done));
        Assert.IsFalse(files.Files.ContainsKey("slide-1.html"));
        Assert.IsFalse(files.Files.ContainsKey("slide-2.html"));
    }
}
