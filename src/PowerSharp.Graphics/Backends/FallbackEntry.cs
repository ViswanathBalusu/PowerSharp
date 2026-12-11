// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// One construct of a display list that needs a capability the backend lacks, with the rule that replaces it (FR-DLS-073).
/// </summary>
/// <remarks>
/// <para>
/// A construct is a command or, for scoped constructs, the command range from its opening to its closing command. When a construct
/// needs several missing capabilities (a layer with a blend mode and an effect stack), the plan has one entry for each, in the order
/// of the <see cref="BackendCapabilities"/> values; the rewriter combines them.
/// </para>
/// <para>
/// <see cref="CommandIndex"/> and <see cref="EndIndex"/> index the command stream that holds the construct: the page, or the sub-list
/// <see cref="SubList"/> when it is not <see langword="null"/>.
/// </para>
/// </remarks>
/// <param name="SubList">The sub-list whose commands hold the construct, or <see langword="null"/> when the page itself holds it.</param>
/// <param name="CommandIndex">The index of the command, or of the opening command of a scope, in the command stream.</param>
/// <param name="EndIndex">The index of the closing command of a scope; the same as <paramref name="CommandIndex"/> for a single command.</param>
/// <param name="Capability">The one missing capability the construct needs.</param>
/// <param name="Rule">
/// The fallback of spec 03 section 5.2 for <paramref name="Capability"/>, which is <see cref="FallbackPlanner.RuleFor"/> except for
/// <see cref="BackendCapabilities.CompositeOperators"/> of a layer that no isolated group holds: that entry has
/// <see cref="FallbackRule.BackdropIsland"/>.
/// </param>
public readonly record struct FallbackEntry(SubListId? SubList, int CommandIndex, int EndIndex, BackendCapabilities Capability, FallbackRule Rule)
{
    /// <summary>Gets a value that tells whether the construct is a scope of several commands rather than a single command.</summary>
    public bool IsScope => EndIndex != CommandIndex;

    /// <summary>Formats the location, capability and rule with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>Effects at 3..7: LayerIsland</c> or <c>Links at sub-list 2, 4: Ignore</c>.</returns>
    public override string ToString()
    {
        string where = SubList is { } sub
            ? string.Create(CultureInfo.InvariantCulture, $"sub-list {sub.Index}, ")
            : string.Empty;
        string range = IsScope
            ? string.Create(CultureInfo.InvariantCulture, $"{CommandIndex}..{EndIndex}")
            : CommandIndex.ToString(CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture, $"{Capability} at {where}{range}: {Rule}");
    }

    // The order of a plan: page entries first, then sub-lists by ID, each by command index and then by capability value.
    internal static int Compare(FallbackEntry left, FallbackEntry right)
    {
        int byScope = (left.SubList?.Index ?? -1).CompareTo(right.SubList?.Index ?? -1);
        if (byScope != 0)
        {
            return byScope;
        }

        int byIndex = left.CommandIndex.CompareTo(right.CommandIndex);
        return byIndex != 0 ? byIndex : ((int)left.Capability).CompareTo((int)right.Capability);
    }
}
