// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

/// <summary>The bullet that a paragraph has after inheritance (spec 11 section 6.1.3, FR-TXT-065). <see cref="Paragraph.GetEffectiveBullet"/> returns it.</summary>
/// <remarks>The kind, color, size and typeface are inherited independently of each other. The object is an immutable snapshot and may be shared between threads.</remarks>
public sealed record EffectiveBullet
{
    internal EffectiveBullet()
    {
    }

    /// <summary>Gets what the bullet is.</summary>
    public BulletKind Kind { get; internal init; }

    /// <summary>Gets a value indicating whether the bullet is shown: <see langword="false"/> for <see cref="BulletKind.None"/> and for a paragraph without text.</summary>
    public bool IsVisible { get; internal init; }

    /// <summary>Gets the character, or <see langword="null"/> when the bullet is not one.</summary>
    public string? Character { get; internal init; }

    /// <summary>Gets the numbering scheme, or <see langword="null"/> when the bullet is not an automatic number.</summary>
    public AutoNumberScheme? Scheme { get; internal init; }

    /// <summary>Gets the number that the automatic numbering starts at; 1 for other bullets.</summary>
    public int StartAt { get; internal init; }

    /// <summary>
    /// Gets the number of the paragraph in its sequence (spec 11 section 6.2), or <see langword="null"/> when the paragraph shows
    /// no automatic number.
    /// </summary>
    public int? Number { get; internal init; }

    /// <summary>
    /// Gets the text of the automatic number with its punctuation (spec 11 section 6.3), a logical string, or
    /// <see langword="null"/> when <see cref="Number"/> is.
    /// </summary>
    public string? Label { get; internal init; }

    /// <summary>Gets the image, or <see langword="null"/> when the bullet is not a picture.</summary>
    public ImageReference? Picture { get; internal init; }

    /// <summary>Gets the color, unresolved; <see langword="null"/> when it follows text whose fill has no color.</summary>
    public ColorSpec? Color { get; internal init; }

    /// <summary>Gets a value indicating whether <see cref="Color"/> is the one of the text: of the first run with text, else of the paragraph end.</summary>
    public bool ColorFollowsText { get; internal init; }

    /// <summary>Gets the size: a percentage of the text size or points. A size that follows the text is the size of the text in points.</summary>
    public BulletSize Size { get; internal init; } = null!;

    /// <summary>Gets the font; the Latin font of the text when it follows the text.</summary>
    public ResolvedTextFont? Font { get; internal init; }

    /// <summary>Gets a value indicating whether <see cref="Font"/> is the one of the text.</summary>
    public bool FontFollowsText { get; internal init; }
}
