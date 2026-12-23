// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tests.Agent.Refs;
using PowerSharp.Tests.Lint.Shapes;

namespace PowerSharp.Tests.Agent.Lint.Writing.Fixtures;

/// <summary>The decks that trigger the text rules (T11.21.05), and those beside them that do not.</summary>
internal static class TextLintFixtures
{
    public static string Words(int count)
    {
        return string.Join(' ', Enumerable.Repeat("word", count));
    }

    /// <summary>A text box with one paragraph per line.</summary>
    public static TextBody Box(ShapeLintDeck deck, params string[] paragraphs)
    {
        AutoShape shape = deck.Rectangle(10, 10, 600, 400);
        TextBody body = shape.EnsureTextBody();
        body.SetText(string.Join('\n', paragraphs));
        return body;
    }

    public static TextBody Bulleted(ShapeLintDeck deck, params string[] paragraphs)
    {
        TextBody body = Box(deck, paragraphs);
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            paragraph.Properties.Bullet = new Bullet.Character("-");
        }

        return body;
    }

    public static void Runs(ShapeLintDeck deck, int count)
    {
        Paragraph paragraph = Box(deck, "a").Paragraphs[0];
        for (int i = 1; i < count; i++)
        {
            _ = paragraph.AppendRun("b");
        }
    }

    public static void Shrunk(ShapeLintDeck deck, double percent)
    {
        Box(deck, "Dense").Properties.Autofit = new Autofit.Normal(Ratio.FromPercent(percent), Ratio.Zero);
    }

    public static void Language(ShapeLintDeck deck, string text, string language)
    {
        Box(deck, text).Paragraphs[0].Items.OfType<Run>().Single().Properties.Language = language;
    }

    /// <summary>Two slides with titles of one layout, the first of which sets its own size.</summary>
    public static void Titles(ShapeLintDeck deck, bool both)
    {
        Slide second = RefFixtures.AddSlide(deck.Presentation);
        foreach (Slide slide in new[] { deck.Slide, second })
        {
            AutoShape title = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, ShapeLintDeck.Box(10, 10, 600, 60), "Title");
            title.Placeholder = new Placeholder(PlaceholderType.Title);
            if (both || slide == deck.Slide)
            {
                title.TextBody!.Paragraphs[0].Items.OfType<Run>().Single().Properties.Size = Length.FromPoints(20);
            }
        }
    }
}
