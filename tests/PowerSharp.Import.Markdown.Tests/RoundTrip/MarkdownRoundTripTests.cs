// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Export.Web;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.RoundTrip;

/// <summary>Decks built from Markdown, exported in the profile <c>PowerSharpRoundTrip</c> and imported again (T40.11.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-065")]
public sealed class MarkdownRoundTripTests
{
    private const string Pixel = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private static readonly MarkdownExportOptions s_roundTrip = new() { Profile = MarkdownProfile.PowerSharpRoundTrip };

    public static IEnumerable<object[]> Documents =>
    [
        ["a plan",
            """
            ---
            title: "Plan: \"2026\""
            size: 4:3
            footer: Draft
            paginate: true
            ---
            # Plan

            by the team

            ## Goals

            - Grow
              - by *ten* percent, **not** by ***twenty***
                - in the north
            - Save

            <!-- notes: Speak slowly. -->

            # Numbers

            ## Sales

            In thousands:

            | Year | Sum | Note |
            |------|----:|:----:|
            | 2025 | 7   | a \| b |
            | 2026 | 12  |      |

            <!-- notes:
            The first line.

            The third line with `-- >` in it.
            -->

            ## Thanks
            """],
        ["code in several languages",
            """
            ## One

            Look at `x` and at this:

            ```json
            {
              "a": [1, 2],

              "b": "``"
            }
            ```

            ```csharp
            // A comment
            var x = 1;
            ```

            ```
            plain
            ```

            ## Two

            ````python
            print("```")
            ````
            """],
        ["formulas",
            """
            ## Formulas

            Before

            $$
            \frac{a}{b} + x^{2}
            $$

            $$x < y$$

            ## In a list

            - one
            - $$a+b$$
            """],
        ["a picture",
            $"""
            # Pictures

            ![A map (old)]({Pixel})

            ## Beside a list

            - one
            - two

            ![]({Pixel})
            """],
        ["slides without titles",
            """
            Only text

            ---

            ## With a title

            - a

            ---

            > Less is more.

            ---

            - b
            """],
        ["marks in the text",
            """
            ## 1. A # title * with _marks_ #

            5 * 3 = 15 and a_b_c and C# at $5, 100% <sure> & so on; [x] \[y\]

            Links to [the site](https://example.com/a?b=c&d=e) and <https://example.com> and mail@example.com.

            - \+ plus
            - a **[bold link](https://example.org)** ends
            - \#5
            """],
        ["named layouts",
            """
            <!-- layout: Title Only -->

            # First

            ## Second

            <!-- layout: Two Content -->

            - one

            ## Third

            <!-- layout: Section Header -->

            Words
            """],
        ["a long slide", "## Long\n\n" + string.Join('\n', Enumerable.Range(1, 60).Select(static i => $"- Item {i} with some more words that take their place on the line")) + "\n\n<!-- notes: All of it. -->\n"],
        ["a long table", "## Rows\n\n| A | B |\n|---|---|\n" + string.Join('\n', Enumerable.Range(1, 45).Select(static i => $"| r{i} | {i} |"))],
        ["one slide", "# Alone"],
    ];

    [TestMethod]
    [DynamicData(nameof(Documents))]
    public void ADeck_IsTheSameAfterExportAndImport(string name, string markdown)
    {
        using Presentation first = Import(markdown);
        var lost = new CollectingDiagnosticsSink();

        string exported = first.ToMarkdown(s_roundTrip with { Runtime = new ExportRuntimeOptions { Diagnostics = lost } });
        using Presentation second = Import(exported);

        Assert.AreEqual(Content(first), Content(second), name + "\n" + exported);
        Assert.IsEmpty(lost.Diagnostics, name + ": " + string.Join(", ", lost.Diagnostics.SelectMany(static item => item.Arguments).Select(static argument => argument.Value)));

        // The second export says the same, so the document does not grow.
        Assert.AreEqual(exported, second.ToMarkdown(s_roundTrip), name);
    }

    [TestMethod]
    public void TheLanguageAndTheColorsOfCode_ComeBack()
    {
        using Presentation first = Import("## Code\n\n```json\n{ \"a\": 1 }\n```\n\n```\nplain\n```\n\n```csharp\nreturn 1;\n```\n");
        string exported = first.ToMarkdown(s_roundTrip);
        using Presentation second = Import(exported);

        Assert.Contains("```json\n{ \"a\": 1 }\n```\n\n```\nplain\n```\n\n```csharp\nreturn 1;\n```\n", exported);
        Assert.AreSequenceEqual(Colors(first), Colors(second));
        Assert.IsGreaterThan(1, Colors(first).Distinct().Count());
    }

    [TestMethod]
    public void Pictures_ComeBackFromTheSavedFiles()
    {
        using Presentation first = Import($"## Map\n\n![A map]({Pixel})\n");
        using var folder = new TestTempDirectory();

        MarkdownExportResult result = first.SaveAsMarkdown(new DirectoryExportOutput(folder.Path), s_roundTrip);
        string text = File.ReadAllText(Path.Combine(folder.Path, "presentation.md"));
        MarkdownImportResult back = MarkdownImporter.Import(text, options: new MarkdownImportOptions { ResourceResolver = ResourceResolvers.FileSystem(new FileSystemResolverOptions([folder.Path])) });
        using Presentation second = back.Presentation!;

        Assert.HasCount(2, result.Files);
        Assert.DoesNotContain("data:", text);
        Assert.IsEmpty(back.Report.Notes);
        Assert.AreEqual(Content(first), Content(second));
    }

    private static Presentation Import(string markdown)
    {
        MarkdownImportResult result = MarkdownImporter.Import(markdown);
        Assert.IsEmpty(result.Report.Errors);
        return result.Presentation!;
    }

    // The version counts the changes and the tag belongs to the one deck; they say nothing about the content.
    private static string Content(Presentation deck)
    {
        JsonObject view = JsonNode.Parse(deck.Describe(new DescribeOptions(DetailLevel.Content)).ToJson())!.AsObject();
        _ = view.Remove("version");
        _ = view.Remove("etag");
        return view.ToJsonString();
    }

    private static string[] Colors(Presentation deck)
    {
        return
        [
            .. deck.Slides[0].Shapes.Descendants().OfType<AutoShape>().SelectMany(static shape => shape.TextBody?.Paragraphs.ToArray() ?? [])
                .SelectMany(static paragraph => paragraph.Items.OfType<Run>()).Select(static run => run.Text + " " + run.Properties.Fill),
        ];
    }
}
