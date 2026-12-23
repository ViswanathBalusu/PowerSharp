// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <content>Layout recommendation (spec 18 section 6.13).</content>
public sealed partial class SmartArtLibrary
{
    /// <summary>
    /// Ranks the available layouts for a node tree by its shape (FR-SMA-260, FR-SMA-261): 50 points for the number of top-level nodes, 30 for the length of the
    /// texts and 20 for the depth. Equal scores are ordered by the priority of the layouts and then by their names. Layouts that would hide nodes, have no place
    /// for the assistants of the tree or differ in having pictures are left out; when none is left, those that hide the fewest nodes are returned.
    /// </summary>
    /// <param name="nodes">The nodes of the top level. A tree of specs has no pictures.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <returns>The best first; empty when the library has no available layout of the category.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="nodes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A node is <see langword="null"/>, or there are more nodes than a diagram may have.</exception>
    public IReadOnlyList<LayoutRecommendation> RecommendLayouts(IReadOnlyList<SmartArtNodeSpec> nodes, LayoutRecommendationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        return LayoutRecommender.Recommend(this, LayoutRecommender.FeaturesOf(nodes), options ?? new LayoutRecommendationOptions());
    }
}

/// <summary>The scores of spec 18 section 6.13.</summary>
internal static class LayoutRecommender
{
    /// <summary>What the scores look at.</summary>
    /// <param name="Levels">The level of every node, from 1.</param>
    /// <param name="Top">The number of top-level nodes.</param>
    /// <param name="Longest">The longest text in characters.</param>
    /// <param name="HasAssistants">Whether a node is an assistant.</param>
    /// <param name="HasPictures">Whether a node has a picture.</param>
    internal sealed record Features(IReadOnlyList<int> Levels, int Top, int Longest, bool HasAssistants, bool HasPictures)
    {
        internal int Depth => Levels.Count == 0 ? 0 : Levels.Max();

        internal string Class => HasAssistants ? "organization" : Depth <= 1 ? "flat" : Depth == 2 ? "twoLevel" : "deep";
    }

    internal static Features FeaturesOf(IReadOnlyList<SmartArtNodeSpec> nodes)
    {
        long limit = ResourceLimits.Server.MaxSmartArtNodes;
        var levels = new List<int>();
        int longest = 0;
        bool assistants = false;
        var pending = new Stack<(IReadOnlyList<SmartArtNodeSpec> Specs, int Level)>();
        pending.Push((nodes, 1));
        while (pending.TryPop(out (IReadOnlyList<SmartArtNodeSpec> Specs, int Level) next))
        {
            foreach (SmartArtNodeSpec? spec in next.Specs)
            {
                if (spec is null)
                {
                    throw new ArgumentException("A node must not be null.", nameof(nodes));
                }

                // Also the end of a list that holds itself.
                if (levels.Count == limit)
                {
                    throw new ArgumentException(FormattableString.Invariant($"A diagram can have at most {limit} nodes."), nameof(nodes));
                }

                levels.Add(next.Level);
                longest = Math.Max(longest, spec.Text?.Length ?? 0);
                assistants |= spec.IsAssistant;
                if (spec.Children is { Count: > 0 } children)
                {
                    pending.Push((children, next.Level + 1));
                }
            }
        }

        return new Features(levels, nodes.Count, longest, assistants, false);
    }

    // Every node is content, hidden ones too: another layout can show them.
    internal static Features FeaturesOf(SmartArtDiagram diagram)
    {
        IReadOnlyList<SmartArtNode> nodes = diagram.GetAllNodes();
        return new Features(
            [.. nodes.Select(static node => node.Level)],
            diagram.Nodes.Count,
            nodes.Count == 0 ? 0 : nodes.Max(static node => SmartArtTextScope.TextOf(node).Length),
            nodes.Any(static node => node.IsAssistant),
            nodes.Any(static node => node.Picture is not null));
    }

    internal static LayoutRecommendation First(IReadOnlyList<LayoutRecommendation> ranked, LayoutRecommendationOptions options)
    {
        return ranked.Count > 0 ? ranked[0] : SmartArtLibraryEntries.Refuse<LayoutRecommendation>("of a layout of the category " + options.Category);
    }

