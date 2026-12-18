// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Themes;

/// <summary>
/// The twelve named colors of a theme (<c>a:clrScheme</c>, ECMA-376 part 1 section 20.1.6.2, spec 08 sections 3.3 and 4.2,
/// FR-THM-020 to FR-THM-023, INV-THM-2): the dark and light colors, six accents and the two hyperlink colors, each addressable by
/// property and by <see cref="ThemeColorSlot"/>.
/// </summary>
/// <remarks>
/// <para>
/// A slot holds a <see cref="ColorSpec"/> of any model except <see cref="ColorKind.Scheme"/>: a slot cannot refer to a slot, so
/// assigning a scheme color throws <see cref="ArgumentException"/> (FR-THM-021). The usual values are an sRGB color and a system
/// color (<c>a:sysClr</c>) that keeps its <c>lastClr</c>; the resolver of chapter 04 turns a system color into the last color or
/// the platform value as <see cref="SystemColorPolicy"/> says (FR-THM-022). Specs are immutable, so copies of a scheme share them
/// without being coupled.
/// </para>
/// <para>
/// A new scheme holds a neutral palette of its own, so that all twelve slots always have a value; the palette of the default theme
/// (<c>BuiltInThemes.Default</c>) is a separate, designed set. Every setter that changes a value records one mutation, and assigning
/// the value a slot already holds changes nothing.
/// </para>
/// </remarks>
public sealed class ColorScheme : ModelNode
{
    // The neutral palette of a new scheme. Specs are immutable, so every scheme can share these instances.
    private static readonly ColorSpec s_dark1 = ColorSpec.FromSystem(SystemColor.WindowText, new Rgb24(0x00, 0x00, 0x00));
    private static readonly ColorSpec s_light1 = ColorSpec.FromSystem(SystemColor.Window, new Rgb24(0xFF, 0xFF, 0xFF));
    private static readonly ColorSpec s_dark2 = ColorSpec.FromSrgb(0x1F, 0x2A, 0x44);
    private static readonly ColorSpec s_light2 = ColorSpec.FromSrgb(0xE8, 0xEB, 0xF0);
    private static readonly ColorSpec s_accent1 = ColorSpec.FromSrgb(0x2E, 0x6C, 0xC0);
    private static readonly ColorSpec s_accent2 = ColorSpec.FromSrgb(0xD9, 0x62, 0x2B);
    private static readonly ColorSpec s_accent3 = ColorSpec.FromSrgb(0x3C, 0x9A, 0x5F);
    private static readonly ColorSpec s_accent4 = ColorSpec.FromSrgb(0x8A, 0x4F, 0xBF);
    private static readonly ColorSpec s_accent5 = ColorSpec.FromSrgb(0xC9, 0xA2, 0x27);
    private static readonly ColorSpec s_accent6 = ColorSpec.FromSrgb(0x1F, 0x9E, 0xA8);
    private static readonly ColorSpec s_hyperlink = ColorSpec.FromSrgb(0x1B, 0x4F, 0x9C);
    private static readonly ColorSpec s_followedHyperlink = ColorSpec.FromSrgb(0x6B, 0x3F, 0xA0);

    private string _name = string.Empty;
    private ColorSpec _dark1 = s_dark1;
    private ColorSpec _light1 = s_light1;
    private ColorSpec _dark2 = s_dark2;
    private ColorSpec _light2 = s_light2;
    private ColorSpec _accent1 = s_accent1;
    private ColorSpec _accent2 = s_accent2;
    private ColorSpec _accent3 = s_accent3;
    private ColorSpec _accent4 = s_accent4;
    private ColorSpec _accent5 = s_accent5;
    private ColorSpec _accent6 = s_accent6;
    private ColorSpec _hyperlink = s_hyperlink;
    private ColorSpec _followedHyperlink = s_followedHyperlink;

    /// <summary>Initializes a scheme with an empty name and the neutral palette described in the remarks of the type.</summary>
    public ColorScheme()
    {
    }

