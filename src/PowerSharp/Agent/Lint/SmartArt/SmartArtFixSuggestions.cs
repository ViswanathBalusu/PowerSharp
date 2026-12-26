// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.RichText;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Lint.SmartArt;

/// <summary>The operations that the SmartArt findings suggest (spec 18 section 12.4, FR-SMA-331). Only operations that exist are suggested.</summary>
internal static class SmartArtFixSuggestions
{
    internal static SmartArtLayoutInfo? InfoOf(SmartArtDiagram diagram)
    {
        SmartArtLayout? layout = diagram.Layout;
        return SmartArtLibrary.BuiltIn.Layouts.FirstOrDefault(info => info.Layout == layout);
    }

    // A layout of the same category that holds more nodes: the one that holds the fewest and still enough.
    internal static IReadOnlyList<DeckOperation> RoomierLayout(SmartArtLayoutInfo? current, ElementRef frame, int nodes)
    {
        SmartArtLayoutInfo? better = current is null ? null : SmartArtLibrary.BuiltIn.Layouts
            .Where(info => info.IsAvailable && info.Category == current.Category && info.RecommendedMaxNodes >= nodes)
            .OrderBy(static info => info.RecommendedMaxNodes).ThenBy(static info => (int)info.Layout)
            .FirstOrDefault();
        return better is null ? [] : [LayoutChange(frame, better)];
    }

    // The top-level nodes over as many copies of the slide as they need, each with as many nodes as the layout holds.
    internal static IReadOnlyList<DeckOperation> SplitNodes(LintContext context, SmartArtFrame frame, ElementRef reference, int limit)
    {
        SmartArtNodeSpecJson[][] parts = [.. frame.Diagram.Nodes.Select(SpecOf).Chunk(limit)];
        if (!ElementRef.TryOf(context.Slide, out ElementRef? slide) || frame.Diagram.GetAllNodes().Any(static node => SmartArtTextScope.TextOf(node).Length > SmartArtTargets.MaxText))
        {
            return [];
        }

        string from = slide.ToString();
        string place = reference.ToString();
        var operations = new List<DeckOperation>(parts.Length * 2);

        // Each copy comes directly behind the slide, so the last part is copied first. The nodes of the slide itself go last: the copies are made of all.
        for (int i = parts.Length - 1; i > 0; i--)
        {
            string alias = FormattableString.Invariant($"part{context.Slide.Id}x{frame.Id}x{i + 1}");
            operations.Add(new DuplicateSlideOperation { Slide = from, As = alias });
            operations.Add(new SetSmartArtNodesOperation { Target = "$" + alias + place[from.Length..], Nodes = parts[i] });
        }

        operations.Add(new SetSmartArtNodesOperation { Target = place, Nodes = parts[0] });
        return operations;
    }

    // An empty node leaves; its children, which have text, take its place. An assistant has none on the top level.
    internal static IReadOnlyList<DeckOperation> DeleteEmpty(SmartArtNode node, ElementRef reference)
    {
        if (node.Children.Count == 0)
        {
            return [new DeleteSmartArtNodeOperation { Target = reference.ToString() }];
        }

        return node.Level == 1 && node.Children.Any(static child => child.IsAssistant)
            ? []
            : [new DeleteSmartArtNodeOperation { Target = reference.ToString(), Mode = SmartArtDeleteMode.PromoteChildren }];
    }

    // A layout that shows the levels, of the same category before others; without one, the first hidden node moves up.
    internal static IReadOnlyList<DeckOperation> ShowHidden(SmartArtLayoutInfo? current, ElementRef frame, int topNodes, int levels, SmartArtNode first)
    {
        SmartArtLayoutInfo? better = SmartArtLibrary.BuiltIn.Layouts
            .Where(info => info.IsAvailable && info.Layout != current?.Layout && (info.DisplayedDepth == 0 || info.DisplayedDepth >= levels) && info.RecommendedMaxNodes >= topNodes)
            .OrderBy(info => info.Category == current?.Category ? 0 : 1).ThenBy(static info => (int)info.Layout)
            .FirstOrDefault();
        if (better is not null)
        {
            return [LayoutChange(frame, better)];
        }

        return first.Level > 1 && !(first.Level == 2 && first.IsAssistant)
            ? [new PromoteSmartArtNodeOperation { Target = ElementRef.Of(first).ToString() }]
            : [];
    }

    // The node as it is: the key keeps its formatting.
    private static SmartArtNodeSpecJson SpecOf(SmartArtNode node)
    {
        return new SmartArtNodeSpecJson
        {
            Text = SmartArtTextScope.TextOf(node),
            Id = node.Key.Value,
            IsAssistant = node.IsAssistant ? true : null,
            Children = node.Children.Count == 0 ? null : [.. node.Children.Select(SpecOf)],
        };
    }

    private static SetSmartArtLayoutOperation LayoutChange(ElementRef frame, SmartArtLayoutInfo layout)
    {
        return new SetSmartArtLayoutOperation { Target = frame.ToString(), Layout = layout.Layout.ToString() };
    }
}
