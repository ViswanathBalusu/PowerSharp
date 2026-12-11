// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// A preset color (<c>ST_PresetColorVal</c>, FR-CORE-139).
/// </summary>
/// <remarks>
/// INTERIM: created by T04.03.01 only because <see cref="ColorSpec"/> needs the type. T04.03.03 generates the real
/// enumeration (one member per token, aliases included, <see cref="Unknown"/> last) into PresetColor.g.cs and MUST
/// delete this file in the same change.
/// </remarks>
public enum PresetColor
{
    /// <summary>The preset color <c>aliceBlue</c>.</summary>
    AliceBlue,

    /// <summary>The preset color <c>black</c>.</summary>
    Black,

    /// <summary>The preset color <c>white</c>.</summary>
    White,

    /// <summary>A token that is not an <c>ST_PresetColorVal</c> value; it has no schema token of its own.</summary>
    Unknown,
}
