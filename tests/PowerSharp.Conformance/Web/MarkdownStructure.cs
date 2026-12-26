// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Web;
using PowerSharp.Export.Web.Tests.Visual;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Conformance.Web;

/// <summary>
/// The structure that a reader of Markdown must find in the export: headings, lists, tables and links (T30.27.03, TR-WEB-008). Two readers are asked: the reference implementation cmark-gfm where it
/// is installed, and the parser of this repository, which passes every example of the specifications.
/// </summary>
internal static class MarkdownStructure
{
    private const string Accessible = """
        h1 Quarterly report
        h2 Results of the quarter
        ul 1 Revenue grew
        ul 1 Costs fell
        a https://example.com/report the whole report
        h2 Figures
        TABLE 3x2 |North / Q1|3 / Q2|4
        h2 Costs of the regions
        TABLE 3x2 Region|Costs / North|12 / South|9
        h2 Slide 4
        """;

    private const string Difficult = """
        h1 # Not a *heading*
        h2 1. Not a list
        ol 1 First
        ol 2 Inner
        ul 3 Innermost
        ol 1 Last
        a https://example.com/?a=1&b=(2) [a] | b
        TABLE 2x2 a|b*c* / 1|2 | 3
        """;

    /// <summary>Compares the structure of the fixture decks.</summary>
    /// <param name="render">Gets the HTML of a text; the second value says whether the extensions of GitHub are on.</param>
    public static void CheckFixtures(Func<string, bool, string> render)
    {
        using Presentation accessible = AccessibleDeck.Create();
        using Presentation difficult = CreateDifficult();
        foreach ((Presentation deck, string expected) in ((Presentation, string)[])[(accessible, Accessible), (difficult, Difficult)])
        {
            foreach (bool isGitHub in (bool[])[false, true])
            {
                string markdown = deck.ToMarkdown(Options(isGitHub));
                string[] found = [.. Read(render(markdown, isGitHub))];

                // CommonMark has no tables; the export writes them as HTML there.
                string[] wanted = [.. expected.ReplaceLineEndings("\n").Split('\n').Select(static line => line.Replace("TABLE", "table", StringComparison.Ordinal))];
                Assert.AreEqual(string.Join('\n', wanted), string.Join('\n', found), (isGitHub ? "GitHub" : "CommonMark") + "\n" + markdown);
            }
        }
    }

    /// <summary>Compares what every deck of the corpus must have: the heading of the deck, one for each slide that is exported, and its tables.</summary>
    public static int CheckCorpus(Func<string, bool, string> render, CancellationToken ct)
    {
        var failures = new List<string>();
        int decks = 0;
        foreach (CorpusFile file in Corpus.Default.Files.Where(static file => file.Format == "pptx" && file.IsCached))
        {
            ct.ThrowIfCancellationRequested();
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
                decks++;
                Slide[] slides = [.. deck.Slides.Where(static slide => !slide.Hidden)];
                int tables = slides.Sum(static slide => Tables(slide.Shapes.Shapes));
                foreach (bool isGitHub in (bool[])[false, true])
                {
                    string[] found = [.. Read(render(deck.ToMarkdown(Options(isGitHub)), isGitHub))];
                    string headings = found.Count(static line => line.StartsWith("h1 ", StringComparison.Ordinal)) + " " + found.Count(static line => line.StartsWith("h2 ", StringComparison.Ordinal));
                    string expected = "1 " + slides.Length;
                    if (headings != expected || found.FirstOrDefault()?.StartsWith("h1 ", StringComparison.Ordinal) != true)
                    {
                        failures.Add(file.Id + (isGitHub ? " GitHub" : " CommonMark") + ": " + headings + " headings of the deck and its slides, not " + expected);
                    }

                    // The data of a chart is a table too.
                    int read = found.Count(static line => line.StartsWith("table ", StringComparison.Ordinal));
                    if (read < tables)
                    {
                        failures.Add(file.Id + (isGitHub ? " GitHub" : " CommonMark") + ": " + read + " tables, the deck has " + tables);
                    }
                }
            }
        }

