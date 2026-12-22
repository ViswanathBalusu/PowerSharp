// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Themes;

/// <summary>The resolved colors of the effective color scheme of a page, by slot and by the names a color map turns into slots (FR-THM-106).</summary>
public sealed class EffectiveColorScheme
{
    private readonly ColorF[] _slots;
    private readonly ColorMap _map;

    internal EffectiveColorScheme(string name, ColorF[] slots, ColorMap map)
    {
        Name = name;
        _slots = slots;
        _map = map;
    }

    /// <summary>Gets the name of the color scheme.</summary>
    public string Name { get; }

    /// <summary>Gets the color of <c>bg1</c>.</summary>
    public ColorF Background1 => this[SchemeColor.Background1];

    /// <summary>Gets the color of <c>tx1</c>.</summary>
    public ColorF Text1 => this[SchemeColor.Text1];

    /// <summary>Gets the color of <c>bg2</c>.</summary>
    public ColorF Background2 => this[SchemeColor.Background2];

    /// <summary>Gets the color of <c>tx2</c>.</summary>
    public ColorF Text2 => this[SchemeColor.Text2];

    /// <summary>Gets the color of a slot.</summary>
    /// <param name="slot">The slot.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="ThemeColorSlot"/>.</exception>
    public ColorF this[ThemeColorSlot slot] => (uint)slot < (uint)_slots.Length
        ? _slots[(int)slot]
        : throw new ArgumentOutOfRangeException(nameof(slot), slot, "The value is not a member of ThemeColorSlot.");

    /// <summary>Gets the color of a scheme color name, through the color map of the page.</summary>
    /// <param name="name">The name; not <c>phClr</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The name has no slot.</exception>
    public ColorF this[SchemeColor name] => _slots[(int)_map.Map(name)];
}
