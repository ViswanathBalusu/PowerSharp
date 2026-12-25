// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Importing;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Operations;
using PowerSharp.Import.Html.Tests.Conversion;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Operations;

/// <summary>Tests of <c>importHtml</c> and <c>importHtmlSlides</c> (T31.28.02, FR-IMP-472, FR-IMP-476, FR-IMP-477, TR-IMP-018).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-470")]
[Requirement("FR-IMP-472")]
[Requirement("TR-IMP-018")]
public sealed class ImportHtmlOperationTests
{
    private const string Html = "<p>Sales <b>grew</b>.</p><ul><li>North</ul>";
    private const string Page = "<h1>A</h1><p>a</p><table><tr><td>b</table><h1>B</h1><p>c</p>";

    // The state is that of the saved file: a dry run fills caches of the model, such as the set of the slides of a layout.
    private static OperationTestKit Kit { get; } = OperationTestKit.For(HtmlImportOperationModule.Instance).WithSnapshot(Save);

    // A presentation with one slide that holds a text box with the paragraphs x and y.
    private static Presentation Deck()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11) });
        AutoShape box = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes.AddTextBox(new Rect2D(default, default, Length.FromPoints(400), Length.FromPoints(300)));
        box.TextBody!.SetText("x\ny");
        return presentation;
    }

    private static string Save(Presentation presentation)
    {
        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        using var package = new ZipArchive(file, ZipArchiveMode.Read);
        return string.Join('\n', package.Entries.OrderBy(static entry => entry.FullName, StringComparer.Ordinal).Select(static entry =>
        {
            using Stream content = entry.Open();
            return entry.FullName + " " + Convert.ToHexString(SHA256.HashData(content));
        }));
    }

    private static AutoShape Box(Presentation presentation)
    {
        return presentation.Slides[^1].Shapes.Shapes.OfType<AutoShape>().Last();
    }

    private static string BoxRef(Presentation presentation)
    {
        return ElementRef.Of(Box(presentation)).ToString();
    }

    private static ImportSourceJson Source(byte[] file, string type = "text/html")
    {
        return new ImportSourceJson { DataUri = "data:" + type + ";base64," + Convert.ToBase64String(file) };
    }

    // The slides without the identities that every presentation draws for itself.
    private static string Text(Presentation presentation)
    {
        return string.Join(" || ", presentation.Slides.Select(static slide => slide.Layout!.Name + ": " + string.Join(" + ", slide.Shapes.Shapes.Select(static shape =>
            shape.Name + " " + shape.GetSlideBounds(BoundsKind.Frame) + " " + string.Join('|', ((shape as AutoShape)?.TextBody?.Paragraphs ?? Enumerable.Empty<Paragraph>()).Select(static paragraph =>
                HtmlDeck.Describe(paragraph.Properties) + string.Concat(paragraph.Runs.Select(static run => run.Text + HtmlDeck.Describe(run.Properties)))))))));
    }

    [TestMethod]
    public void Paragraphs_AreThoseOfTheTypedApi()
    {
        using Presentation typed = Deck();
        _ = HtmlImporter.ImportParagraphs(Box(typed).TextBody!, Html);
        using Presentation deck = Deck();
        OperationOutcome outcome = Kit.Apply(deck, new ImportHtmlOperation { Target = BoxRef(deck), Html = Html }).Applied();
        Assert.AreEqual(Text(typed), Text(deck));
        Assert.AreEqual("x|y|Sales grew.|North", HtmlDeck.Texts(Box(deck).TextBody!.Paragraphs));
        Assert.HasCount(2, outcome.Result.Operations[0].Created);
        Assert.AreEqual("html", outcome.Result.Operations[0].Data!.Value.GetProperty("source").GetString());
    }

    [TestMethod]
    [DataRow("append", null, "x|y|n")]
    [DataRow("replace", null, "n")]
    [DataRow("at", 1, "x|n|y")]
    [DataRow("at", 2, "x|y|n")]
    public void Paragraphs_GoWhereInsertSays(string insert, int? paragraph, string expected)
    {
        using Presentation deck = Deck();
        string at = paragraph is { } index ? ", \"paragraph\": " + index : string.Empty;
        _ = Kit.ApplyJson(deck, $$"""{ "ops": [ { "op": "importHtml", "target": "{{BoxRef(deck)}}/text", "html": "<p>n", "insert": "{{insert}}"{{at}} } ] }""").Applied();
        Assert.AreEqual(expected, HtmlDeck.Texts(Box(deck).TextBody!.Paragraphs));
    }

    [TestMethod]
    public void Slides_AreThoseOfTheTypedApi()
    {
        using Presentation typed = Deck();
        _ = HtmlImporter.ImportSlides(typed, Page);
        using Presentation deck = Deck();
        OperationOutcome outcome = Kit.Apply(deck, new ImportHtmlSlidesOperation { Html = Page }).Applied();
        Assert.AreEqual(Text(typed), Text(deck));
        Assert.AreEqual(string.Join(' ', deck.Slides.Skip(1).Select(static slide => ElementRef.Of(slide))), string.Join(' ', outcome.Result.Operations[0].Created));
    }

    [TestMethod]
    public void Slides_FollowTheOptions()
    {
        using Presentation deck = Deck();
        _ = Kit.ApplyJson(deck, """{ "ops": [ { "op": "importHtmlSlides", "html": "<h2>A</h2><table><tr><td>a<td>b</table><h2>B</h2>", "position": 0, "splitAtHeading": 2, "overflow": "none", "tablesAsShapes": false, "images": "altText" } ] }""").Applied();
        Assert.HasCount(3, deck.Slides);
        Assert.AreEqual("a\tb", HtmlDeck.Texts(SlidePage.FindBody(deck.Slides[0])!.TextBody!.Paragraphs));
        string first = ElementRef.Of(deck.Slides[0]).ToString();
        OperationOutcome outcome = Kit.Apply(deck, new ImportHtmlSlidesOperation { Html = "<p>c", StartSlide = first }).Applied();
        Assert.IsEmpty(outcome.Result.Operations[0].Created);
        Assert.AreEqual("a\tb|c", HtmlDeck.Texts(SlidePage.FindBody(deck.Slides[0])!.TextBody!.Paragraphs));
    }

    [TestMethod]
    [Requirement("FR-IMP-476")]
    public void ASource_IsDecoded()
    {
        using Presentation deck = Deck();
        byte[] file = System.Text.Encoding.Latin1.GetBytes("<meta charset=windows-1252><p>caf\u00E9");
        _ = Kit.Apply(deck, new ImportHtmlOperation { Target = BoxRef(deck), Source = Source(file), Insert = HtmlInsertMode.Replace }).Applied();
        Assert.AreEqual("caf\u00E9", HtmlDeck.Texts(Box(deck).TextBody!.Paragraphs));
        _ = Kit.Apply(deck, new ImportHtmlSlidesOperation { Source = Source(file) }).Applied();
        Assert.AreEqual("caf\u00E9", HtmlDeck.Texts(SlidePage.FindBody(deck.Slides[^1])!.TextBody!.Paragraphs));
    }

    [TestMethod]
    public void ImportHtml_ChecksItsMembers()
    {
        using Presentation deck = Deck();
        string box = BoxRef(deck);
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        (ImportHtmlOperation Operation, string Code, string Place)[] wrong =
        [
            (new() { Target = slide + "/shape:999", Html = Html }, "PSA3803", "target"),
            (new() { Target = slide, Html = Html }, "PSA3804", "target"),
            (new() { Target = box, Html = Html, Insert = HtmlInsertMode.InsertAt, Paragraph = 3 }, "PSA3806", "paragraph"),
            (new() { Target = box, Html = Html, Insert = HtmlInsertMode.InsertAt }, "PSA3805", "insert"),
            (new() { Target = box, Html = Html, Paragraph = 1 }, "PSA3805", "paragraph"),
            (new() { Target = box }, "PSA3805", "html"),
            (new() { Target = box, Html = Html, Source = Source([1]) }, "PSA3805", "html"),
            (new() { Target = box, Html = Html, Images = HtmlImagePolicy.Pictures }, "PSA3805", "images"),
            (new() { Target = box, Html = Html, BaseUri = "page.html" }, "PSA3805", "baseUri"),
            (new() { Target = box, Source = Source(new byte[ImportHtmlOperations.MaxBytes + 1]) }, "PSA3110", "source"),
            (new() { Target = box, Html = new string('\u00E9', (ImportHtmlOperations.MaxBytes / 2) + 1) }, "PSA3110", "html"),
            (new() { Target = box, Source = Source("%PDF-1.7"u8.ToArray()) }, "PSA3102", "source"),
            (new() { Target = box, Source = new ImportSourceJson { Path = "page.html" } }, "PSA3101", "source/path"),
        ];
        foreach ((ImportHtmlOperation operation, string code, string place) in wrong)
        {
            _ = Kit.Apply(deck, operation).Rejected().ModelUnchanged().Error(code).At("/ops/0/" + place);
        }
    }

    [TestMethod]
    public void ImportHtmlSlides_ChecksItsMembers()
    {
        using Presentation deck = Deck();
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        string blank = ElementRef.Of(deck.Layouts.First(static layout => SlidePage.FindBody(layout) is null)).ToString();
        (ImportHtmlSlidesOperation Operation, string Code, string Place)[] wrong =
        [
            (new() { Html = Html, Layout = LayoutSelectorJson.FromRef(blank) }, "PSA3111", "layout"),
            (new() { Html = Html, Layout = LayoutSelectorJson.FromName("Nope") }, "PSA0712", "layout"),
            (new() { Html = Html, Position = 2 }, "PSA3806", "position"),
            (new() { Html = Html, Position = 1, StartSlide = slide }, "PSA3805", "position"),
            (new() { Html = Html, StartSlide = "slide:99999" }, "PSA3803", "startSlide"),
            (new() { Html = Html, SplitAtHeading = 7 }, "PSA3806", "splitAtHeading"),
            (new(), "PSA3805", "html"),
            (new() { Source = Source(new byte[ImportHtmlOperations.MaxBytes + 1]) }, "PSA3110", "source"),
            (new() { Html = string.Concat(Enumerable.Repeat("<h1>a</h1>", ImportHtmlOperations.MaxSlides + 1)) }, "PSA3110", "html"),
        ];
        foreach ((ImportHtmlSlidesOperation operation, string code, string place) in wrong)
        {
            _ = Kit.Apply(deck, operation).Rejected().ModelUnchanged().Error(code).At("/ops/0/" + place);
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-477")]
    public void TheMostSlides_AreMade()
    {
        using Presentation deck = Deck();
        _ = Kit.Apply(deck, new ImportHtmlSlidesOperation { Html = string.Concat(Enumerable.Repeat("<h1>a</h1>", ImportHtmlOperations.MaxSlides)) }).Applied();
        Assert.HasCount(ImportHtmlOperations.MaxSlides + 1, deck.Slides);
    }

    [TestMethod]
    [DataRow("importHtml", """ "target": "@", "html": 1""")]
    [DataRow("importHtml", """ "target": "@", "html": "a", "insert": "before" """)]
    [DataRow("importHtmlSlides", """ "html": "a", "overflow": "cut" """)]
    [DataRow("importHtmlSlides", """ "html": "a", "images": 1""")]
    [DataRow("importHtmlSlides", """ "html": "a", "unknown": 1""")]
    public void WrongJson_IsRefused(string name, string members)
    {
        using Presentation deck = Deck();
        _ = Kit.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"" + name + "\", " + members.Replace("@", BoxRef(deck), StringComparison.Ordinal) + " } ] }").Rejected().ModelUnchanged();
    }

    [TestMethod]
    [Requirement("FR-IMP-477")]
    public void DryRuns_AndRollbacks()
    {
        using Presentation deck = Deck();
        string box = BoxRef(deck);
        _ = Kit.DryRunEqualsRealRun(Deck, new ImportHtmlOperation { Target = box, Html = Html });
        _ = Kit.DryRunEqualsRealRun(Deck, new ImportHtmlSlidesOperation { Html = Page });
        var refused = new ImportHtmlOperation { Target = "slide:99999/shape:1", Html = Html };
        _ = Kit.RollsBack(deck, new ImportHtmlOperation { Target = box, Html = Html }, refused);
        _ = Kit.RollsBack(deck, new ImportHtmlSlidesOperation { Html = Page }, refused);
    }

    [TestMethod]
    [Requirement("FR-IMP-477")]
    public void AnUntrustedDocument_ReadsNothingAndSaysSo()
    {
        using Presentation deck = Deck();
        const string Hostile = "<script>alert(1)</script><p>a<img src=\"https://example.org/x.png\" alt=\"i\"><a href=\"javascript:x()\">b</a><img src=\"file:///etc/passwd\">";
        OperationOutcome outcome = Kit.Apply(deck, new ImportHtmlSlidesOperation { Html = Hostile, Images = HtmlImagePolicy.Pictures }).Applied();
        Slide slide = deck.Slides[^1];
        Assert.IsEmpty(slide.Shapes.Shapes.OfType<PowerSharp.Pictures.PictureFrame>());
        Assert.AreEqual("aib", HtmlDeck.Texts(SlidePage.FindBody(slide)!.TextBody!.Paragraphs));
        JsonElement report = outcome.Result.Operations[0].Data!.Value;
        Assert.Contains("PS3134", report.GetRawText());
    }

    [TestMethod]
    public void TheExamplesOfTheDocumentation_Work()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "PowerSharp.slnx")))
        {
            root = root.Parent;
        }

        string[] parts = File.ReadAllText(Path.Combine(root!.FullName, "docs", "agents", "operations", "html-import.md")).Split("```json\n");
        Assert.HasCount(4, parts);
        foreach (string part in parts.Skip(1))
        {
            using Presentation deck = Deck();
            string operation = part[..part.IndexOf("```", StringComparison.Ordinal)]
                .Replace("@text", BoxRef(deck), StringComparison.Ordinal).Replace("@slide", ElementRef.Of(deck.Slides[0]).ToString(), StringComparison.Ordinal);
            _ = Kit.ApplyJson(deck, "{ \"ops\": [ " + operation + " ] }").Applied();
        }
    }

    [TestMethod]
    public void TheModule_CanStandBesideTheCoreOperations()
    {
        OperationRegistry registry = new OperationRegistryBuilder().AddCore().Add(HtmlImportOperationModule.Instance).Build();
        Assert.IsTrue(registry.TryGetDescriptor("importHtml", out _));
        Assert.IsTrue(registry.TryGetDescriptor("importHtmlSlides", out _));
    }
}
