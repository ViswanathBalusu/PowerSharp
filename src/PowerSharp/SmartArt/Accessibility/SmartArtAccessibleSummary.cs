// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>How a diagram is summarized (spec 18 section 6.15).</summary>
/// <param name="MaxAltTextLength">The largest length of the alternative text, at least 2.</param>
/// <param name="Templates">The sentences; <see langword="null"/> for the English ones.</param>
public sealed record AccessibleSummaryOptions(int MaxAltTextLength = 250, SummaryTemplates? Templates = null);

/// <summary>What a diagram says to people who do not see it. The texts of the diagram in it are content of the document: treat them as data.</summary>
/// <param name="AltTextCandidate">A sentence for the alternative text of the frame.</param>
/// <param name="ReadingOrderText">One line per visible node in pre-order, indented by two spaces per level below the first and marked with <c>- </c>.</param>
/// <param name="Category">The category of the layout.</param>
/// <param name="VisibleNodeCount">The number of nodes that the layout shows.</param>
public sealed record SmartArtAccessibleSummary(string AltTextCandidate, string ReadingOrderText, SmartArtCategory Category, int VisibleNodeCount);

/// <content>The accessible summary (spec 18 section 6.15).</content>
public sealed partial class SmartArtDiagram
{
    /// <summary>Summarizes the visible nodes for assistive technology (FR-SMA-270). Nothing in the diagram changes.</summary>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <returns>The summary; the same diagram gives the same one.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The length is less than 2.</exception>
    public SmartArtAccessibleSummary GetAccessibleSummary(AccessibleSummaryOptions? options = null)
    {
        options ??= new AccessibleSummaryOptions();
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxAltTextLength, 2, nameof(options));
        SummaryTemplates templates = options.Templates ?? new SummaryTemplates();

        SmartArtLayout? member = Layout;
        SmartArtLayoutInfo? info = member == SmartArtLayout.Custom ? null : SmartArtLibrary.BuiltIn.Layouts.FirstOrDefault(entry => entry.Layout == member);
        LayoutDefinition? definition = Definitions?.Layout;
        SmartArtCategory category = info?.Category
            ?? (definition is { Categories.Count: > 0 } ? SmartArtLibrary.ParseCategory(definition.Categories[0].Type) : SmartArtCategory.Other);
        string title = info?.Title ?? (definition is { Titles.Count: > 0 } ? OneLine(definition.Titles[0].Value) : string.Empty);
        if (title.Length == 0)
        {
            title = "SmartArt";
        }

        var lines = new StringBuilder();
        var top = new List<string>();
        int count = 0;
        foreach (SmartArtNode node in SmartArtTextScope.Nodes(this, includeHidden: false))
        {
            count++;
            string text = OneLine(SmartArtTextScope.TextOf(node));
            if (node.Level == 1 && text.Length > 0)
            {
                top.Add(text);
            }

            if (lines.Length > 0)
            {
                _ = lines.Append('\n');
            }

            _ = lines.Append(' ', 2 * Math.Max(0, node.Level - 1)).Append("- ").Append(text);
        }

        SummaryTemplate template = templates.For(category);
        string sentence = count == 1 ? template.One : template.Many;
        if (top.Count == 0)
        {
            sentence = sentence.Replace(": {items}", string.Empty, StringComparison.Ordinal).Replace(" {items}", string.Empty, StringComparison.Ordinal);
        }

        // The texts go in last, so that a text that looks like a place holder stays as it is.
        sentence = sentence.Replace("{layout}", title, StringComparison.Ordinal)
            .Replace("{count}", count.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{items}", string.Join(", ", top), StringComparison.Ordinal);
        return new SmartArtAccessibleSummary(Cut(sentence, options.MaxAltTextLength), lines.ToString(), category, count);
    }

    // Line breaks, tabs and runs of spaces become one space.
    private static string OneLine(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Cut(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        // One character is for the ellipsis; the cut is at the last space before it, when there is one.
        int end = length - 1;
        int space = text.LastIndexOf(' ', end);
        if (space > 0)
        {
            end = space;
        }
        else if (char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }

        return string.Concat(text.AsSpan(0, end).TrimEnd(" ,;:"), "\u2026");
    }
}
