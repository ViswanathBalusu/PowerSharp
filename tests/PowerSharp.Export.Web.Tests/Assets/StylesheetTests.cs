// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Assets;

/// <summary>The default style sheet and the quality of the pages (T30.11.01 to T30.11.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class StylesheetTests
{
    [TestMethod]
    [Requirement("FR-WEB-032")]
    [DataRow(0, DisplayName = "light")]
    [DataRow(1, DisplayName = "dark")]
    public void DeclaredColors_HaveTheContrastOfWcag(int scheme)
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        var colors = ColorPattern().Matches(RootPattern().Matches(HtmlDeck.Export(deck))[scheme].Groups[1].Value)
            .ToDictionary(static match => match.Groups[1].Value, static match => match.Groups[2].Value);

        foreach (string ground in new[] { "background", "surface" })
        {
            Assert.IsGreaterThanOrEqualTo(4.5, Contrast(colors["text"], colors[ground]), "text on " + ground);
            Assert.IsGreaterThanOrEqualTo(4.5, Contrast(colors["accent"], colors[ground]), "links on " + ground);
            Assert.IsGreaterThanOrEqualTo(3.0, Contrast(colors["line"], colors[ground]), "lines on " + ground);
            Assert.IsGreaterThanOrEqualTo(3.0, Contrast(colors["focus"], colors[ground]), "focus on " + ground);
        }
    }

    [TestMethod]
    [Requirement("FR-WEB-029")]
    [Requirement("FR-WEB-030")]
    [Requirement("FR-WEB-031")]
    [Requirement("FR-WEB-036")]
    public void Rules_ShowTheFocus_GiveTargets_AndPrint()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        string page = HtmlDeck.Export(deck);

        Assert.Contains(":focus-visible{outline:3px solid var(--ps-focus)", page);
        Assert.Contains(".ps-nav a,.ps-steps a{display:inline-block;min-width:1.5rem;min-height:1.5rem", page);
        Assert.Contains("@media print{", page);
        Assert.Contains(".ps-slide{break-after:page", page);
        Assert.Contains(".ps-hidden:not(:focus-within){position:absolute;width:1px;height:1px", page);

        // A scroll container is a tab stop, so a hidden transcript must not have one.
        Assert.Contains(".ps-text:not(.ps-hidden) .ps-table{overflow-x:auto}", page);

        // A sound stays where it is under a finger, so that the first tap plays it.
        Assert.Contains("@media (hover:hover){.ps-audio:hover", page);
        Assert.DoesNotContain("left:max(0px", page);
    }

    [TestMethod]
    [Requirement("FR-WEB-029")]
    public void EveryLink_HasOneTabStop()
    {
        using Presentation deck = HtmlDeck.Create(["A B"]);
        HtmlDeck.Shape(deck, 0, 0).TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.org/own");
        AutoShapeOfLayout(deck).ClickAction = Hyperlink.ToUrl("https://example.org/layout");

        string page = HtmlDeck.Export(deck);
        string[] areas = [.. AreaPattern().Matches(page).Select(static match => match.Value)];
        string own = areas.Single(static area => area.Contains("/own", StringComparison.Ordinal));
        string layout = areas.Single(static area => area.Contains("/layout", StringComparison.Ordinal));

        // The hidden layer has the link of the slide, so its area is for the pointer. The link of the layout is nowhere else.
        Assert.Contains("tabindex=\"-1\"", own);
        Assert.Contains("aria-hidden=\"true\"", own);
        Assert.DoesNotContain("tabindex", layout);
        Assert.DoesNotContain("aria-hidden", layout);
        Assert.Contains("aria-label=", layout);
        Assert.Contains("<div class=\"ps-links\">", page);
    }

    [TestMethod]
    [Requirement("FR-WEB-029")]
    public void WithoutATextLayer_AnAreaIsNamedByItsText()
    {
        using Presentation deck = HtmlDeck.Create(["A B"]);
        HtmlDeck.Shape(deck, 0, 0).TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.org/own");

        string page = HtmlDeck.Export(deck, new HtmlExportOptions { SemanticLayer = HtmlSemanticLayer.None });

        Assert.Contains("aria-label=\"A B\"", AreaPattern().Match(page).Value);
    }

    [TestMethod]
    [Requirement("FR-WEB-035")]
    public void TitleAndDescription_ComeFromTheDeck_ElseTheFileName()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        string folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string path = Path.Combine(folder, "plan of June.html");
            using (FileStream file = File.Create(path))
            {
                _ = deck.SaveAsHtml(file, new HtmlExportOptions { Rendering = HtmlDeck.Hermetic() });
            }

            Assert.Contains("<title>plan of June</title>", File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        Assert.Contains("<title>Presentation</title>", HtmlDeck.Export(deck));
        Assert.DoesNotContain("name=\"description\"", HtmlDeck.Export(deck));
        deck.Properties.Core.Description = "All \"of\" it";
        Assert.Contains("<meta content=\"All &quot;of&quot; it\" name=\"description\">", Reorder(HtmlDeck.Export(deck)));
    }

    // Attributes have a fixed order; the test does not rely on which.
    private static string Reorder(string page)
    {
        return page.Replace("<meta name=\"description\" content=\"All &quot;of&quot; it\">", "<meta content=\"All &quot;of&quot; it\" name=\"description\">", StringComparison.Ordinal);
    }

    private static Shapes.AutoShape AutoShapeOfLayout(Presentation deck)
    {
        return deck.Slides[0].Layout!.Shapes.Shapes.AddTextBox(HtmlDeck.Box(36, 400, 200, 30), "C D");
    }

    // The relative luminance and the ratio of WCAG 2.2.
    private static double Contrast(string first, string second)
    {
        double a = Luminance(first);
        double b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(string color)
    {
        string hex = color.Length == 3 ? string.Concat(color.Select(static digit => new string(digit, 2))) : color;
        double[] parts = [.. Enumerable.Range(0, 3).Select(i => int.Parse(hex.AsSpan(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d)
            .Select(static value => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4))];
        return (0.2126 * parts[0]) + (0.7152 * parts[1]) + (0.0722 * parts[2]);
    }

    [GeneratedRegex(":root\\{(?:color-scheme:light dark;)?(--ps-text:[^}]*)\\}")]
    private static partial Regex RootPattern();

    [GeneratedRegex("--ps-(\\w+):#([0-9a-f]+)")]
    private static partial Regex ColorPattern();

    [GeneratedRegex("<a class=\"ps-link\"[^>]*>")]
    private static partial Regex AreaPattern();
}
