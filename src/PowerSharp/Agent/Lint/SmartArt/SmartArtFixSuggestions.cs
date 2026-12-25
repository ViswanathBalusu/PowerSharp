// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.SmartArt;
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

    private static SetSmartArtLayoutOperation LayoutChange(ElementRef frame, SmartArtLayoutInfo layout)
    {
        return new SetSmartArtLayoutOperation { Target = frame.ToString(), Layout = layout.Layout.ToString() };
    }
}
