// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Markdown;

/// <summary>T30.21.01: the Markdown for language models.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-254")]
[Requirement("SR-WEB-023")]
public sealed class LlmMarkdownProfileTests
{
    private static readonly MarkdownExportOptions s_llm = new() { Profile = MarkdownProfile.LlmFriendly };

    [TestMethod]
    public void TheDocument_HasRefsNumbersAndHashedNames()
    {
        using Presentation deck = CreateDeck(out byte[] picture);
        var output = new MemoryExportOutput();

        MarkdownExportResult result = deck.SaveAsMarkdown(output, s_llm);

        string image = "images/" + Convert.ToHexStringLower(SHA256.HashData(picture))[..12] + ".png";
        Assert.AreEqual(
            $"""
            # Plan \*2026\*

            - Author: Ann \[A\]
            - Language: en-GB

            ## Slide 1: Where we are

            <!-- ref: [slide 0] -->

            <!-- ref: [shape 0 1] -->

            Sales grew

            - in the north
            - in the south

            <!-- ref: [shape 0 2] -->

            <img src="{image}" alt="A map" width="96" height="48">

            <!-- ref: [shape 0 3] -->

            **Sales**

            |  | 2025 | 2026 |
            | :--- | ---: | ---: |
            | North | 1 | 2.5 |

            <!-- ref: [shape 0 4] -->

            - Plan
                - Scope

            > **Notes**
            >
            > Speak slowly

            ## Slide 2

            <!-- ref: [slide 1] -->

            <!-- ref: [shape 1 0 0] -->

            left

            <!-- ref: [shape 1 0 1] -->

            right

            """.ReplaceLineEndings("\n"),
            Names(deck, Encoding.UTF8.GetString(output.Files["presentation.md"].Span)));
        Assert.AreSequenceEqual(new[] { "presentation.md", image }, result.Files.ToArray());
        Assert.IsEmpty(result.Summary.Diagnostics);
    }

    [TestMethod]
    public void TheProfile_ForcesFlavorLineEndingAndRefs_AndWritesNoCount()
    {
        using Presentation deck = CreateDeck(out _);
        string expected = deck.ToMarkdown(s_llm);
        MarkdownExportOptions options = s_llm with
        {
            Flavor = MarkdownFlavor.Trello,
            NewLine = MarkdownNewLine.CrLf,
            IncludeRefs = false,
            ShowSlideNumbers = true,
            SlideNumberFormat = "{0} of {1}",
        };

        Assert.AreEqual(expected, deck.ToMarkdown(options));
        Assert.AreEqual(MarkdownFlavors.Get(MarkdownFlavor.Default), deck.SaveAsMarkdown(new MemoryExportOutput(), options).FeaturesUsed);
        Assert.DoesNotContain(" of 2", expected);
    }

    [TestMethod]
    public void EveryRef_ResolvesToWhatFollowsIt()
    {
        using Presentation deck = CreateDeck(out _);

        string[] refs = [.. deck.ToMarkdown(s_llm).Split('\n').Where(static line => line.StartsWith("<!-- ref: ", StringComparison.Ordinal)).Select(static line => line[10..^4])];

        Assert.HasCount(8, refs);
        foreach (string text in refs)
        {
            Assert.IsNotNull(ElementRef.Parse(text).Resolve(deck).Node, text);
        }
    }

    [TestMethod]
    public void ADeckWithoutProperties_HasOnlyItsTitle_AndHiddenSlidesAreMarked()
    {
        using Presentation deck = HtmlDeck.Create(["a"], ["b"]);
        deck.Properties.Core.Creator = " ";
        deck.Properties.Core.Language = "not a language";
        deck.Slides[1].Hidden = true;

        Assert.StartsWith("# Presentation\n\n## Slide 1\n\n<!-- ref: slide:", deck.ToMarkdown(s_llm));
        Assert.Contains("\n\n## Slide 2 (hidden)\n\n<!-- ref: slide:", deck.ToMarkdown(s_llm with { IncludeHiddenSlides = true }));
    }

