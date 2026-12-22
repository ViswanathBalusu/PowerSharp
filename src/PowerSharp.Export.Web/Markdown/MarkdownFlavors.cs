// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Web;

// What each flavor can express (spec 30 section 6.11, FR-WEB-231).
internal static class MarkdownFlavors
{
    public static MarkdownFeatureSet Get(MarkdownFlavor flavor)
    {
        const HardBreakStyle Backslash = HardBreakStyle.Backslash;
        const HardBreakStyle Spaces = HardBreakStyle.TrailingSpaces;
        const SuperscriptSyntax Html = SuperscriptSyntax.Html;
        const SuperscriptSyntax Caret = SuperscriptSyntax.Caret;

        // Tables, strikethrough with two tildes, inline HTML, hard break, math, superscript, fenced code, image size.
        return flavor switch
        {
            MarkdownFlavor.CommonMark => new(false, false, true, Backslash, MathSyntax.None, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.Github => new(true, true, true, Backslash, MathSyntax.Dollar, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.GitLab => new(true, true, true, Backslash, MathSyntax.DollarBacktick, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.Gruber => new(false, false, true, Spaces, MathSyntax.None, Html, false, ImageSizeSyntax.Html),
            MarkdownFlavor.MultiMarkdown => new(true, false, true, Spaces, MathSyntax.BackslashParen, Caret, true, ImageSizeSyntax.Html),
            MarkdownFlavor.MarkdownExtra => new(true, false, true, Spaces, MathSyntax.None, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.Pandoc => new(true, true, true, Backslash, MathSyntax.Dollar, Caret, true, ImageSizeSyntax.Pandoc),
            MarkdownFlavor.Kramdown => new(true, false, true, Spaces, MathSyntax.DoubleDollar, Html, true, ImageSizeSyntax.Kramdown),
            MarkdownFlavor.Markua => new(false, false, false, Spaces, MathSyntax.None, SuperscriptSyntax.None, true, ImageSizeSyntax.None),
            MarkdownFlavor.Maruku => new(true, false, true, Spaces, MathSyntax.None, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.Markdown2 => new(false, false, true, Spaces, MathSyntax.None, Html, false, ImageSizeSyntax.Html),
            MarkdownFlavor.Remarkable => new(true, true, true, Backslash, MathSyntax.None, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.Showdown => new(false, false, true, Spaces, MathSyntax.None, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.Ghost => new(true, true, true, Backslash, MathSyntax.None, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.Haroopad => new(true, true, true, Spaces, MathSyntax.Dollar, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.IaWriter => new(true, true, true, Spaces, MathSyntax.None, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.Redcarpet => new(false, false, true, Spaces, MathSyntax.None, Html, false, ImageSizeSyntax.Html),
            MarkdownFlavor.ScholarlyMarkdown => new(true, true, true, Backslash, MathSyntax.Dollar, Caret, true, ImageSizeSyntax.Pandoc),
            MarkdownFlavor.Taiga => new(false, false, false, Spaces, MathSyntax.None, SuperscriptSyntax.None, true, ImageSizeSyntax.None),
            MarkdownFlavor.Trello => new(false, true, false, Spaces, MathSyntax.None, SuperscriptSyntax.None, true, ImageSizeSyntax.None),
            MarkdownFlavor.S9ETextFormatter => new(false, true, false, Spaces, MathSyntax.None, Caret, true, ImageSizeSyntax.None),
            MarkdownFlavor.XWiki => new(true, true, true, Backslash, MathSyntax.None, Html, true, ImageSizeSyntax.Html),
            MarkdownFlavor.StackOverflow => new(true, true, true, Spaces, MathSyntax.None, Html, true, ImageSizeSyntax.Html),
            _ => MarkdownFeatureSet.DefaultSet,
        };
    }

    // The flavors of Markdown 1.0.1, where a backslash works before a few characters only.
    public static bool IsGruber(MarkdownFlavor flavor)
    {
        return flavor is MarkdownFlavor.Gruber or MarkdownFlavor.MarkdownExtra or MarkdownFlavor.MultiMarkdown or MarkdownFlavor.Markdown2
            or MarkdownFlavor.Showdown or MarkdownFlavor.Redcarpet;
    }
}
