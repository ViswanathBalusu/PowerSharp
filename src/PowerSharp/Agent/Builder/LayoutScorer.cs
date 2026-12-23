// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.AgentInterface.Builder;

/// <summary>What a piece of an outline slide needs a placeholder for.</summary>
internal enum PieceRole
{
    Title,
    Subtitle,
    Heading,
    Text,
    Picture,
    Table,
    Chart,
}

/// <summary>A piece that wants a placeholder: its role, the length of each paragraph, and whether it can go into another piece instead.</summary>
internal readonly record struct LayoutNeed(PieceRole Role, IReadOnlyList<int> Lengths, bool IsOptional = false);

/// <summary>A layout with the placeholder of each need, or <see langword="null"/> where it has none.</summary>
internal sealed record LayoutChoice(int Index, TemplateLayout Layout, int?[] Slots, LayoutScore Score, bool HoldsAll);

/// <summary>Ranks the layouts of a template for a slide (FR-AIX-181).</summary>
/// <remarks>
/// <para>The first difference decides:</para>
/// <list type="number">
/// <item>A layout that has a placeholder for every piece comes before one that has not, so that no content is lost.</item>
/// <item>A layout with vertical text comes after the others: it is for East Asian text, and an outline cannot ask for it.</item>
/// <item><b>Hint match:</b> the hint of the layout is the kind of the slide. A closing slide that has only a title and a subtitle takes the layout of the title slide.</item>
/// <item><b>Role coverage:</b> the pieces that got a placeholder, divided by all pieces and the placeholders that stay empty.</item>
/// <item><b>Capacity fit:</b> the smallest share of its lines that a text gets, 1 when all fit. A paragraph fills whole lines.</item>
/// <item>The order of the layouts in the template.</item>
/// </list>
/// <para>
/// The pieces choose in outline order; when one that needs a placeholder gets none, the ones that need one choose before the optional ones. Text takes a content placeholder before a text placeholder and a
/// subtitle; a picture, a table and a chart take their own placeholder before a content placeholder. In a comparison
/// layout the text placeholders are for the headings. Date, footer, slide number and header do not count.
/// </para>
/// </remarks>
internal static class LayoutScorer
{
    /// <summary>Returns the layouts, the best one first.</summary>
    internal static List<LayoutChoice> Rank(TemplateView template, SlideKind kind, IReadOnlyList<LayoutNeed> needs)
    {
        // The hint "closing" is only a guess for layouts that have nothing but a title.
        if (kind == SlideKind.Closing && needs.All(static need => need.Role is PieceRole.Title or PieceRole.Subtitle) && template.Layouts.Any(static layout => layout.Hint == SlideKind.Title))
        {
            kind = SlideKind.Title;
        }

        return
        [
            .. template.Layouts
                .Select((layout, index) => Score(layout, index, kind, needs))
                .OrderByDescending(static choice => choice.HoldsAll)
                .ThenBy(static choice => choice.Layout.Type is SlideLayoutType.VerticalText or SlideLayoutType.VerticalTitleAndText or SlideLayoutType.VerticalTitleAndTextOverChart or SlideLayoutType.ClipArtAndVerticalText)
                .ThenByDescending(static choice => choice.Score.HintMatch)
                .ThenByDescending(static choice => choice.Score.Coverage)
                .ThenByDescending(static choice => choice.Score.CapacityFit)
                .ThenBy(static choice => choice.Index),
        ];
    }

    /// <summary>Tells whether a placeholder is for content.</summary>
    internal static bool IsContent(PlaceholderType role)
    {
        return role is not (PlaceholderType.DateTime or PlaceholderType.Footer or PlaceholderType.SlideNumber or PlaceholderType.Header or PlaceholderType.SlideImage);
    }

    private static LayoutChoice Score(TemplateLayout layout, int index, SlideKind kind, IReadOnlyList<LayoutNeed> needs)
    {
        int[] inOrder = [.. Enumerable.Range(0, needs.Count)];
        (int?[] slots, int spare) = Assign(layout, needs, inOrder);
        if (!HoldsAll(slots))
        {
            (slots, spare) = Assign(layout, needs, [.. inOrder.OrderBy(i => needs[i].IsOptional)]);
        }

        double fit = 1;
        for (int i = 0; i < needs.Count; i++)
        {
            if (slots[i] is { } slot && layout.Placeholders[slot] is { CapacityCharacters: { } characters, CapacityLines: { } lines } && needs[i].Lengths.Count > 0)
            {
                double perLine = Math.Max(1, lines == 0 ? 1 : (double)characters / lines);
                double needed = needs[i].Lengths.Sum(length => Math.Max(1, Math.Ceiling(length / perLine)));
                fit = Math.Min(fit, lines / needed);
            }
        }

        int placed = slots.Count(static slot => slot is not null);
        int all = needs.Count + spare;
        var score = new LayoutScore
        {
            Layout = layout.Ref,
            Name = layout.Name,
            HintMatch = layout.Hint == kind,
            Coverage = Math.Round(all == 0 ? 1 : (double)placed / all, 3),
            CapacityFit = Math.Round(fit, 3),
        };
        return new LayoutChoice(index, layout, slots, score, HoldsAll(slots));

        bool HoldsAll(int?[] assigned)
        {
            return Enumerable.Range(0, needs.Count).All(i => assigned[i] is not null || needs[i].IsOptional);
        }
    }

    // Each piece takes the best free placeholder, the first of equals.
    private static (int?[] Slots, int Spare) Assign(TemplateLayout layout, IReadOnlyList<LayoutNeed> needs, int[] order)
    {
        int?[] slots = new int?[needs.Count];
        var free = Enumerable.Range(0, layout.Placeholders.Count).Where(i => IsContent(layout.Placeholders[i].Role) && layout.Placeholders[i].Bounds is not null).ToList();
        foreach (int i in order)
        {
            int best = -1;
            int bestRank = int.MaxValue;
            foreach (int slot in free)
            {
                PlaceholderType role = layout.Placeholders[slot].Role;
                int rank = role == PlaceholderType.Body && needs[i].Role == PieceRole.Text && layout.Hint == SlideKind.Comparison ? int.MaxValue : RankOf(needs[i].Role, role);
                if (rank < bestRank)
                {
                    (best, bestRank) = (slot, rank);
                }
            }

            if (best >= 0)
            {
                slots[i] = best;
                _ = free.Remove(best);
            }
        }

        return (slots, free.Count);
    }

    // The smaller, the better; the largest value means that the placeholder cannot take the piece.
    private static int RankOf(PieceRole piece, PlaceholderType slot)
    {
        return (piece, slot) switch
        {
            (PieceRole.Title, PlaceholderType.Title or PlaceholderType.CenteredTitle) => 0,
            (PieceRole.Subtitle, PlaceholderType.Subtitle) => 0,
            (PieceRole.Subtitle, PlaceholderType.Body) => 1,
            (PieceRole.Heading, PlaceholderType.Body) => 0,
            (PieceRole.Text, PlaceholderType.Object) => 0,
            (PieceRole.Text, PlaceholderType.Body) => 1,
            (PieceRole.Text, PlaceholderType.Subtitle) => 2,
            (PieceRole.Picture, PlaceholderType.Picture) => 0,
            (PieceRole.Picture, PlaceholderType.Object) => 1,
            (PieceRole.Table, PlaceholderType.Table) => 0,
            (PieceRole.Table, PlaceholderType.Object) => 1,
            (PieceRole.Chart, PlaceholderType.Chart) => 0,
            (PieceRole.Chart, PlaceholderType.Object) => 1,
            _ => int.MaxValue,
        };
    }
}
