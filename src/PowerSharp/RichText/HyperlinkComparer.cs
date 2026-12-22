// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.RichText;

/// <summary>
/// Equality of the hyperlinks of text (spec 11 FR-TXT-193). A <see cref="Hyperlink"/> holds its resolved target (URL, slide, custom
/// show, path) and its action properties and never a relationship ID, so two links are equal exactly when their values are.
/// </summary>
internal sealed class HyperlinkComparer : IEqualityComparer<Hyperlink?>
{
    /// <summary>Gets the comparer.</summary>
    internal static HyperlinkComparer Instance { get; } = new();

    /// <inheritdoc/>
    public bool Equals(Hyperlink? x, Hyperlink? y)
    {
        return x is null ? y is null : x.Equals(y);
    }

    /// <inheritdoc/>
    public int GetHashCode([DisallowNull] Hyperlink obj)
    {
        return obj.GetHashCode();
    }
}