    [TestMethod]
    public void AShapeThatWritesNothing_HasNoRef()
    {
        using Presentation deck = HtmlDeck.Create(["a", " "]);
        PictureFrame picture = deck.Slides[0].Shapes.Shapes.AddPicture(HtmlDeck.AddImage(deck, HtmlDeck.Png(4, 4)), HtmlDeck.Box(0, 0, 72, 72));
        picture.Name = string.Empty;

        string[] refs = [.. deck.ToMarkdown(s_llm).Split('\n').Where(static line => line.StartsWith("<!--", StringComparison.Ordinal))];

        Assert.HasCount(2, refs);
        Assert.HasCount(2, deck.ToMarkdown(s_llm with { ExportType = MarkdownExportType.TextOnly }).Split('\n').Where(static line => line.StartsWith("<!--", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void IncludeRefs_WorksInTheOtherProfile_WhereAFlavorHasComments()
    {
        using Presentation deck = HtmlDeck.Create(["a"]);
        var options = new MarkdownExportOptions { IncludeRefs = true };
        string slide = ElementRef.Of(deck.Slides[0]).ToString();
        string shape = ElementRef.Of(HtmlDeck.Shape(deck, 0, 0)).ToString();

        Assert.AreEqual($"# Presentation\n\n## Slide 1\n\n<!-- ref: {slide} -->\n\n<!-- ref: {shape} -->\n\na\n", deck.ToMarkdown(options));

        MarkdownExportResult result = deck.SaveAsMarkdown(new MemoryExportOutput(), options with { Flavor = MarkdownFlavor.Trello });
        Assert.AreEqual("PS3022", string.Join(' ', result.Summary.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString())));
        Assert.AreEqual("# Presentation\n\n## Slide 1\n\na\n", deck.ToMarkdown(options with { Flavor = MarkdownFlavor.Trello }));
    }

    // Replaces each ref by the position of what it names.
    private static string Names(Presentation deck, string markdown)
    {
        for (int slide = 0; slide < deck.Slides.Count; slide++)
        {
            for (int i = 0; i < deck.Slides[slide].Shapes.Shapes.Count; i++)
            {
                Shape shape = deck.Slides[slide].Shapes.Shapes[i];
                markdown = Name(markdown, shape, $"shape {slide} {i}");
                if (shape is GroupShape group)
                {
                    markdown = Name(Name(markdown, group.Shapes[0], $"shape {slide} {i} 0"), group.Shapes[1], $"shape {slide} {i} 1");
                }
            }

            markdown = Name(markdown, deck.Slides[slide], $"slide {slide}");
        }

        return markdown;
    }

    private static string Name(string markdown, object node, string name)
    {
        return markdown.Replace($"<!-- ref: {ElementRef.Of(node)} -->", $"<!-- ref: [{name}] -->", StringComparison.Ordinal);
    }

    private static Presentation CreateDeck(out byte[] picture)
    {
        Presentation deck = HtmlDeck.Create([], ["left", "right"]);
        deck.Properties.Core.Title = "Plan *2026*";
        deck.Properties.Core.Creator = "Ann [A]";
        deck.Properties.Core.Language = "en-GB";
        _ = deck.Slides[1].Shapes.Group([.. deck.Slides[1].Shapes.Shapes]);

        Slide slide = deck.Slides[0];
        AutoShape title = slide.Shapes.Shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), "Where we are");
        title.Placeholder = new Placeholder(PlaceholderType.Title);
        TextBody text = slide.Shapes.Shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), "Sales grew").TextBody!;
        foreach (string item in new[] { "in the north", "in the south" })
        {
            text.AddParagraph(item).Properties.Bullet = new Bullet.Character("-");
        }

        picture = HtmlDeck.Png(8, 4);
        slide.Shapes.Shapes.AddPicture(HtmlDeck.AddImage(deck, picture), HtmlDeck.Box(0, 0, 72, 36)).AltText = "A map";
        ChartFrame chart = slide.Shapes.Shapes.AddChart(
            ChartType.ClusteredColumn, HtmlDeck.Box(0, 0, 300, 200), new NewChartData(["North"], [new NewChartSeries("2025", [1]), new NewChartSeries("2026", [2.5])]));
        _ = chart.Chart.SetTitle("Sales");
        slide.Shapes.Shapes.AddSmartArt(HtmlDeck.Box(0, 0, 300, 200)).Diagram.SetNodes([new SmartArtNodeSpec("Plan") { Children = [new SmartArtNodeSpec("Scope")] }]);
        slide.EnsureNotes().NotesText!.SetText("Speak slowly");
        return deck;
    }
}
