// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Conversion;

/// <summary>Chooses which text bodies <see cref="PresentationQueries.GetTextBodies(SlideBase, TextBodyQuery?)"/> returns (FR-LOW-102).</summary>
public sealed record TextBodyQuery
{
    /// <summary>Gets a value indicating whether the bodies of table cells are returned, row by row; merged-away cells are left out. The default is <see langword="true"/>.</summary>
    public bool IncludeTableCells { get; init; } = true;

    /// <summary>Gets a value indicating whether the bodies of SmartArt nodes are returned. The default is <see langword="true"/>. They come in the order of the tree, and nodes that the layout does not show are among them.</summary>
    public bool IncludeSmartArtNodes { get; init; } = true;

    /// <summary>Gets a value indicating whether the bodies of placeholders without any text are returned. The default is <see langword="false"/>.</summary>
    public bool IncludeEmptyPlaceholders { get; init; }
}

// Spec 34 section 3.2 fixes both GetTextBodies overloads with an optional query; their first parameters are unrelated types.
#pragma warning disable RS0026
public static partial class PresentationQueries
{
    private static readonly TextBodyQuery s_defaultQuery = new();

    /// <summary>Gets the text bodies of the shapes of a page in traversal order, groups recursed (FR-LOW-102).</summary>
    /// <param name="page">The page.</param>
    /// <param name="query">What to include, or <see langword="null"/> for the defaults of <see cref="TextBodyQuery"/>.</param>
    /// <returns>The bodies. Shapes without a body contribute nothing; a shape that is not a placeholder keeps its body when it is empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<TextBody> GetTextBodies(this SlideBase page, TextBodyQuery? query = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        var bodies = new List<TextBody>();
        AddTextBodies(page, query ?? s_defaultQuery, bodies);
        return bodies;
    }

    /// <summary>
    /// Gets the text bodies of the slides and, when asked, of the layouts and then the masters (FR-LOW-103).
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="includeMasters">Whether the layouts and masters are searched too.</param>
    /// <param name="query">What to include, or <see langword="null"/> for the defaults of <see cref="TextBodyQuery"/>.</param>
    /// <returns>The bodies in traversal order (FR-LOW-081).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<TextBody> GetTextBodies(this Presentation presentation, bool includeMasters, TextBodyQuery? query = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        query ??= s_defaultQuery;
        var bodies = new List<TextBody>();
        foreach (SlideItem slide in PresentationTraversal.Slides(presentation))
        {
            AddTextBodies(slide.Slide, query, bodies);
        }

        if (includeMasters)
        {
            foreach (PageItem<SlideLayout> layout in PresentationTraversal.Layouts(presentation))
            {
                AddTextBodies(layout.Page, query, bodies);
            }

            foreach (PageItem<SlideMaster> master in PresentationTraversal.Masters(presentation))
            {
                AddTextBodies(master.Page, query, bodies);
            }
        }

        return bodies;
    }

    /// <summary>Gets the text bodies of a page whose plain text contains <paramref name="text"/> ordinally (FR-LOW-104).</summary>
    /// <param name="page">The page. Table cells and SmartArt nodes are searched.</param>
    /// <param name="text">The text to find. The empty string matches every body.</param>
    /// <param name="includePlaceholderPrompts">
    /// Whether the prompt text of the placeholders of the page's layout and master (of its master, for a layout) is searched as well;
    /// the matching layout bodies and then master bodies follow those of the page.
    /// </param>
    /// <returns>The matching bodies.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static IReadOnlyList<TextBody> FindTextBodies(this SlideBase page, string text, bool includePlaceholderPrompts)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(text);
        var found = new List<TextBody>();
        foreach (TextBody body in GetTextBodies(page))
        {
            if (body.GetPlainText().Contains(text, StringComparison.Ordinal))
            {
                found.Add(body);
            }
        }

        if (includePlaceholderPrompts)
        {
            SlideLayout? layout = (page as Slide)?.Layout;
            if (layout is not null)
            {
                AddPrompts(layout, text, found);
            }

            if ((layout ?? page as SlideLayout)?.Master is { } master)
            {
                AddPrompts(master, text, found);
            }
        }

        return found;
    }

    private static void AddPrompts(SlideBase page, string text, List<TextBody> found)
    {
        foreach (ShapeItem item in PresentationTraversal.Shapes(page))
        {
            if (item.Shape is AutoShape { TextBody: { } body } shape
                && shape.PromptText is { } prompt
                && prompt.Contains(text, StringComparison.Ordinal))
            {
                found.Add(body);
            }
        }
    }

    private static void AddTextBodies(SlideBase page, TextBodyQuery query, List<TextBody> bodies)
    {
        foreach (ShapeItem item in PresentationTraversal.Shapes(page))
        {
            switch (item.Shape)
            {
                case AutoShape { TextBody: { } body } shape:
                    if (query.IncludeEmptyPlaceholders || shape.Placeholder is null || body.GetPlainText().AsSpan().ContainsAnyExcept('\n'))
                    {
                        bodies.Add(body);
                    }

                    break;
                case Table table when query.IncludeTableCells:
                    AddCellBodies(table, bodies);
                    break;
                case SmartArtFrame frame when query.IncludeSmartArtNodes:
                    foreach (SmartArtNode node in SmartArtTextScope.Nodes(frame.Diagram, includeHidden: true))
                    {
                        if (node.Point.TextBody is { } text)
                        {
                            bodies.Add(text);
                        }
                    }

                    break;
                default:
                    break;
            }
        }
    }

    private static void AddCellBodies(Table table, List<TextBody> bodies)
    {
        for (int row = 0; row < table.Rows.Count; row++)
        {
            for (int column = 0; column < table.Columns.Count; column++)
            {
                bool mergedAway = table.GetMergeArea(row, column) is { } area && (area.Row != row || area.Column != column);
                if (!mergedAway && table[row, column].TextBody is { } body)
                {
                    bodies.Add(body);
                }
            }
        }
    }
}
