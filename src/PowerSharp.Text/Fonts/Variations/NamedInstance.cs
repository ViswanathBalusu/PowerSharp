// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// A named instance of a variable font, from its <c>fvar</c> table (OpenType 1.9.1, "fvar"; chapter 12 FR-LYT-330): a style name such
/// as <c>SemiBold</c> and the location in the design space that it stands for.
/// </summary>
/// <remarks>
/// <see cref="Name"/> is the subfamily name of the instance record; when the <c>name</c> table has no such name it is made from the <c>STAT</c>
/// table, and when that fails too from the axis values (<c>wght=600</c>). The instance is immutable.
/// </remarks>
public sealed class NamedInstance
{
    private readonly double[] _userCoordinates;

    /// <summary>Initializes an instance.</summary>
    /// <param name="index">The index of the instance record in the <c>fvar</c> table.</param>
    /// <param name="name">The style name, never empty.</param>
    /// <param name="postScriptName">The PostScript name of the instance, or <see langword="null"/>.</param>
    /// <param name="userCoordinates">The user value of every axis, in <c>fvar</c> order; copied.</param>
    /// <param name="coordinates">The normalized location the user values stand for.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="userCoordinates"/> is <see langword="null"/>.</exception>
    public NamedInstance(int index, string name, string? postScriptName, IReadOnlyList<double> userCoordinates, VariationCoordinates coordinates)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(userCoordinates);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        Index = index;
        Name = name;
        PostScriptName = postScriptName;
        _userCoordinates = [.. userCoordinates];
        Coordinates = coordinates;
    }

    /// <summary>Gets the index of the instance record in the <c>fvar</c> table.</summary>
    public int Index { get; }

    /// <summary>Gets the style name, for example <c>SemiBold</c>.</summary>
    public string Name { get; }

    /// <summary>Gets the PostScript name of the instance (<c>postScriptNameID</c>), or <see langword="null"/>.</summary>
    public string? PostScriptName { get; }

    /// <summary>Gets the user value of every axis, in <c>fvar</c> order.</summary>
    public IReadOnlyList<double> UserCoordinates => _userCoordinates;

    /// <summary>Gets the normalized location of the instance, after the <c>avar</c> mapping.</summary>
    public VariationCoordinates Coordinates { get; }

    /// <inheritdoc />
    public override string ToString()
    {
        return Name;
    }
}
