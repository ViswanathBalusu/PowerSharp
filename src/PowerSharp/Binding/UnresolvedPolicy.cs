// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Binding;

/// <summary>What binding does with a path that has no value in the data (FR-ENH-050).</summary>
/// <remarks>
/// JSON <c>null</c> is a value: it gives an empty text and an empty list. The condition of an <c>#if</c> block or of <c>bind:if</c> needs no value either; a missing path
/// is false there.
/// </remarks>
public enum UnresolvedPolicy
{
    /// <summary>The tag, the block or the marker stays as it is written.</summary>
    Keep,

    /// <summary>The tag or the block is removed, as if the value were empty. A picture or chart without data is removed.</summary>
    Blank,

    /// <summary>Binding fails with <c>PSA4003</c>, which names every path without a value and where it is.</summary>
    Error,
}
