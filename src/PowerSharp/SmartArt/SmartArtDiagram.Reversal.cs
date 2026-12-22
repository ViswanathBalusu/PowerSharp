// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>The direction of the diagram, its layout variable <c>dir</c> (FR-SMA-004).</summary>
public sealed partial class SmartArtDiagram
{
    private const string ReversedToken = "rev";

    /// <summary>
    /// Gets a value indicating whether the diagram runs from right to left: whether the presentation point of the diagram, or without one the layout
    /// definition, declares the layout variable <c>dir</c> as <c>rev</c>.
    /// </summary>
    public bool IsReversed => FindPresentationRoot()?.PropertySet?.LayoutVariables is { } stored
        ? stored.Find(DirectionName)?.Value?.Trim() == ReversedToken
        : RootVariables?.Direction == LayoutDirection.Reversed;

    private static string DirectionName => VariableResolver.NameOf(LayoutVariableKind.Direction);

    private LayoutVariables? RootVariables => Definitions?.Layout?.Root.Children.OfType<VariableListElement>().LastOrDefault()?.Variables;

    /// <summary>Makes the diagram run from right to left, or from left to right. The call records one change and makes the cached drawing stale; it does nothing when the diagram runs that way.</summary>
    /// <param name="reversed">Whether the diagram runs from right to left.</param>
    /// <exception cref="InvalidOperationException">
    /// The diagram has no presentation points and they cannot be built: its layout definition cannot be read or is too large, or its frame is not part of a presentation.
    /// </exception>
    public void SetReversed(bool reversed)
    {
        if (reversed == IsReversed)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(this);
        if (FindPresentationRoot() is null)
        {
            _ = RebuildPresentation();
        }

        PointPropertySet set = FindPresentationRoot()?.PropertySet
            ?? throw new InvalidOperationException("The diagram has no presentation points to keep the direction, and its layout definition gives none.");

        // The variables of a point replace those of its layout node, so a new list starts with these.
        PointLayoutVariables variables = set.LayoutVariables ??= VariableResolver.ToPoint(RootVariables ?? new LayoutVariables());
        string? value = reversed ? ReversedToken : null;
        if (variables.Find(DirectionName) is { } direction)
        {
            direction.Value = value;
        }
        else
        {
            variables.Insert(new PointLayoutVariable(DirectionName, value));
        }

        // The conditions of the definition can read the direction.
        Data.OnIndexedChanging();
        MarkStale(SmartArtStaleReason.Reversal);
    }

    // The presentation point of the document point that no other presentation point holds.
    private SmartArtPoint? FindPresentationRoot()
    {
        return Data.Tree.Document is { } document
            ? Data.GetPresentationPoints(document.ModelId).FirstOrDefault(
                point => !Data.GetConnectionsTo(point.ModelId).Any(static connection => connection.Type == ConnectionType.PresentationParentOf))
            : null;
    }
}
