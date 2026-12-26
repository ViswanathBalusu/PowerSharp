// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Conformance.Web;

namespace PowerSharp.Conformance.Accessibility;

/// <summary>A finding of the checker.</summary>
/// <param name="Criterion">The success criterion of WCAG 2.2.</param>
/// <param name="Message">What is wrong, and where.</param>
internal sealed record HtmlAccessibilityFinding(string Criterion, string Message)
{
    /// <summary>Gets the element with the fault.</summary>
    public HtmlNode? Node { get; init; }

    public override string ToString()
    {
        return Criterion + " " + Message;
    }
}

/// <summary>
/// Checks the pages of an export for language (3.1.1), alternative texts (1.1.1), headings (1.3.1, 2.4.6), table headers (1.3.1) and contrast (1.4.3), as NFR-NFR-212 asks (T35.13.02). It reads the
/// markup and needs no browser. The colors inside the picture of a slide are the author's; lint reports those (spec 30 FR-WEB-038).
/// </summary>
internal static class HtmlAccessibilityChecker
{
    private const double LeastContrast = 4.5;

    private static readonly string[] s_pictureEndings = [".png", ".jpg", ".jpeg", ".gif", ".svg", ".webp", ".bmp", ".emf", ".wmf", ".tif", ".tiff"];

    /// <summary>Checks a page.</summary>
    /// <param name="page">The markup.</param>
    /// <param name="readFile">Gets the text of a style sheet beside the page.</param>
    /// <returns>The findings, in the order of the page for each criterion.</returns>
    public static List<HtmlAccessibilityFinding> Check(string page, Func<string, string?>? readFile = null)
    {
        var document = HtmlNode.Parse(page, []);
        HtmlNode[] all = [.. document.Descendants()];
        var findings = new List<HtmlAccessibilityFinding>();
        CheckLanguage(all, findings);
        CheckAlternatives(all, findings);
        CheckHeadings(all, findings);
        CheckTables(all, findings);
        CheckContrast(all, readFile, findings);
        return findings;
    }

    private static void CheckLanguage(HtmlNode[] all, List<HtmlAccessibilityFinding> findings)
    {
        if (all.FirstOrDefault(static node => node.Name == "html") is not { } html || !IsLanguage(html["lang"]))
        {
            findings.Add(new HtmlAccessibilityFinding("3.1.1", "The page has no language."));
        }

        foreach (HtmlNode node in all.Where(static node => node.Name != "html" && (node["lang"] ?? node["xml:lang"]) is { } language && !IsLanguage(language)))
        {
            findings.Add(new HtmlAccessibilityFinding("3.1.2", node + " has the language \"" + (node["lang"] ?? node["xml:lang"]) + "\"."));
        }
    }

    private static bool IsLanguage(string? language)
    {
        string[] parts = language?.Split('-') ?? [];
        return parts.Length > 0 && parts[0].Length is 2 or 3 && parts.All(static part => part.Length is > 0 and <= 8 && part.All(char.IsAsciiLetterOrDigit)) && parts[0].All(char.IsAsciiLetter);
    }

    private static void CheckAlternatives(HtmlNode[] all, List<HtmlAccessibilityFinding> findings)
    {
        ILookup<string, HtmlNode> byId = all.Where(static node => node["id"] is not null).ToLookup(static node => node["id"]!, StringComparer.Ordinal);
        foreach (HtmlNode node in all.Where(static node => !IsHidden(node)))
        {
            // A picture that says nothing has an empty alternative; one without the attribute is read out as its address.
            if (node.Name == "img" && !node.IsForeign && node["role"] is not ("presentation" or "none"))
            {
                if (node["alt"] is not { } alt)
                {
                    Fail(node, "has no alternative text");
                }
                else if (s_pictureEndings.Any(ending => alt.EndsWith(ending, StringComparison.OrdinalIgnoreCase) && !alt.Contains(' ', StringComparison.Ordinal)))
                {
                    Fail(node, "has the name of a file as its alternative text");
                }
            }
            else if (node["role"] is "img" or "graphics-document" or "graphics-symbol" || (node.Name == "svg" && node["role"] is not ("presentation" or "none") && node.Ancestors().All(static outer => !outer.IsForeign)))
            {
                if (GetName(node, byId).Length == 0)
                {
                    Fail(node, "is a picture without a name");
                }
            }
            else if ((node.Name == "a" && (node["href"] ?? node["xlink:href"]) is not null) || node.Name is "button" or "input" or "select" or "textarea" or "video" or "audio")
            {
                if (GetName(node, byId).Length == 0)
                {
                    Fail(node, "can be used and has no name");
                }
            }
        }

        void Fail(HtmlNode node, string what)
        {
            findings.Add(new HtmlAccessibilityFinding("1.1.1", node + " " + what + ".") { Node = node });
        }
    }

