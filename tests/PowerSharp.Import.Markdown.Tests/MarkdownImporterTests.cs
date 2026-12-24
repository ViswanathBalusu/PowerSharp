// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Import.Markdown.Agent;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests;

/// <summary>Tests of the import from end to end, its report and <c>importMarkdown</c> (T40.11.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-066")]
public sealed class MarkdownImporterTests
{
    private const string Pixel = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private const string Document =
        """
        ---
        title: Plan
        footer: Draft
        paginate: true
        ---
        # Plan

        by the team

        ## Goals

        - Grow
          - by *ten* percent
        - Save

        <!-- notes: Speak slowly. -->

        ## Numbers

        | Year | Sum |
        |------|-----|
        | 2026 | 12  |

        ## Code

        Look:

        ```json
        { "a": 1 }
        ```
        """;

    [TestMethod]
    public void Import_MakesTheDeck()
    {
        MarkdownImportResult result = MarkdownImporter.Import(Document);
        using Presentation deck = result.Presentation!;

        Assert.HasCount(4, deck.Slides);
        Assert.AreEqual("Plan", deck.Properties.Core.Title);
        Assert.AreEqual("Plan|by the team|Draft|#", Texts(deck.Slides[0])); // With the footer and the slide number of the front matter.
        Assert.StartsWith("Goals|Grow\nby ten percent\nSave", Texts(deck.Slides[1]));
        Assert.AreEqual("Speak slowly.", deck.Slides[1].Notes!.Text);
        Assert.IsTrue(deck.Slides[2].Shapes.Shapes.Any(static shape => shape is Tables.Table));
        Assert.Contains("{ \"a\": 1 }", Texts(deck.Slides[3]));
        Assert.Contains("Draft", Texts(deck.Slides[1]));
        Assert.IsEmpty(result.Report.Notes);
        Assert.IsEmpty(result.Report.Errors);
        Assert.AreEqual(deck.Version, result.Report.Build.Lint!.Version);
    }

    [TestMethod]
    public void Report_HasTheLinesOfEachItem()
    {
        MarkdownImportResult result = MarkdownImporter.Import(Document);
        result.Presentation!.Dispose();

        string sources = string.Join('\n', result.Report.Sources.Select(static source => source.Item + " " + source.StartLine + "-" + source.EndLine));

        Assert.AreEqual(
            """
            /slides/0 6-8
            /slides/0/title 6-6
            /slides/0/subtitle 8-8
            /slides/1 10-16
            /slides/1/title 10-10
            /slides/1/bullets 12-14
            /slides/1/bullets/0 12-13
            /slides/1/bullets/0/items/0 13-13
            /slides/1/bullets/1 14-14
            /slides/1/notes 16-16
            /slides/2 18-22
            /slides/2/title 18-18
            /slides/2/table 20-22
            /slides/3 24-30
            /slides/3/title 24-24
            /slides/3/body 26-30
            """.ReplaceLineEndings("\n"),
            sources);
        foreach (BuiltElement element in result.Report.Build.Slides.SelectMany(static slide => slide.Slides).SelectMany(static slide => slide.Elements))
        {
            Assert.IsTrue(result.Report.Sources.Any(source => source.Item == element.Item), element.Item);
        }
    }

    [TestMethod]
    [Requirement("FR-ENH-405")]
    public void Import_Twice_GivesTheSameDeckAndReport()
    {
        (string first, byte[] firstFile) = Save();
        (string second, byte[] secondFile) = Save();

        Assert.AreEqual(first, second);
        CollectionAssert.AreEqual(firstFile, secondFile);

        static (string Report, byte[] File) Save()
        {
            MarkdownImportResult result = MarkdownImporter.Import(Document + "\n\n![dot](" + Pixel + ")\n");
            using Presentation deck = result.Presentation!;
            using var stream = new MemoryStream();
            deck.Save(stream, DocumentFormat.Pptx);
            return (result.Report.ToJson(), stream.ToArray());
        }
    }

