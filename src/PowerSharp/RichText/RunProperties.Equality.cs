// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

// The comparison that lets inserted text join a run beside it (spec 11 section 6.6.2).
public sealed partial class RunProperties
{
    private static readonly RunPropertiesComparer s_joinComparer =
        RunPropertiesComparer.Ignoring([nameof(Dirty), nameof(SpellingError)]);

    private static readonly RunPropertiesComparer s_joinBookmarkComparer =
        RunPropertiesComparer.Ignoring([nameof(Dirty), nameof(SpellingError), nameof(Bookmark)]);

    /// <summary>
    /// Tells whether text with these properties and text with <paramref name="other"/> can be one run: every declared value and the preserved
    /// content are equal (spec 11 section 6.7, <see cref="RunPropertiesComparer"/>). Hyperlinks are compared by target and action (FR-TXT-193).
    /// The proofing marks <c>dirty</c> and <c>err</c> do not count, because an edit removes them (FR-TXT-212).
    /// </summary>
    /// <param name="other">The other properties.</param>
    /// <param name="ignoreBookmark"><see langword="true"/> to leave out <see cref="Bookmark"/>, which stays on one of the runs.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    internal bool DeclaresSameAs(RunProperties other, bool ignoreBookmark = false)
    {
        ArgumentNullException.ThrowIfNull(other);
        return (ignoreBookmark ? s_joinBookmarkComparer : s_joinComparer).Equals(this, other);
    }
}
