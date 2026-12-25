// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace PowerSharp.SmartArt;

/// <summary>What the recommendation knows of a layout beyond its public metadata (spec 18 section 6.13).</summary>
/// <param name="TextCapacity">The longest node text that the layout takes at its default frame size; <see langword="null"/> when it was not measured.</param>
/// <param name="PrimaryClass">The class of tree that the layout is made for: <c>flat</c>, <c>twoLevel</c>, <c>deep</c> or <c>organization</c>.</param>
/// <param name="SupportedClasses">The other classes of trees that the layout takes.</param>
internal sealed record LayoutTraits(int? TextCapacity, string PrimaryClass, IReadOnlyList<string> SupportedClasses)
{
    // Beside the public record, whose equality is that of its public values.
    internal static readonly ConditionalWeakTable<SmartArtLayoutInfo, LayoutTraits> Table = [];

    private static readonly LayoutTraits s_custom = new(null, "flat", ["twoLevel", "deep"]);

    /// <summary>Gets the traits of a layout; those of a flat list that takes deeper trees for a custom one.</summary>
    internal static LayoutTraits Of(SmartArtLayoutInfo info)
    {
        return Table.TryGetValue(info, out LayoutTraits? traits) ? traits : s_custom;
    }
}
