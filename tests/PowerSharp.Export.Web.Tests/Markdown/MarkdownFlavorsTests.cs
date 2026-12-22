// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web.Tests.Markdown;

[TestClass]
public sealed class MarkdownFlavorsTests
{
    // The table of spec 30 section 6.11: flavor, tables, strikethrough, inline HTML, hard break, math, superscript, image size.
    private const string Table = """
        Default yes yes yes backslash none html html
        CommonMark no no yes backslash none html html
        Github yes yes yes backslash dollar html html
        GitLab yes yes yes backslash backtick html html
        Gruber no no yes spaces none html html
        MultiMarkdown yes no yes spaces paren caret html
        MarkdownExtra yes no yes spaces none html html
        Pandoc yes yes yes backslash dollar caret pandoc
        Kramdown yes no yes spaces double html kramdown
        Markua no no no spaces none none none
        Maruku yes no yes spaces none html html
        Markdown2 no no yes spaces none html html
        Remarkable yes yes yes backslash none html html
        Showdown no no yes spaces none html html
        Ghost yes yes yes backslash none html html
        Haroopad yes yes yes spaces dollar html html
        IaWriter yes yes yes spaces none html html
        Redcarpet no no yes spaces none html html
        ScholarlyMarkdown yes yes yes backslash dollar caret pandoc
        Taiga no no no spaces none none none
        Trello no yes no spaces none none none
        S9ETextFormatter no yes no spaces none caret none
        XWiki yes yes yes backslash none html html
        StackOverflow yes yes yes spaces none html html
        """;

    [TestMethod]
    public void EveryFlavor_HasTheFeaturesOfTheTable()
    {
        string[] rows = Table.ReplaceLineEndings("\n").Split('\n');
        Assert.HasCount(Enum.GetValues<MarkdownFlavor>().Length, rows);
        foreach (string row in rows)
        {
            string[] cells = row.Split(' ');
            MarkdownFeatureSet features = MarkdownFlavors.Get(Enum.Parse<MarkdownFlavor>(cells[0]));
            string actual = string.Join(
                ' ',
                cells[0],
                features.Tables ? "yes" : "no",
                features.Strikethrough ? "yes" : "no",
                features.InlineHtml ? "yes" : "no",
                features.HardBreaks == HardBreakStyle.Backslash ? "backslash" : "spaces",
                features.Math switch { MathSyntax.Dollar => "dollar", MathSyntax.DoubleDollar => "double", MathSyntax.BackslashParen => "paren", MathSyntax.DollarBacktick => "backtick", _ => "none" },
                features.Superscript.ToString().ToLowerInvariant(),
                features.ImageSize.ToString().ToLowerInvariant());
            Assert.AreEqual(row, actual);
        }
    }

    [TestMethod]
    public void TheResult_ReportsTheFeaturesOfTheFlavor()
    {
        using var deck = Presentation.Create();
        var output = new MemoryExportOutput();

        MarkdownExportResult result = deck.SaveAsMarkdown(output, new MarkdownExportOptions { Flavor = MarkdownFlavor.Pandoc });

        Assert.AreEqual(MarkdownFlavors.Get(MarkdownFlavor.Pandoc), result.FeaturesUsed);
    }
}
