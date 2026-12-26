// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// One entry of the <c>math</c> array of a paragraph (spec 19 section 12.1, FR-MTH-400): at <c>Content</c> the ref, the range of the agent
/// text, the LaTeX and whether it is display math; at <c>Style</c> also the math font, size, color and, for display math, the justification;
/// at <c>Full</c> also the number of structures of each kind and the number of nodes that are preserved as read.
/// </summary>
internal static class MathViewBuilder
{
    internal static DeckViewValue Describe(MathItem math, DeckViewNodeBuilder builder, ElementRef reference, int start, int end)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>(10)
        {
            new("ref", DeckViewValue.FromRef(reference)),
            new("range", ContentContributor.Range(start, end)),
            new("latex", DeckViewValue.FromText(math.ToLatex())),
            new("display", DeckViewValue.FromBoolean(math.IsDisplay)),
        };
        if (builder.Options.UnicodeMath)
        {
            members.Add(new("unicodeMath", DeckViewValue.FromText(math.ToUnicodeMath())));
        }

        if (builder.Detail >= DetailLevel.Style && math.Owner is Paragraph paragraph && LayoutContributor.PageOf(paragraph) is { } page)
        {
            AddStyle(members, math, paragraph, page.GetEffectiveTheme());
        }

        if (builder.Detail >= DetailLevel.Full)
        {
            AddStructure(members, math);
        }

        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    // What the first run of the equation declares; where it declares nothing, the text before it in the paragraph decides, as in the layout.
    private static void AddStyle(List<KeyValuePair<string, DeckViewValue>> members, MathItem math, Paragraph paragraph, EffectiveTheme theme)
    {
        EffectiveRunProperties? surrounding = null;
        foreach (InlineItem item in paragraph.Items)
        {
            if (ReferenceEquals(item, math))
            {
                break;
            }

            surrounding = item is Run run && run.Text.Length > 0 ? run.GetEffective() : surrounding;
        }

        surrounding ??= paragraph.GetEffective().DefaultRun;
        RunProperties? declared = FirstRun(math.Content)?.DeclaredDrawingProperties;
        string? typeface = declared?.Latin?.Typeface;
        members.Add(new("font", DeckViewValue.FromText(string.IsNullOrEmpty(typeface) || typeface[0] == '+' ? MathDefaults.MathFont : typeface)));
        members.Add(new("size", DeckViewValue.FromNumber((declared?.Size ?? surrounding.Size).ToPoints())));
        if ((declared?.Fill ?? surrounding.Fill) is SolidFill solid)
        {
            members.Add(new("color", ValueRendering.ColorOf(solid.Color, theme)));
        }

        if (math.Content is MathParagraph display)
        {
            members.Add(new("justification", DeckViewValue.FromToken(JsonNamingPolicy.CamelCase.ConvertName((display.Justification ?? MathJustification.CenterGroup).ToString()))));
        }
    }

    internal static MathRun? FirstRun(MathContent content)
    {
        foreach (MathNode node in Walk(content))
        {
            if (node is MathRun run)
            {
                return run;
            }
        }

        return null;
    }

    private static void AddStructure(List<KeyValuePair<string, DeckViewValue>> members, MathItem math)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int preserved = 0;
        foreach (MathNode node in Walk(math.Content))
        {
            if (node is PreservedMathNode)
            {
                preserved++;
            }
            else if (node is not MathRun)
            {
                // MathFraction is "fraction": the kind without the common prefix.
                string kind = JsonNamingPolicy.CamelCase.ConvertName(node.GetType().Name["Math".Length..]);
                counts[kind] = counts.GetValueOrDefault(kind) + 1;
            }
        }

        if (counts.Count > 0)
        {
            members.Add(new("structures", DeckViewValue.FromObject(new DeckViewObject(
                [.. counts.Select(static count => new KeyValuePair<string, DeckViewValue>(count.Key, DeckViewValue.FromInteger(count.Value)))]))));
        }

        if (preserved > 0)
        {
            members.Add(new("preserved", DeckViewValue.FromInteger(preserved)));
        }
    }

    // All nodes in document order, without recursion.
    internal static IEnumerable<MathNode> Walk(MathContent content)
    {
        var pending = new Stack<MathNode>();
        var arguments = new List<MathArgument>();
        IReadOnlyList<MathZone> zones = content is MathParagraph paragraph ? paragraph.Zones : [(MathZone)content];
        foreach (MathZone zone in zones)
        {
            Push(pending, zone.Nodes);
            while (pending.TryPop(out MathNode? node))
            {
                yield return node;
                arguments.Clear();
                node.CollectArguments(arguments);
                for (int i = arguments.Count - 1; i >= 0; i--)
                {
                    Push(pending, arguments[i].Nodes);
                }
            }
        }
    }

    private static void Push(Stack<MathNode> pending, IReadOnlyList<MathNode> nodes)
    {
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            pending.Push(nodes[i]);
        }
    }
}
