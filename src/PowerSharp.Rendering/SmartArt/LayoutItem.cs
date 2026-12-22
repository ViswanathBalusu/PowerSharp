// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>A presentation instance during one layout, with the size that its parent gave it.</summary>
internal sealed class LayoutItem
{
    private readonly List<LayoutItem> _children = [];

    private LayoutItem(PresentationInstance instance, LayoutItem? parent, int index)
    {
        Instance = instance;
        Parent = parent;
        Index = index;
        Depth = parent is null ? 0 : parent.Depth + 1;
        foreach (Rule rule in instance.Rules)
        {
            if (rule.For == ConstraintRelationship.Self && (rule.Value > 0 || rule.Factor > 0))
            {
                GrowsHigher |= rule.Type == ConstraintType.Height;
                GrowsWider |= rule.Type == ConstraintType.Width;
            }
        }
    }

    internal PresentationInstance Instance { get; }

    internal LayoutItem? Parent { get; }

    internal IReadOnlyList<LayoutItem> Children => _children;

    /// <summary>Gets the position in the presentation tree.</summary>
    internal int Index { get; }

    internal int Depth { get; }

    internal string Name => Instance.LayoutNode.Name;

    internal AlgorithmType Algorithm => Instance.Algorithm?.Type ?? AlgorithmType.Composite;

    internal PointCustomPlacement? Custom => Instance.Existing?.PropertySet?.CustomPlacement;

    /// <summary>Gets a value indicating whether a rule of the item itself can make it higher.</summary>
    internal bool GrowsHigher { get; }

    /// <summary>Gets a value indicating whether a rule of the item itself can make it wider.</summary>
    internal bool GrowsWider { get; }

    /// <summary>Gets a value indicating whether the size of the item or of something in it follows its text.</summary>
    internal bool FollowsText { get; private set; }

    /// <summary>Gets or sets the size that the parent gave, while the item is laid out; NaN means none.</summary>
    internal double GivenWidth { get; set; } = double.NaN;

    /// <summary>Gets or sets the height that the parent gave.</summary>
    internal double GivenHeight { get; set; } = double.NaN;

    /// <summary>Gets the algorithm, or an empty one when the layout node has none.</summary>
    internal AlgorithmElement Parameters => Instance.Algorithm ?? s_none;

    private static readonly AlgorithmElement s_none = new();

    /// <summary>Builds the items of a presentation tree.</summary>
    internal static LayoutItem Create(PresentationInstance root)
    {
        int index = 0;
        var first = new LayoutItem(root, null, index++);
        var pending = new Stack<LayoutItem>();
        var all = new List<LayoutItem>();
        pending.Push(first);
        while (pending.TryPop(out LayoutItem? item))
        {
            all.Add(item);
            foreach (PresentationInstance child in item.Instance.Children)
            {
                item._children.Add(new LayoutItem(child, item, index++));
            }

            for (int i = item._children.Count - 1; i >= 0; i--)
            {
                pending.Push(item._children[i]);
            }
        }

        // Children come after their parent, so the way back meets them first.
        for (int i = all.Count - 1; i >= 0; i--)
        {
            LayoutItem item = all[i];
            item.FollowsText |= item.GrowsHigher || item.GrowsWider;
            if (item.FollowsText && item.Parent is { } parent)
            {
                parent.FollowsText = true;
            }
        }

        return first;
    }

    /// <summary>Enumerates the items below this one, in the order of the presentation tree.</summary>
    internal IEnumerable<LayoutItem> Descendants()
    {
        var pending = new Stack<LayoutItem>();
        LayoutItem? item = this;
        do
        {
            if (item != this)
            {
                yield return item;
            }

            for (int i = item._children.Count - 1; i >= 0; i--)
            {
                pending.Push(item._children[i]);
            }
        }
        while (pending.TryPop(out item));
    }

    /// <summary>Enumerates this item and those below it.</summary>
    internal IEnumerable<LayoutItem> SelfAndDescendants()
    {
        yield return this;
        foreach (LayoutItem item in Descendants())
        {
            yield return item;
        }
    }
}
