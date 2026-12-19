// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.RichText;

/// <summary>
/// The declared text warp of a body (<c>a:prstTxWarp</c>; spec 11 section 3.3, FR-TXT-027, SR-TXT-025, SR-TXT-026): one of the 41 preset warps with its adjustment
/// guides (<c>a:avLst/a:gd</c>). <see cref="TextWarpPreset.NoShape"/> (<c>textNoShape</c>) is a declared warp and differs from <see cref="TextBodyProperties.Warp"/> being
/// <see langword="null"/>, which declares no warp.
/// </summary>
/// <remarks>
/// <para>
/// A warp is an immutable value; <see cref="Adjustments"/> is a snapshot of the guides that were given, in the order they were given (SR-TXT-026). A guide that a file declares
/// keeps the formula text of the file (<see cref="GuideFormula"/>). The geometry of the warp is evaluated by <see cref="GeometryEvaluator.EvaluateWarp"/>, with these guides as
/// the overrides of the adjust values of the preset.
/// </para>
/// <para>
/// A token of a file that is not in the schema is a warp whose <see cref="Preset"/> is <see cref="TextWarpPreset.Unknown"/> and whose <see cref="RawToken"/> is the token, which
/// the writer writes back unchanged (SR-TXT-025); code cannot construct one. Equality compares the preset, the raw token and the guides.
/// </para>
/// </remarks>
public sealed record TextWarp
{
    private static readonly IReadOnlyList<GeometryGuide> s_none = new ReadOnlyCollection<GeometryGuide>([]);

    private readonly TextWarpPreset _preset;
    private readonly string? _rawToken;
    private readonly IReadOnlyList<GeometryGuide> _adjustments = s_none;

    /// <summary>Initializes a warp.</summary>
    /// <param name="preset">The preset, one of the 41 schema members; not <see cref="TextWarpPreset.Unknown"/>.</param>
    /// <param name="adjustments">The adjustment guides in the order to write them, or <see langword="null"/> for none. They are copied.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is not a member of <see cref="TextWarpPreset"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="preset"/> is <see cref="TextWarpPreset.Unknown"/>, which only a file token gives.</exception>
    public TextWarp(TextWarpPreset preset, IEnumerable<GeometryGuide>? adjustments = null)
    {
        _preset = CheckPreset(preset, nameof(preset));
        _adjustments = Snapshot(adjustments);
    }

    // A warp of a token of a file that is not in the schema.
    private TextWarp(string rawToken, IReadOnlyList<GeometryGuide> adjustments)
    {
        _preset = TextWarpPreset.Unknown;
        _rawToken = rawToken;
        _adjustments = adjustments;
    }

    /// <summary>Gets the preset (<c>a:prstTxWarp@prst</c>). It is <see cref="TextWarpPreset.Unknown"/> exactly when <see cref="RawToken"/> is not <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an <see langword="with"/> expression is not a member of <see cref="TextWarpPreset"/>.</exception>
    /// <exception cref="ArgumentException">The value assigned in an <see langword="with"/> expression is <see cref="TextWarpPreset.Unknown"/>.</exception>
    public TextWarpPreset Preset
    {
        get => _preset;
        init
        {
            _preset = CheckPreset(value, nameof(Preset));
            _rawToken = null;
        }
    }

    /// <summary>Gets the token of a <see cref="Preset"/> that is <see cref="TextWarpPreset.Unknown"/>, or <see langword="null"/> for a schema preset.</summary>
    public string? RawToken => _rawToken;

    /// <summary>
    /// Gets the adjustment guides (<c>a:prstTxWarp/a:avLst/a:gd</c>) in the order they were given, which is the order they are written in (SR-TXT-026). The list does not change;
    /// it is empty when the warp declares none.
    /// </summary>
    public IReadOnlyList<GeometryGuide> Adjustments
    {
        get => _adjustments;
        init => _adjustments = Snapshot(value);
    }

    /// <summary>Deconstructs the warp into its preset and guides.</summary>
    /// <param name="preset">The preset.</param>
    /// <param name="adjustments">The guides.</param>
    public void Deconstruct(out TextWarpPreset preset, out IReadOnlyList<GeometryGuide> adjustments)
    {
        preset = _preset;
        adjustments = _adjustments;
    }

    /// <summary>Tells whether another warp has the same preset, raw token and guides in the same order.</summary>
    /// <param name="other">The other warp.</param>
    /// <returns><see langword="true"/> when the warps are equal.</returns>
    public bool Equals(TextWarp? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (_preset != other._preset || !string.Equals(_rawToken, other._rawToken, StringComparison.Ordinal) || _adjustments.Count != other._adjustments.Count)
        {
            return false;
        }

        for (int i = 0; i < _adjustments.Count; i++)
        {
            if (!_adjustments[i].Equals(other._adjustments[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets a hash code over the preset, the raw token and the guides.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_preset);
        hash.Add(_rawToken, StringComparer.Ordinal);
        foreach (GeometryGuide guide in _adjustments)
        {
            hash.Add(guide);
        }

        return hash.ToHashCode();
    }

    /// <summary>Makes the warp of a token of a file: the schema member for a schema token, otherwise <see cref="TextWarpPreset.Unknown"/> with the token.</summary>
    /// <param name="token">The <c>a:prstTxWarp@prst</c> value.</param>
    /// <param name="adjustments">The guides in file order, which the caller does not change afterwards.</param>
    /// <returns>The warp.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> or <paramref name="adjustments"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal static TextWarp FromToken(string token, IReadOnlyList<GeometryGuide> adjustments)
    {
        var slot = TextEnumSlot<TextWarpPreset>.FromToken(TextTokens.WarpPreset, token, nameof(token));
        ArgumentNullException.ThrowIfNull(adjustments);
        IReadOnlyList<GeometryGuide> guides = adjustments.Count == 0 ? s_none : Snapshot(adjustments);
        return slot.RawToken is { } raw ? new TextWarp(raw, guides) : new TextWarp(slot.Value, guides);
    }

    private static TextWarpPreset CheckPreset(TextWarpPreset preset, string paramName)
    {
        if (TextTokens.WarpPreset.IsKnown(preset))
        {
            return preset;
        }

        if (preset == TextWarpPreset.Unknown)
        {
            throw new ArgumentException("The Unknown member cannot be assigned: it only arises from a token that is not in the schema, which a file reader sets.", paramName);
        }

        throw new ArgumentOutOfRangeException(paramName, preset, "The value is not a member of " + nameof(TextWarpPreset) + ".");
    }

    private static IReadOnlyList<GeometryGuide> Snapshot(IEnumerable<GeometryGuide>? guides)
    {
        if (guides is null)
        {
            return s_none;
        }

        GeometryGuide[] copy = [.. guides];
        return copy.Length == 0 ? s_none : new ReadOnlyCollection<GeometryGuide>(copy);
    }
}