    [TestMethod]
    [DataRow("---\ntitle: a\nlist: [1]\n---\n# A\n", 3, 1)]
    [DataRow("---\ntitle: a\ntitle: b\n---\n# A\n", 3, 1)]
    public void Import_BrokenFrontMatter_FailsWithPsa4004(string markdown, int line, int column)
    {
        MarkdownImportResult result = MarkdownImporter.Import(markdown);

        Assert.IsNull(result.Presentation);
        MarkdownParseError error = result.Report.Errors.Single();
        Assert.AreEqual(("PSA4004", line, column), (error.Code, error.Line, error.Column));
        JsonElement json = JsonElement.Parse(result.Report.ToJson()).GetProperty("errors")[0];
        Assert.AreEqual(line, json.GetProperty("line").GetInt32());
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Import_OverALimit_FailsWithPsa4004AtTheLineOfTheDocument()
    {
        var options = new MarkdownImportOptions { Limits = Enhancements.EnhancementLimits.Default with { MaxMarkdownBlockDepth = 3, MaxMarkdownInputLength = 1_000 } };

        MarkdownParseError deep = MarkdownImporter.Import("---\ntitle: a\n---\nText\n\n> > > > deep\n", options: options).Report.Errors.Single();
        MarkdownParseError nested = MarkdownImporter.Import(new string('a', 1_001), options: options).Report.Errors.Single();

        Assert.AreEqual(("PSA4004", 6, 7), (deep.Code, deep.Line, deep.Column));
        Assert.AreEqual(("PSA4004", 1, 1), (nested.Code, nested.Line, nested.Column));
        Assert.Contains("MaxMarkdownInputLength", nested.Message);
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public async Task Import_Images_ComeFromDataAndTheResolverOnly()
    {
        var asked = new List<string>();
        var resolver = new Resolver(asked);
        string markdown = "## A\n\n![dot](" + Pixel + ")\n\n## B\n\n![b](b.png)\n\n## C\n\n![c](../secret.png)\n\n## D\n\n![d](data:image/png;base64,AAAA)\n\n## E\n\n![e](text.png)\n";

        MarkdownImportResult result = await MarkdownImporter.ImportAsync(markdown, options: new MarkdownImportOptions { ResourceResolver = resolver });
        using Presentation deck = result.Presentation!;

        Assert.AreEqual("b.png,../secret.png,text.png", string.Join(',', asked));
        Assert.AreEqual("1,1,0,0,0", string.Join(',', deck.Slides.Select(static slide => slide.Shapes.Shapes.OfType<PictureFrame>().Count())));
        Assert.AreEqual("dot", deck.Slides[0].Shapes.Shapes.OfType<PictureFrame>().Single().AltText);
        Assert.AreEqual("11,15,19", string.Join(',', result.Report.Notes.Select(static note => note.Line).Order()));
    }

    [TestMethod]
    public void Import_ATemplate_IsUsedAndNotChanged()
    {
        using var template = Presentation.Create();
        template.Masters[0].Theme.Fonts.Major.Latin = new Themes.ThemeFont("Contoso Display");
        _ = template.Slides.Add(template.Masters[0].Layouts[0]);
        long version = template.Version;

        MarkdownImportResult result = MarkdownImporter.Import("---\nsize: \"4:3\"\ntemplate: ../other.pptx\n---\n# A\n", template);
        using Presentation deck = result.Presentation!;

        Assert.AreEqual("Contoso Display", deck.Masters[0].Theme.Fonts.Major.Latin.Typeface);
        Assert.HasCount(1, deck.Slides);
        Assert.AreEqual(4.0 / 3, (double)deck.SlideSize.Width.Emu / deck.SlideSize.Height.Emu, 1e-6);
        Assert.AreEqual(version, template.Version);
        Assert.HasCount(1, template.Slides);
    }

    [TestMethod]
    public void Import_TheTemplateOfTheFrontMatter_NeedsAResolver()
    {
        const string Source = "---\ntemplate: corporate\n---\n# A\n";
        using var template = Presentation.Create();

        MarkdownImportResult without = MarkdownImporter.Import(Source);
        MarkdownImportResult with = MarkdownImporter.Import(Source, options: new MarkdownImportOptions { ResolveTemplate = name => name == "corporate" ? template : null });

        Assert.IsNull(without.Presentation);
        Assert.AreEqual("/template", without.Report.Build.Errors.Single().JsonPointer);
        Assert.IsNotNull(with.Presentation);
        with.Presentation.Dispose();
    }

    [TestMethod]
    public void Import_FrontMatterValuesThatAreNotKnown_AreNotes()
    {
        MarkdownImportResult result = MarkdownImporter.Import("---\ntitle: 2026\nsize: huge\npaginate: often\nauthor: x\n---\n# A\n");
        using Presentation deck = result.Presentation!;

        Assert.AreEqual("2026", deck.Properties.Core.Title);
        Assert.HasCount(3, result.Report.Notes);
    }

    [TestMethod]
    [Requirement("FR-ENH-904")]
    [Requirement("FR-ENH-900")]
    public async Task Operation_ReturnsTheHandleOfANewDeck()
    {
        using var template = Presentation.Create();
        long version = template.Version;
        Presentation? kept = null;

        NewDeckResult result = await ImportMarkdownOperation.RunAsync("# A\n\n---\n\n## B\n\n## C\n", "deck_t", "thematicBreak", handle => handle == "deck_t" ? template : null, Keep);

        using Presentation deck = kept!;
        Assert.AreEqual("deck_new", result.Deck);
        Assert.IsNull(result.ErrorCode);
        Assert.HasCount(2, deck.Slides);
        Assert.AreEqual(2, JsonElement.Parse(result.Report!).GetProperty("slides").GetArrayLength());
        Assert.AreEqual(string.Join(' ', deck.Slides.Select(static slide => ElementRef.Of(slide))), string.Join(' ', result.Created));
        Assert.IsEmpty(template.Slides);
        Assert.AreEqual(version, template.Version);
        _ = template.Slides.Add(template.Masters[0].Layouts[0]); // The template is still open.

        string Keep(Presentation presentation)
        {
            kept = presentation;
            return "deck_new";
        }
    }

    [TestMethod]
    [Requirement("FR-ENH-900")]
    [DataRow("# A", "deck_x", null, "PSA4010", "/template")]
    [DataRow("# A", null, "heading3", "PSA3805", "/splitOn")]
    [DataRow("---\na\n---\n", null, null, "PSA4004", "/markdown")]
    [DataRow("---\ntheme: nope\n---\n# A", null, null, "PSA3806", "/markdown")]
    public async Task Operation_ReportsErrorsAndKeepsNoDeck(string markdown, string? template, string? splitOn, string code, string argument)
    {
        NewDeckResult result = await ImportMarkdownOperation.RunAsync(markdown, template, splitOn, static _ => null, static _ => throw new InvalidOperationException());

        Assert.AreEqual(code, result.ErrorCode, result.ErrorMessage);
        Assert.AreEqual(argument, result.JsonPointer);
        Assert.IsNull(result.Deck);
        if (code == "PSA4004")
        {
            Assert.StartsWith("Line 2, column 1: ", result.ErrorMessage!);
        }
    }

    [TestMethod]
    public async Task Operation_WhenTheHostCannotKeepTheDeck_DisposesIt()
    {
        Presentation? seen = null;

        _ = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => ImportMarkdownOperation.RunAsync("# A", null, null, static _ => null, Refuse));

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => _ = seen!.Images.Count);

        string Refuse(Presentation presentation)
        {
            seen = presentation;
            throw new InvalidOperationException();
        }
    }

    private static string Texts(Slide slide)
    {
        return string.Join('|', slide.Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.TextBody is not null).Select(static shape => string.Join('\n', shape.TextBody!.Paragraphs.Select(static paragraph => paragraph.Text))));
    }

    private sealed class Resolver(List<string> asked) : IResourceResolver
    {
        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            asked.Add(request.Target);
            return ValueTask.FromResult<ResourceResolution>(request.Target switch
            {
                "b.png" => new ResourceResolution.Provided(ResourceContent.FromBytes(Convert.FromBase64String(Pixel[22..]), "image/png")),
                "text.png" => new ResourceResolution.Provided(ResourceContent.FromBytes("hello"u8.ToArray(), "image/png")),
                _ => new ResourceResolution.NotFound(),
            });
        }
    }
}
