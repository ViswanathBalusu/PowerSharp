// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Import.Html;

/// <summary>The parts of tables, for the import into a text body, where each row is a paragraph (FR-IMP-364), and for table shapes (FR-IMP-385).</summary>
internal static class InlineTables
{
    /// <summary>Gets the children of a table in the order in which they are shown: captions, the header, the bodies and the footer.</summary>
    /// <param name="table">The <c>table</c> element.</param>
    /// <returns>The nodes.</returns>
    internal static IReadOnlyList<HtmlNode> InDisplayOrder(HtmlNode table)
    {
        // Only the first header and the first footer have a place of their own (CSS 2.2 section 17.2).
        HtmlNode? head = null;
        HtmlNode? foot = null;
        var captions = new List<HtmlNode>();
        var others = new List<HtmlNode>(table.Children.Count);
        foreach (HtmlNode child in table.Children)
        {
            switch (child.Name)
            {
                case "caption":
                    captions.Add(child);
                    break;
                case "thead" when head is null:
                    head = child;
                    break;
                case "tfoot" when foot is null:
                    foot = child;
                    break;
                default:
                    others.Add(child);
                    break;
            }
        }

        if (head is not null)
        {
            captions.Add(head);
        }

        captions.AddRange(others);
        if (foot is not null)
        {
            captions.Add(foot);
        }

        return captions;
    }

    /// <summary>Tells whether an element is a group of rows.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> for <c>thead</c>, <c>tbody</c> and <c>tfoot</c>.</returns>
    internal static bool IsRowGroup(HtmlNode node)
    {
        return node.Name is "thead" or "tbody" or "tfoot";
    }

    /// <summary>Tells whether an element is a cell.</summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> for <c>td</c> and <c>th</c>.</returns>
    internal static bool IsCell(HtmlNode node)
    {
        return node.Name is "td" or "th";
    }
}
