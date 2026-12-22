// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Themes;

/// <summary>
/// The color map of a master or of a page (<c>p:clrMap</c>, <c>a:overrideClrMapping</c>, <c>a:clrMap</c>; spec 08 section 3.3,
/// FR-THM-120): which slot of the color scheme each of the twelve mapped names of a color reference stands for.
/// </summary>
public sealed class ColorMap : ModelNode
{
    private ThemeColorSlot _background1 = ThemeColorSlot.Light1;
    private ThemeColorSlot _text1 = ThemeColorSlot.Dark1;
    private ThemeColorSlot _background2 = ThemeColorSlot.Light2;
    private ThemeColorSlot _text2 = ThemeColorSlot.Dark2;
    private ThemeColorSlot _accent1 = ThemeColorSlot.Accent1;
    private ThemeColorSlot _accent2 = ThemeColorSlot.Accent2;
    private ThemeColorSlot _accent3 = ThemeColorSlot.Accent3;
    private ThemeColorSlot _accent4 = ThemeColorSlot.Accent4;
    private ThemeColorSlot _accent5 = ThemeColorSlot.Accent5;
    private ThemeColorSlot _accent6 = ThemeColorSlot.Accent6;
    private ThemeColorSlot _hyperlink = ThemeColorSlot.Hyperlink;
    private ThemeColorSlot _followedHyperlink = ThemeColorSlot.FollowedHyperlink;

    /// <summary>Creates a color map with the default mappings: the background names are the light slots, the text names the dark ones.</summary>
    public ColorMap()
    {
    }

    /// <summary>Gets a new map with the default mappings.</summary>
    public static ColorMap Default => new();

    /// <summary>Gets a new map for dark pages: <c>bg1</c> is <c>dk1</c>, <c>tx1</c> is <c>lt1</c>, <c>bg2</c> is <c>dk2</c> and <c>tx2</c> is <c>lt2</c>.</summary>
    public static ColorMap Inverted => new()
    {
        _background1 = ThemeColorSlot.Dark1,
        _text1 = ThemeColorSlot.Light1,
        _background2 = ThemeColorSlot.Dark2,
        _text2 = ThemeColorSlot.Light2,
    };

    /// <summary>Gets or sets the slot of <c>bg1</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="ThemeColorSlot"/> (this holds for every mapping).</exception>
    public ThemeColorSlot Background1
    {
        get => _background1;
        set => Store(ref _background1, value);
    }

    /// <summary>Gets or sets the slot of <c>tx1</c>.</summary>
    public ThemeColorSlot Text1
    {
        get => _text1;
        set => Store(ref _text1, value);
    }

    /// <summary>Gets or sets the slot of <c>bg2</c>.</summary>
    public ThemeColorSlot Background2
    {
        get => _background2;
        set => Store(ref _background2, value);
    }

    /// <summary>Gets or sets the slot of <c>tx2</c>.</summary>
    public ThemeColorSlot Text2
    {
        get => _text2;
        set => Store(ref _text2, value);
    }

    /// <summary>Gets or sets the slot of <c>accent1</c>.</summary>
    public ThemeColorSlot Accent1
    {
        get => _accent1;
        set => Store(ref _accent1, value);
    }

    /// <summary>Gets or sets the slot of <c>accent2</c>.</summary>
    public ThemeColorSlot Accent2
    {
        get => _accent2;
        set => Store(ref _accent2, value);
    }

    /// <summary>Gets or sets the slot of <c>accent3</c>.</summary>
    public ThemeColorSlot Accent3
    {
        get => _accent3;
        set => Store(ref _accent3, value);
    }

    /// <summary>Gets or sets the slot of <c>accent4</c>.</summary>
    public ThemeColorSlot Accent4
    {
        get => _accent4;
        set => Store(ref _accent4, value);
    }

    /// <summary>Gets or sets the slot of <c>accent5</c>.</summary>
    public ThemeColorSlot Accent5
    {
        get => _accent5;
        set => Store(ref _accent5, value);
    }

    /// <summary>Gets or sets the slot of <c>accent6</c>.</summary>
    public ThemeColorSlot Accent6
    {
        get => _accent6;
        set => Store(ref _accent6, value);
    }

    /// <summary>Gets or sets the slot of <c>hlink</c>.</summary>
    public ThemeColorSlot Hyperlink
    {
        get => _hyperlink;
        set => Store(ref _hyperlink, value);
    }

    /// <summary>Gets or sets the slot of <c>folHlink</c>.</summary>
    public ThemeColorSlot FollowedHyperlink
    {
        get => _followedHyperlink;
        set => Store(ref _followedHyperlink, value);
    }

    internal override string DiagnosticName => "ColorMap";

    /// <inheritdoc/>
    internal override void BeforeChangeRecorded()
    {
        (Parent as Charts.ChartElement)?.MarkChanged();
    }

    /// <summary>Returns the slot that a scheme color name stands for. <c>dk1</c>, <c>lt1</c>, <c>dk2</c> and <c>lt2</c> are slots already.</summary>
    /// <param name="mapped">The name.</param>
    /// <returns>The slot.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The name is <c>phClr</c>, <see cref="SchemeColor.Unknown"/> or not a defined member.</exception>
    public ThemeColorSlot Map(SchemeColor mapped)
    {
        return mapped switch
        {
            SchemeColor.Background1 => _background1,
            SchemeColor.Text1 => _text1,
            SchemeColor.Background2 => _background2,
            SchemeColor.Text2 => _text2,
            SchemeColor.Accent1 => _accent1,
            SchemeColor.Accent2 => _accent2,
            SchemeColor.Accent3 => _accent3,
            SchemeColor.Accent4 => _accent4,
            SchemeColor.Accent5 => _accent5,
            SchemeColor.Accent6 => _accent6,
            SchemeColor.Hyperlink => _hyperlink,
            SchemeColor.FollowedHyperlink => _followedHyperlink,
            SchemeColor.Dark1 => ThemeColorSlot.Dark1,
            SchemeColor.Light1 => ThemeColorSlot.Light1,
            SchemeColor.Dark2 => ThemeColorSlot.Dark2,
            SchemeColor.Light2 => ThemeColorSlot.Light2,
            _ => throw new ArgumentOutOfRangeException(nameof(mapped), mapped, "Only the names of a color scheme have a slot."),
        };
    }

    /// <summary>Returns a detached copy of the map.</summary>
    /// <returns>The copy.</returns>
    public ColorMap Clone()
    {
        var copy = new ColorMap
        {
            _background1 = _background1,
            _text1 = _text1,
            _background2 = _background2,
            _text2 = _text2,
            _accent1 = _accent1,
            _accent2 = _accent2,
            _accent3 = _accent3,
            _accent4 = _accent4,
            _accent5 = _accent5,
            _accent6 = _accent6,
            _hyperlink = _hyperlink,
            _followedHyperlink = _followedHyperlink,
        };
        ThemeCloning.CopyPreserved(this, copy);
        return copy;
    }

    private void Store(ref ThemeColorSlot field, ThemeColorSlot value)
    {
        ModelProperty.ThrowIfUndefined(value, nameof(value));
        if (ModelProperty.Set(this, ref field, value))
        {
            ThemeEdits.Note(this);
        }
    }
}