    internal static IReadOnlyList<LayoutRecommendation> Recommend(SmartArtLibrary library, Features features, LayoutRecommendationOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxResults, nameof(options));
        SmartArtLayoutInfo[] candidates = [.. library.Layouts.Where(info => info.IsAvailable && (options.Category is not { } category || info.Category == category))];
        SmartArtLayoutInfo[] qualified = [.. candidates.Where(info =>
            (!features.HasAssistants || info.SupportsAssistants)
            && info.PictureShapes > 0 == features.HasPictures
            && (options.AllowHiddenNodes || Hidden(info, features) == 0))];
        if (qualified.Length == 0 && candidates.Length > 0)
        {
            int fewest = candidates.Min(info => Hidden(info, features));
            qualified = [.. candidates.Where(info => Hidden(info, features) == fewest)];
        }

        return [.. qualified
            .Select(info => (Info: info, Result: Score(info, features)))
            .OrderByDescending(static entry => entry.Result.Score)
            .ThenBy(static entry => entry.Info.Priority, StringComparer.Ordinal)
            .ThenBy(static entry => entry.Info.Layout.ToString(), StringComparer.Ordinal)
            .Take(options.MaxResults)
            .Select(static entry => entry.Result)];
    }

    private static int Hidden(SmartArtLayoutInfo info, Features features)
    {
        return info.DisplayedDepth == 0 ? 0 : features.Levels.Count(level => level > info.DisplayedDepth);
    }

    private static LayoutRecommendation Score(SmartArtLayoutInfo info, Features features)
    {
        var reasons = new List<string>(4);
        int top = features.Top;
        int max = info.RecommendedMaxNodes;
        double capacity = top <= max ? 1 : Math.Max(0, 1 - ((double)(top - max) / max));
        string nodes = top == 1 ? " top-level node " : " top-level nodes ";
        reasons.Add(top <= max
            ? Text($"{top}{nodes}within the recommended {max}")
            : Text($"{top}{nodes}exceed the recommended {max}"));

        double text = 1;
        if (LayoutTraits.Of(info).TextCapacity is not { } room)
        {
            reasons.Add("the text capacity of the layout was not measured");
        }
        else
        {
            text = features.Longest == 0 ? 1 : Math.Min(1, (double)room / features.Longest);
            reasons.Add(features.Longest <= room
                ? Text($"the longest text of {features.Longest} characters fits the capacity of {room}")
                : Text($"the longest text of {features.Longest} characters exceeds the capacity of {room}"));
        }

        bool isPrimary = LayoutTraits.Of(info).PrimaryClass == features.Class;
        bool isSupported = LayoutTraits.Of(info).SupportedClasses.Contains(features.Class, StringComparer.Ordinal);
        double structure = isPrimary ? 1 : isSupported ? 0.5 : 0;
        string verb = isPrimary ? "made for" : isSupported ? "also takes" : "not made for";
        reasons.Add(Text($"{verb} a {Name(features.Class)} tree; tree depth is {features.Depth}"));

        int hidden = Hidden(info, features);
        if (hidden > 0)
        {
            reasons.Add(Text($"hides {hidden} nodes: shows {info.DisplayedDepth} levels; tree depth is {features.Depth}"));
        }

        if (features.HasAssistants && !info.SupportsAssistants)
        {
            reasons.Add("has no place for assistants");
        }

        if (info.PictureShapes > 0 != features.HasPictures)
        {
            reasons.Add(features.HasPictures ? "has no picture shapes for the pictures of the tree" : "has picture shapes but the tree has no picture");
        }

        return new LayoutRecommendation(info.Layout, Math.Round((50 * capacity) + (30 * text) + (20 * structure), 4, MidpointRounding.ToEven), hidden, reasons.AsReadOnly());
    }

    private static string Name(string treeClass)
    {
        return treeClass switch { "twoLevel" => "two-level", "organization" => "organization", _ => treeClass };
    }

    private static string Text(FormattableString value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
