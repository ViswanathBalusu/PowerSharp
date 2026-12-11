// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// The placeholder marker of a shape (<c>p:nvPr/p:ph</c>, ECMA-376 part 1 section 19.3.1.36, spec 07 section 4.6, FR-DOM-100,
/// FR-DOM-101, FR-DOM-111, SR-DOM-030): the type, the index that binds the shape to its counterpart on the layout, the
/// orientation, the size and whether the shape has a custom prompt.
/// </summary>
/// <remarks>
/// <para>
/// A value holds what a file declares or what a caller assigns; the defaults are the schema defaults (<c>obj</c>,
/// <c>horz</c>, <c>full</c>, no custom prompt). <see cref="Index"/> is <see langword="null"/> when <c>idx</c> is absent, which
/// binds like index 0 (<see cref="EffectiveIndex"/>). The value 4294967295 declares that the placeholder has no layout
/// counterpart (<see cref="NoLayoutCounterpart"/>, [MS-OI29500] 2.1.1127). The matching rules are chapter 07 section 6.1.
/// </para>
/// <para>
/// A type token that is not in <c>ST_PlaceholderType</c>, such as the <c>cameo</c> extension of [MS-PPTX] 2.22, reads as
/// <see cref="PlaceholderType.Unknown"/>; <see cref="TypeToken"/> keeps its spelling so that it is written back unchanged, and
/// such a placeholder binds by index only. <see cref="FromTypeToken"/> reads a token. Equality compares the five members and,
/// for an unknown type, the token. Enumeration members are not validated by the value: a member that is not defined reads
/// as given.
/// </para>
/// <para>
/// Setting <see cref="Type"/> with a <see langword="with"/> expression to a type other than <see cref="PlaceholderType.Unknown"/>
/// drops the kept token; setting it to <see cref="PlaceholderType.Unknown"/> keeps the token that was there, which is none
/// when the type was known.
/// </para>
/// </remarks>
/// <param name="Type">The type; <see cref="PlaceholderType.Object"/> unless given.</param>
/// <param name="Index">The index (<c>idx</c>), or <see langword="null"/> when the file declares none.</param>
/// <param name="Orientation">The orientation; <see cref="PlaceholderOrientation.Horizontal"/> unless given.</param>
/// <param name="Size">The size; <see cref="PlaceholderSize.Full"/> unless given.</param>
/// <param name="HasCustomPrompt">Whether the shape has a custom prompt (<c>hasCustomPrompt</c>); <see langword="false"/> unless given.</param>
public readonly record struct Placeholder(
    PlaceholderType Type = PlaceholderType.Object,
    uint? Index = null,
    PlaceholderOrientation Orientation = PlaceholderOrientation.Horizontal,
    PlaceholderSize Size = PlaceholderSize.Full,
    bool HasCustomPrompt = false)
{
    /// <summary>
    /// The index 4294967295, which declares that a placeholder has no counterpart on its layout ([MS-OI29500] 2.1.1127, FR-DOM-101).
    /// </summary>
    public const uint NoLayoutCounterpart = 4294967295;

    // The spelling of a type token that is not in the schema; meaningful only while Type is Unknown.
    private readonly string? _unknownTypeToken;

    /// <summary>
    /// Gets the type. Assigning a type other than <see cref="PlaceholderType.Unknown"/> with a <see langword="with"/> expression
    /// drops a kept <see cref="TypeToken"/>.
    /// </summary>
    public PlaceholderType Type
    {
        get;
        init
        {
            field = value;
            if (value != PlaceholderType.Unknown)
            {
                _unknownTypeToken = null;
            }
        }
    }
    = Type;

    private Placeholder(PlaceholderType type, uint? index, PlaceholderOrientation orientation, PlaceholderSize size, bool hasCustomPrompt, string? unknownTypeToken)
        : this(type, index, orientation, size, hasCustomPrompt)
    {
        _unknownTypeToken = unknownTypeToken;
    }

    /// <summary>Gets <see cref="Index"/>, or 0 when the file declares no <c>idx</c> (FR-DOM-101).</summary>
    public uint EffectiveIndex => Index ?? 0;

    /// <summary>
    /// Gets the <c>ST_PlaceholderType</c> token of <see cref="Type"/>, or for <see cref="PlaceholderType.Unknown"/> the token
    /// that was read (for example <c>cameo</c>), which is empty when the value was not made from a token (FR-DOM-111).
    /// </summary>
    public string TypeToken => Type switch
    {
        PlaceholderType.Unknown => _unknownTypeToken ?? string.Empty,
        _ when (uint)Type < (uint)PlaceholderType.Unknown => PlaceholderTokens.ToToken(Type),
        _ => string.Empty,
    };

    /// <summary>
    /// Creates the marker of a file from the <c>type</c> token it declares. A token of the schema becomes its
    /// <see cref="PlaceholderType"/>; every other spelling, including a different case, becomes
    /// <see cref="PlaceholderType.Unknown"/> and is kept in <see cref="TypeToken"/> (SR-DOM-031, SR-DOM-033).
    /// </summary>
    /// <param name="typeToken">The <c>type</c> attribute value.</param>
    /// <param name="index">The index, or <see langword="null"/> when <c>idx</c> is absent.</param>
    /// <param name="orientation">The orientation.</param>
    /// <param name="size">The size.</param>
    /// <param name="hasCustomPrompt">Whether the shape has a custom prompt.</param>
    /// <returns>The placeholder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="typeToken"/> is <see langword="null"/>.</exception>
    public static Placeholder FromTypeToken(
        string typeToken,
        uint? index = null,
        PlaceholderOrientation orientation = PlaceholderOrientation.Horizontal,
        PlaceholderSize size = PlaceholderSize.Full,
        bool hasCustomPrompt = false)
    {
        ArgumentNullException.ThrowIfNull(typeToken);
        PlaceholderType type = PlaceholderTokens.ParseType(typeToken);
        return new Placeholder(type, index, orientation, size, hasCustomPrompt, type == PlaceholderType.Unknown ? typeToken : null);
    }

    /// <summary>Returns whether <paramref name="other"/> has the same type (and, when unknown, token), index, orientation, size and custom prompt flag.</summary>
    /// <param name="other">The value to compare with.</param>
    /// <returns><see langword="true"/> when the values are equal.</returns>
    public bool Equals(Placeholder other)
    {
        return Type == other.Type
            && Index == other.Index
            && Orientation == other.Orientation
            && Size == other.Size
            && HasCustomPrompt == other.HasCustomPrompt
            && string.Equals(KeptToken, other.KeptToken, StringComparison.Ordinal);
    }

    /// <summary>Returns a hash code that agrees with <see cref="Equals(Placeholder)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(Type, Index, Orientation, Size, HasCustomPrompt, KeptToken);
    }

    // The token that takes part in equality: only an unknown type has one.
    private string? KeptToken => Type == PlaceholderType.Unknown ? _unknownTypeToken : null;
}