        Assert.IsEmpty(failures, string.Join('\n', failures.Take(40)));
        return decks;
    }

    private static int Tables(ShapeCollection shapes)
    {
        return shapes.Sum(static shape => shape switch
        {
            // One without words is not in a text.
            Table table => table.Rows.Any(static row => row.Cells.Any(static cell => !string.IsNullOrWhiteSpace(cell.TextBody?.GetPlainText()))) ? 1 : 0,
            GroupShape group => Tables(group.Shapes),
            _ => 0,
        });
    }

    private static MarkdownExportOptions Options(bool isGitHub)
    {
        return new MarkdownExportOptions { Flavor = isGitHub ? MarkdownFlavor.Github : MarkdownFlavor.CommonMark, Rendering = new() { Fonts = TestFonts.Options, Time = new TestClock() } };
    }

    // One line for each heading, item, table and link of a page.
    private static IEnumerable<string> Read(string html)
    {
        foreach (HtmlNode node in HtmlNode.Parse("<!DOCTYPE html>" + html, []).Descendants())
        {
            switch (node.Name)
            {
                case ['h', >= '1' and <= '6']:
                    yield return node.Name + " " + Words(node.Text());
                    break;
                case "li":
                    HtmlNode[] lists = [.. node.Ancestors().Where(static outer => outer.Name is "ul" or "ol")];
                    yield return string.Create(CultureInfo.InvariantCulture, $"{lists[0].Name} {lists.Length} {Words(string.Concat(node.Children.Where(static child => child.Name is not ("ul" or "ol")).Select(static child => child.Text())))}");
                    break;
                case "table":
                    string[][] rows = [.. node.Descendants().Where(static row => row.Name == "tr").Select(static row => row.Elements.Select(static cell => Words(cell.Text())).ToArray())];
                    yield return string.Create(CultureInfo.InvariantCulture, $"table {rows.Length}x{rows[0].Length} {string.Join(" / ", rows.Select(static row => string.Join('|', row)))}");
                    break;
                case "a":
                    yield return "a " + Uri.UnescapeDataString(node["href"] ?? string.Empty) + " " + Words(node.Text());
                    break;
            }
        }
    }

    private static string Words(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    // Texts that look like Markdown, lists in lists, and a link and a table with marks in them.
    private static Presentation CreateDifficult()
    {
        var deck = Presentation.Create();
        deck.Properties.Core.Title = "# Not a *heading*";
        Slide slide = deck.Slides.Add(deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.TitleOnly));
        ShapeCollection shapes = slide.Shapes.Shapes;
        shapes.OfType<AutoShape>().First(static shape => shape.Placeholder is not null).EnsureTextBody().SetText("1. Not a list");
        AutoShape list = shapes.AddTextBox(Box(100, 200), "First\nInner\nInnermost\nLast");
        for (int i = 0; i < 4; i++)
        {
            ParagraphProperties properties = list.TextBody!.Paragraphs[i].Properties;
            properties.Level = i % 3;
            properties.Bullet = i == 2 ? new Bullet.Character("\u2022") : new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
        }

        shapes.AddTextBox(Box(320, 30), "[a] | b").TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/?a=1&b=(2)");
        Table table = shapes.AddTable(2, 2, Box(360, 80));
        string[] cells = ["a", "b*c*", "1", "2 | 3"];
        for (int i = 0; i < cells.Length; i++)
        {
            table.Rows[i / 2].Cells[i % 2].EnsureTextBody().SetText(cells[i]);
        }

        return deck;
    }

    private static Rect2D Box(double top, double height)
    {
        return new Rect2D(Length.FromPoints(40), Length.FromPoints(top), Length.FromPoints(400), Length.FromPoints(height));
    }
}
