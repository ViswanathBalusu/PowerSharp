// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Themes;

/// <summary>
/// A color variant of a theme (<c>a:extraClrScheme</c>, ECMA-376 part 1 section 20.1.6.5, spec 08 sections 3.3 and 4.5, FR-THM-082):
/// a full <see cref="ColorScheme"/> that an editor offers as an alternative to the theme's own colors.
/// </summary>
/// <remarks>
/// <para>
/// The variant owns its color scheme for its whole life (<see cref="Colors"/> is never <see langword="null"/> and never replaced), and
/// <see cref="Name"/> is the name of that scheme. Spec 08 also gives a variant an optional color map (<c>a:clrMap</c> inside
/// <c>a:extraClrScheme</c>), which is <see cref="Map"/>.
/// </para>
/// </remarks>
public sealed class ExtraColorScheme : ModelNode
{
    private readonly ColorScheme _colors;
    private ColorMap? _map;

    internal ExtraColorScheme(ColorScheme colors)
    {
        _colors = Adopt(colors);
    }

    /// <summary>Gets the colors of the variant (<c>a:clrScheme</c>): twelve slot colors, always present.</summary>
    public ColorScheme Colors => _colors;

    /// <summary>Gets the color map that goes with the variant (<c>a:clrMap</c>), or <see langword="null"/> when it has none.</summary>
    public ColorMap? Map => _map;

    /// <summary>Gets the name of the variant, which is the name of its color scheme (<see cref="ColorScheme.Name"/>).</summary>
    public string Name => _colors.Name;

    /// <inheritdoc/>
    // The map is set while the variant is built (by Add, Clone and the reader) and does not change afterwards.
    internal void SetMap(ColorMap map)
    {
        _map = Adopt(map);
    }

    internal override string DiagnosticName => "ExtraColorScheme '" + _colors?.Name + "'";

    /// <summary>
    /// Creates a detached variant with a deep copy of the colors and the same preserved content (FR-THM-002).
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    internal ExtraColorScheme Clone()
    {
        var copy = new ExtraColorScheme(_colors.Clone());
        if (_map is not null)
        {
            copy.SetMap(_map.Clone());
        }

        ThemeCloning.CopyPreserved(this, copy);
        return copy;
    }
}

/// <summary>
/// The color variants of a theme (<c>a:extraClrSchemeLst</c>, <see cref="Theme.ExtraColorSchemes"/>), in file order (spec 08 section
/// 4.5, FR-THM-082): addable, removable and findable by name.
/// </summary>
/// <remarks>
/// <para>
/// The collection is owned by its theme; the variants it holds have the theme as their parent. Names are not required to be unique
/// (a file may repeat one); <see cref="FindByName"/> answers with the first match, compared ordinally.
/// </para>
/// <para>
/// The number of variants is limited by <c>MaxExtraColorSchemes</c> (256 unless the reader of a file was given another limit);
/// adding one beyond it throws <see cref="ResourceLimitExceededException"/>. Editing the collection clears
/// <see cref="Theme.Family"/>, like every edit of a theme.
/// </para>
/// </remarks>
public sealed class ExtraColorSchemeCollection : ModelCollection<ExtraColorScheme>
{
    private static readonly long s_defaultMaxCount = new ResourceLimits().MaxExtraColorSchemes;

    internal ExtraColorSchemeCollection(Theme owner)
        : base(owner)
    {
        MaxCount = s_defaultMaxCount;
    }

    /// <summary>Gets or sets the most variants the collection may hold (<c>MaxExtraColorSchemes</c>); the readers set it from the limits of the load.</summary>
    internal long MaxCount { get; set; }

    /// <summary>
    /// Appends a variant that holds a copy of <paramref name="colors"/>, so that the scheme the caller passes stays the caller's and a
    /// scheme that another node owns (for example <see cref="Theme.Colors"/>) can be passed too (FR-THM-082).
    /// </summary>
    /// <param name="colors">The color scheme of the variant; its name becomes the name of the variant.</param>
    /// <param name="map">The color map that goes with the variant, or <see langword="null"/>; the variant holds a copy.</param>
    /// <returns>The new variant.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="colors"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection already holds the most variants it may. Nothing changes.</exception>
    public ExtraColorScheme Add(ColorScheme colors, ColorMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(colors);
        ThemeEdits.EnsureRoom((ModelNode)Owner, LimitIds.MaxExtraColorSchemes, MaxCount, Count);
        var variant = new ExtraColorScheme(colors.Clone());
        if (map is not null)
        {
            variant.SetMap(map.Clone());
        }

        AttachLast(variant);
        ThemeEdits.Note(variant);
        return variant;
    }

    /// <summary>Removes <paramref name="scheme"/>, which stays valid as a detached variant.</summary>
    /// <param name="scheme">The variant to remove.</param>
    /// <returns><see langword="true"/> when the variant was removed; <see langword="false"/> when it is not in this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scheme"/> is <see langword="null"/>.</exception>
    public bool Remove(ExtraColorScheme scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        if (!DetachItem(scheme))
        {
            return false;
        }

        ThemeEdits.Note((ModelNode)Owner);
        return true;
    }

    /// <summary>Returns the first variant whose name is <paramref name="name"/>, compared ordinally.</summary>
    /// <param name="name">The name of the variant.</param>
    /// <returns>The variant, or <see langword="null"/> when none has the name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public ExtraColorScheme? FindByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (ExtraColorScheme scheme in this)
        {
            if (string.Equals(scheme.Name, name, StringComparison.Ordinal))
            {
                return scheme;
            }
        }

        return null;
    }

    /// <summary>
    /// Appends a variant read from a file as a reader does while it builds the model: the variant takes <paramref name="colors"/>
    /// itself (which must be detached) and the change is not recorded.
    /// </summary>
    /// <param name="colors">The detached color scheme of the variant.</param>
    /// <param name="reporter">The reporter of the load, which receives the limit diagnostic, or <see langword="null"/>.</param>
    /// <returns>The new variant.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="colors"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="colors"/> is owned elsewhere.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection already holds the most variants it may.</exception>
    internal ExtraColorScheme AddLoaded(ColorScheme colors, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(colors);
        ThemeEdits.EnsureRoom((ModelNode)Owner, LimitIds.MaxExtraColorSchemes, MaxCount, Count, reporter);
        var variant = new ExtraColorScheme(colors);
        AttachLastForRead(variant);
        return variant;
    }

    /// <summary>Copies the variants of <paramref name="source"/> without recording a change, for the clone of a theme.</summary>
    /// <param name="source">The collection to copy.</param>
    internal void CopyFrom(ExtraColorSchemeCollection source)
    {
        MaxCount = source.MaxCount;
        foreach (ExtraColorScheme variant in source)
        {
            AttachLastForRead(variant.Clone());
        }
    }
}
