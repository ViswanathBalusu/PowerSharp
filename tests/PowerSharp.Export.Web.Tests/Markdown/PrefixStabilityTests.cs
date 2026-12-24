// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Pictures;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Markdown;

/// <summary>T30.21.02: what comes after a slide does not change the text up to its end, so that a prompt cache stays valid.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-255")]
[Requirement("TR-WEB-008")]
public sealed class PrefixStabilityTests
{
    private const int Cases = 1000;
    private const int Seed = 30210;

    private static readonly string[] s_texts =
        ["plain", "## Slide 9: fake", "a  b   c", "| x |", "1. one", "- two", "*b* _i_", "<!-- ref: x -->", "", " ", "\\", "Umlaut \u00e4 \U0001F600", "https://example.com/"];

    private static readonly byte[][] s_pictures = [.. Enumerable.Range(1, 4).Select(static i => HtmlDeck.Png(4 * i, 4, (byte)(40 * i)))];

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void SlidesUpToK_KeepTheirText_WhateverFollows()
    {
        int longest = 0;
        for (int i = 0; i < Cases; i++)
        {
            var random = new Random(Seed + i);
            using var deck = Presentation.Create();
            deck.Properties.Core.Title = "Deck";
            deck.Properties.Core.Creator = random.Next(2) == 0 ? "Ann" : null;
            CommentAuthor author = deck.CommentAuthors.Add("Bob", "B");
            for (int count = random.Next(1, 5); count > 0; count--)
            {
                Fill(deck, AddSlide(deck, deck.Slides.Count), random, author);
            }

            var options = new MarkdownExportOptions
            {
                Profile = MarkdownProfile.LlmFriendly,
                IncludeHiddenSlides = random.Next(2) == 0,
                IncludeComments = random.Next(2) == 0,
                RemoveEmptyLines = random.Next(2) == 0,
                RepeatedSpaces = (RepeatedSpaceHandling)random.Next(3),
                ExportType = random.Next(4) == 0 ? MarkdownExportType.TextOnly : MarkdownExportType.Sequential,
                ShowSlideNumbers = random.Next(2) == 0,
                SlideNumberFormat = "{0} of {1}",
            };
            string before = Export(deck, options);

            int kept = random.Next(deck.Slides.Count + 1);
            string change = Change(deck, kept, random, author);
            string after = Export(deck, options);

            while (deck.Slides.Count > kept)
            {
                deck.Slides.RemoveAt(deck.Slides.Count - 1);
            }

            // The deck that ends with slide k has the text up to the end of slide k and nothing after it.
            string prefix = Export(deck, options)[..^1];
            string message = $"Case {i}: {change} after {kept}";
            AssertStartsWith(prefix, before, message);
            AssertStartsWith(prefix, after, message);
            longest = Math.Max(longest, prefix.Length);
        }

        Assert.IsGreaterThan(500, longest, "The decks have content.");
    }

    private static void AssertStartsWith(string prefix, string text, string message)
    {
        Assert.IsTrue(text.StartsWith(prefix, StringComparison.Ordinal), message);
        string rest = text[prefix.Length..];
        Assert.IsTrue(rest == "\n" || rest.TrimStart('\n').StartsWith("## Slide ", StringComparison.Ordinal), message);
    }

    private static string Change(Presentation deck, int kept, Random random, CommentAuthor author)
    {
        int kind = kept == deck.Slides.Count ? 0 : random.Next(4);
        switch (kind)
        {
            case 0:
                for (int count = random.Next(1, 4); count > 0; count--)
                {
                    Fill(deck, AddSlide(deck, deck.Slides.Count), random, author);
                }

                return "append";
            case 1:
                deck.Slides.RemoveAt(random.Next(kept, deck.Slides.Count));
                return "remove";
            case 2:
                Fill(deck, AddSlide(deck, kept), random, author);
                return "insert";
            default:
                Slide slide = deck.Slides[random.Next(kept, deck.Slides.Count)];
                Fill(deck, slide, random, author);
                slide.Hidden = !slide.Hidden;
                return "edit";
        }
    }

    private static Slide AddSlide(Presentation deck, int index)
    {
        Slide slide = deck.Slides.Insert(index, deck.Layouts[^1]);
        foreach (Shape placeholder in slide.Shapes.Shapes.ToArray())
        {
            _ = slide.Shapes.Shapes.Remove(placeholder);
        }

        return slide;
    }

    private static void Fill(Presentation deck, Slide slide, Random random, CommentAuthor author)
    {
        if (random.Next(2) == 0 && slide.GetTitle() is null)
        {
            slide.Shapes.Shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), Text(random)).Placeholder = new Placeholder(PlaceholderType.Title);
        }

        slide.Hidden = random.Next(5) == 0;
        for (int shapes = random.Next(4); shapes > 0; shapes--)
        {
            switch (random.Next(4))
            {
                case 0:
                    PictureFrame picture = slide.Shapes.Shapes.AddPicture(HtmlDeck.AddImage(deck, s_pictures[random.Next(s_pictures.Length)]), HtmlDeck.Box(0, 0, 72, 36));
                    picture.AltText = Text(random);
                    break;
                case 1:
                    _ = HtmlDeck.AddTable(slide, [[Text(random), Text(random)], [Text(random), Text(random)]]);
                    break;
                default:
                    TextBody text = slide.Shapes.Shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), Text(random)).TextBody!;
                    for (int count = random.Next(4); count > 0; count--)
                    {
                        Paragraph paragraph = text.AddParagraph(Text(random));
                        paragraph.Properties.Bullet = random.Next(3) switch { 0 => new Bullet.Character("-"), 1 => new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod), _ => null };
                    }

                    break;
            }
        }

        if (random.Next(3) == 0)
        {
            slide.EnsureNotes().NotesText!.SetText(Text(random));
        }

        if (random.Next(3) == 0)
        {
            _ = slide.Comments.Add(author, Text(random), new CommentOptions { Created = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) });
        }
    }

    private static string Text(Random random)
    {
        return s_texts[random.Next(s_texts.Length)] + (random.Next(3) == 0 ? " " + s_texts[random.Next(s_texts.Length)] : string.Empty);
    }

    private static string Export(Presentation deck, MarkdownExportOptions options)
    {
        var output = new MemoryExportOutput();
        _ = deck.SaveAsMarkdown(output, options);
        return Encoding.UTF8.GetString(output.Files["presentation.md"].Span);
    }
}
