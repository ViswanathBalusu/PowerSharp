// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.SmartArt;

/// <summary>
/// The definitions that a diagram is laid out and drawn with. They are immutable, so the copies of a diagram share them, and each is read when it is first asked for (T18.04.06).
/// </summary>
/// <param name="readLayout">Reads the layout definition; it gives <see langword="null"/> when the part cannot be read, as the others do.</param>
/// <param name="readQuickStyle">Reads the quick-style definition.</param>
/// <param name="readColors">Reads the colors definition.</param>
internal sealed class SmartArtDefinitions(Func<LayoutDefinition?> readLayout, Func<QuickStyleDefinition?> readQuickStyle, Func<ColorsDefinition?> readColors)
{
    private readonly Lazy<LayoutDefinition?> _layout = new(readLayout, LazyThreadSafetyMode.ExecutionAndPublication);
    private readonly Lazy<QuickStyleDefinition?> _quickStyle = new(readQuickStyle, LazyThreadSafetyMode.ExecutionAndPublication);
    private readonly Lazy<ColorsDefinition?> _colors = new(readColors, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the layout definition, or <see langword="null"/> when its part cannot be read.</summary>
    public LayoutDefinition? Layout => _layout.Value;

    /// <summary>Gets the quick-style definition, or <see langword="null"/> when its part cannot be read.</summary>
    public QuickStyleDefinition? QuickStyle => _quickStyle.Value;

    /// <summary>Gets the colors definition, or <see langword="null"/> when its part cannot be read.</summary>
    public ColorsDefinition? Colors => _colors.Value;

    /// <summary>Gets a value indicating whether the layout definition was read.</summary>
    public bool IsLayoutRead => _layout.IsValueCreated;

    /// <summary>Gets a value indicating whether the quick-style or the colors definition was read.</summary>
    public bool IsStyleRead => _quickStyle.IsValueCreated || _colors.IsValueCreated;

    /// <summary>Reads what was not read yet, for a copy, which can outlive the package of the original.</summary>
    /// <returns>This object, which the copy shares.</returns>
    // Which definitions were given by a change, so that a save writes their parts again.
    public bool IsLayoutReplaced { get; private init; }

    public bool IsQuickStyleReplaced { get; private init; }

    public bool IsColorsReplaced { get; private init; }

    public static SmartArtDefinitions None { get; } = new(static () => null, static () => null, static () => null);

    public SmartArtDefinitions WithLayout(LayoutDefinition layout)
    {
        return new SmartArtDefinitions(() => layout, () => QuickStyle, () => Colors)
        {
            IsLayoutReplaced = true,
            IsQuickStyleReplaced = IsQuickStyleReplaced,
            IsColorsReplaced = IsColorsReplaced,
        };
    }

    public SmartArtDefinitions WithQuickStyle(QuickStyleDefinition quickStyle)
    {
        return new SmartArtDefinitions(() => Layout, () => quickStyle, () => Colors)
        {
            IsLayoutReplaced = IsLayoutReplaced,
            IsQuickStyleReplaced = true,
            IsColorsReplaced = IsColorsReplaced,
        };
    }

    public SmartArtDefinitions WithColors(ColorsDefinition colors)
    {
        return new SmartArtDefinitions(() => Layout, () => QuickStyle, () => colors)
        {
            IsLayoutReplaced = IsLayoutReplaced,
            IsQuickStyleReplaced = IsQuickStyleReplaced,
            IsColorsReplaced = true,
        };
    }

    public SmartArtDefinitions Detach()
    {
        _ = _layout.Value;
        _ = _quickStyle.Value;
        _ = _colors.Value;
        return this;
    }
}