    /// <summary>
    /// Gets or sets the name (<c>a:clrScheme@name</c>), kept as given. It may be empty, never <see langword="null"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ModelProperty.Set(this, ref _name, value))
            {
                ThemeEdits.Note(this);
            }
        }
    }

    /// <summary>Gets or sets the color of one slot.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The color of the slot.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slot"/> is not a member of <see cref="ThemeColorSlot"/>.</exception>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color (FR-THM-021).</exception>
    public ColorSpec this[ThemeColorSlot slot]
    {
        get => slot switch
        {
            ThemeColorSlot.Dark1 => _dark1,
            ThemeColorSlot.Light1 => _light1,
            ThemeColorSlot.Dark2 => _dark2,
            ThemeColorSlot.Light2 => _light2,
            ThemeColorSlot.Accent1 => _accent1,
            ThemeColorSlot.Accent2 => _accent2,
            ThemeColorSlot.Accent3 => _accent3,
            ThemeColorSlot.Accent4 => _accent4,
            ThemeColorSlot.Accent5 => _accent5,
            ThemeColorSlot.Accent6 => _accent6,
            ThemeColorSlot.Hyperlink => _hyperlink,
            ThemeColorSlot.FollowedHyperlink => _followedHyperlink,
            _ => throw UndefinedSlot(slot),
        };
        set
        {
            Validate(value);
            bool changed = slot switch
            {
                ThemeColorSlot.Dark1 => Store(ref _dark1, value),
                ThemeColorSlot.Light1 => Store(ref _light1, value),
                ThemeColorSlot.Dark2 => Store(ref _dark2, value),
                ThemeColorSlot.Light2 => Store(ref _light2, value),
                ThemeColorSlot.Accent1 => Store(ref _accent1, value),
                ThemeColorSlot.Accent2 => Store(ref _accent2, value),
                ThemeColorSlot.Accent3 => Store(ref _accent3, value),
                ThemeColorSlot.Accent4 => Store(ref _accent4, value),
                ThemeColorSlot.Accent5 => Store(ref _accent5, value),
                ThemeColorSlot.Accent6 => Store(ref _accent6, value),
                ThemeColorSlot.Hyperlink => Store(ref _hyperlink, value),
                ThemeColorSlot.FollowedHyperlink => Store(ref _followedHyperlink, value),
                _ => throw UndefinedSlot(slot),
            };
            if (changed)
            {
                OnChanged(ChangeKind.Property);
                ThemeEdits.Note(this);
            }
        }
    }

    /// <summary>Gets or sets the first dark color (<c>a:dk1</c>), usually the main text color.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Dark1
    {
        get => _dark1;
        set => this[ThemeColorSlot.Dark1] = value;
    }

    /// <summary>Gets or sets the first light color (<c>a:lt1</c>), usually the main background color.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Light1
    {
        get => _light1;
        set => this[ThemeColorSlot.Light1] = value;
    }

    /// <summary>Gets or sets the second dark color (<c>a:dk2</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Dark2
    {
        get => _dark2;
        set => this[ThemeColorSlot.Dark2] = value;
    }

    /// <summary>Gets or sets the second light color (<c>a:lt2</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Light2
    {
        get => _light2;
        set => this[ThemeColorSlot.Light2] = value;
    }

    /// <summary>Gets or sets the first accent color (<c>a:accent1</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Accent1
    {
        get => _accent1;
        set => this[ThemeColorSlot.Accent1] = value;
    }

    /// <summary>Gets or sets the second accent color (<c>a:accent2</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Accent2
    {
        get => _accent2;
        set => this[ThemeColorSlot.Accent2] = value;
    }

    /// <summary>Gets or sets the third accent color (<c>a:accent3</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Accent3
    {
        get => _accent3;
        set => this[ThemeColorSlot.Accent3] = value;
    }

    /// <summary>Gets or sets the fourth accent color (<c>a:accent4</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Accent4
    {
        get => _accent4;
        set => this[ThemeColorSlot.Accent4] = value;
    }

    /// <summary>Gets or sets the fifth accent color (<c>a:accent5</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Accent5
    {
        get => _accent5;
        set => this[ThemeColorSlot.Accent5] = value;
    }

    /// <summary>Gets or sets the sixth accent color (<c>a:accent6</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Accent6
    {
        get => _accent6;
        set => this[ThemeColorSlot.Accent6] = value;
    }

    /// <summary>Gets or sets the hyperlink color (<c>a:hlink</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec Hyperlink
    {
        get => _hyperlink;
        set => this[ThemeColorSlot.Hyperlink] = value;
    }

    /// <summary>Gets or sets the followed hyperlink color (<c>a:folHlink</c>).</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is a scheme color.</exception>
    public ColorSpec FollowedHyperlink
    {
        get => _followedHyperlink;
        set => this[ThemeColorSlot.FollowedHyperlink] = value;
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "ColorScheme '" + _name + "'";

    /// <summary>
    /// Copies the name and all twelve slot colors of <paramref name="other"/> into this scheme (FR-THM-023), as one mutation that is
    /// recorded only when something changed. Preserved content of either scheme is not touched. Copying a scheme onto itself does
    /// nothing.
    /// </summary>
    /// <param name="other">The scheme to copy from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    public void CopyFrom(ColorScheme other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(this, other))
        {
            return;
        }

        // Every slot is stored (no short-circuit) so that one call is one mutation; the non-short-circuit operator keeps that.
        bool changed = StoreName(other._name);
        changed |= Store(ref _dark1, other._dark1);
        changed |= Store(ref _light1, other._light1);
        changed |= Store(ref _dark2, other._dark2);
        changed |= Store(ref _light2, other._light2);
        changed |= Store(ref _accent1, other._accent1);
        changed |= Store(ref _accent2, other._accent2);
        changed |= Store(ref _accent3, other._accent3);
        changed |= Store(ref _accent4, other._accent4);
        changed |= Store(ref _accent5, other._accent5);
        changed |= Store(ref _accent6, other._accent6);
        changed |= Store(ref _hyperlink, other._hyperlink);
        changed |= Store(ref _followedHyperlink, other._followedHyperlink);
        if (changed)
        {
            OnChanged(ChangeKind.Property);
            ThemeEdits.Note(this);
        }
    }

    /// <summary>
    /// Creates a detached scheme with the same name and slot colors, and the same preserved content (FR-THM-002). The copy is
    /// independent: changing it does not change this scheme, and the other way round.
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    public ColorScheme Clone()
    {
        var copy = new ColorScheme
        {
            _name = _name,
            _dark1 = _dark1,
            _light1 = _light1,
            _dark2 = _dark2,
            _light2 = _light2,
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


    private static void Validate(ColorSpec value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Kind == ColorKind.Scheme)
        {
            throw new ArgumentException(
                "A color scheme slot cannot hold a scheme color, because a slot cannot refer to a slot; use an sRGB, system or other color.",
                nameof(value));
        }
    }

    private static ArgumentOutOfRangeException UndefinedSlot(ThemeColorSlot slot)
    {
        return new ArgumentOutOfRangeException(nameof(slot), slot, "The value is not a member of ThemeColorSlot.");
    }

    // Stores a value in a slot field after reporting the field to the journal (FR-AIX-140). The caller records
    // the mutation, so that a copy of several slots is one mutation.
    private bool Store(ref ColorSpec field, ColorSpec value)
    {
        if (field.Equals(value))
        {
            return false;
        }

        ModelProperty.WillSet(this, ref field);
        field = value;
        return true;
    }

    private bool StoreName(string value)
    {
        if (string.Equals(_name, value, StringComparison.Ordinal))
        {
            return false;
        }

        ModelProperty.WillSet(this, ref _name);
        _name = value;
        return true;
    }
}