    private static void CheckHeadings(HtmlNode[] all, List<HtmlAccessibilityFinding> findings)
    {
        int before = 0;
        foreach (HtmlNode node in all.Where(static node => !IsHidden(node)))
        {
            int level = node.IsForeign ? 0 : node.Name is ['h', >= '1' and <= '6'] ? node.Name[1] - '0' : node["role"] == "heading" ? int.Parse(node["aria-level"] ?? "2", CultureInfo.InvariantCulture) : 0;
            if (level == 0)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(node.Text()) && string.IsNullOrWhiteSpace(node["aria-label"]))
            {
                findings.Add(new HtmlAccessibilityFinding("2.4.6", node + " is empty."));
            }

            if (before == 0 && level != 1)
            {
                findings.Add(new HtmlAccessibilityFinding("1.3.1", node + " is the first heading and not of level 1."));
            }
            else if (before != 0 && level > before + 1)
            {
                findings.Add(new HtmlAccessibilityFinding("1.3.1", FormattableString.Invariant($"{node} is of level {level} after one of level {before}.")));
            }

            before = level;
        }

        if (before == 0)
        {
            findings.Add(new HtmlAccessibilityFinding("1.3.1", "The page has no heading."));
        }
    }

    private static void CheckTables(HtmlNode[] all, List<HtmlAccessibilityFinding> findings)
    {
        foreach (HtmlNode table in all.Where(static node => node.Name == "table" && !node.IsForeign && !IsHidden(node) && node["role"] is not ("presentation" or "none")))
        {
            HtmlNode[] cells = [.. table.Descendants().Where(cell => cell.Name is "td" or "th" && cell.Ancestors().First(static outer => outer.Name == "table") == table)];
            if (!cells.Any(static cell => cell.Name == "th"))
            {
                findings.Add(new HtmlAccessibilityFinding("1.3.1", table + " has no header.") { Node = table });
            }

            foreach (HtmlNode cell in cells.Where(static cell => cell.Name == "th" && cell["scope"] is not ("col" or "row" or "colgroup" or "rowgroup")))
            {
                findings.Add(new HtmlAccessibilityFinding("1.3.1", cell + " is a header that does not say of what."));
            }
        }
    }

    private static void CheckContrast(HtmlNode[] all, Func<string, string?>? readFile, List<HtmlAccessibilityFinding> findings)
    {
        string[] sheets =
        [
            .. all.Where(static node => node.Ancestors().All(static outer => outer.Name != "noscript")).Select(node =>
                node.Name == "style" ? string.Concat(node.Children.Select(static child => child.Value)) : node.Name == "link" && node["rel"] == "stylesheet" ? readFile?.Invoke(node["href"]!) : null).OfType<string>(),
        ];
        foreach (bool isDark in (bool[])[false, true])
        {
            var styles = new PageStyles(sheets, isDark);
            foreach (HtmlNode node in all.Where(static node => !node.IsForeign && node.Name is not ("title" or "script" or "style" or "option") && !IsHidden(node) && node["aria-disabled"] != "true"
                && node.Children.Any(static child => child.IsText && !string.IsNullOrWhiteSpace(child.Value)) && node.Ancestors().All(static outer => outer.Name is not ("head" or "noscript") && outer["aria-disabled"] != "true")))
            {
                double? contrast = styles.GetContrast(node);
                if (contrast is null or < LeastContrast)
                {
                    findings.Add(new HtmlAccessibilityFinding(
                        "1.4.3", node + (contrast is { } value ? string.Create(CultureInfo.InvariantCulture, $" has the contrast {value:F2}") : " has a color that the checker cannot read") + (isDark ? " in dark colors." : ".")));
                }
            }
        }
    }

    // What screen readers do not get: it has aria-hidden, or the page shows it later.
    private static bool IsHidden(HtmlNode node)
    {
        return node["aria-hidden"] == "true" || node.Ancestors().Any(static outer => outer["aria-hidden"] == "true" || outer.Name == "template");
    }

    private static string GetName(HtmlNode node, ILookup<string, HtmlNode> byId)
    {
        string label = string.Concat(node.Words("aria-labelledby").SelectMany(id => byId[id]).Select(static target => target.Text()));
        string[] candidates =
        [
            label, node["aria-label"] ?? string.Empty, node["alt"] ?? string.Empty, node["title"] ?? string.Empty,
            node.IsForeign && node.Name == "svg" ? string.Concat(node.Elements.Where(static child => child.Name == "title").Select(static child => child.Text())) : node.Text(),
            string.Concat(node.Descendants().Where(static inner => inner.Name == "img" || inner["aria-label"] is not null).Select(static inner => inner["alt"] ?? inner["aria-label"])),
        ];
        return candidates.FirstOrDefault(static text => !string.IsNullOrWhiteSpace(text)) ?? string.Empty;
    }

    /// <summary>Gets a reader for the files of an export, by the address that a page has for them.</summary>
    public static Func<string, string?> FilesOf(IReadOnlyDictionary<string, string> files, string page)
    {
        string folder = Path.GetDirectoryName(page)?.Replace('\\', '/') ?? string.Empty;
        return address => files.GetValueOrDefault(folder.Length == 0 ? address : folder + "/" + address);
    }
}
