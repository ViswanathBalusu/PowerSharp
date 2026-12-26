// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json.Serialization;

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// A color as a file declares it, before it is resolved: one of the six DrawingML color models, or an unknown
/// token, plus the ordered list of color transforms and the unrecognized content that must be written back
/// (FR-CORE-130 to FR-CORE-136). A spec becomes a concrete <see cref="ColorF"/> only when it is resolved against
/// a theme context.
/// </summary>
/// <remarks>
/// The class is immutable; every <c>With…</c> and <c>Add…</c> method returns a new instance. Equality and hashing
/// cover the kind, the value members, the last color, the unknown token, the transforms in order, and the opaque
/// children and attributes (FR-CORE-132). The value members that do not belong to <see cref="Kind"/> hold their
/// default values. A spec of kind <see cref="ColorKind.Scheme"/>, <see cref="ColorKind.System"/> or
/// <see cref="ColorKind.Preset"/> whose token is not in the schema has the <c>Unknown</c> member and the raw token
/// in <see cref="UnknownToken"/>; a spec of kind <see cref="ColorKind.Unknown"/> keeps the raw text or element name there.
/// </remarks>
[JsonConverter(typeof(ColorSpecJsonConverter))]
public sealed class ColorSpec : IEquatable<ColorSpec>
{
    private static readonly ColorTransform[] s_noTransforms = [];
    private static readonly OpaqueChild[] s_noChildren = [];
    private static readonly OpaqueAttribute[] s_noAttributes = [];

    private readonly Core _core;
    private readonly ColorTransform[] _transforms;
    private readonly OpaqueChild[] _children;
    private readonly OpaqueAttribute[] _attributes;
    private readonly ReadOnlyCollection<ColorTransform> _transformsView;
    private readonly ReadOnlyCollection<OpaqueChild> _childrenView;
    private readonly ReadOnlyCollection<OpaqueAttribute> _attributesView;

    private ColorSpec(Core core, ColorTransform[] transforms, OpaqueChild[] children, OpaqueAttribute[] attributes)
    {
        _core = core;
        _transforms = transforms;
        _children = children;
        _attributes = attributes;
        _transformsView = transforms.Length == 0 ? ReadOnlyCollection<ColorTransform>.Empty : new ReadOnlyCollection<ColorTransform>(transforms);
        _childrenView = children.Length == 0 ? ReadOnlyCollection<OpaqueChild>.Empty : new ReadOnlyCollection<OpaqueChild>(children);
        _attributesView = attributes.Length == 0 ? ReadOnlyCollection<OpaqueAttribute>.Empty : new ReadOnlyCollection<OpaqueAttribute>(attributes);
    }

    /// <summary>Gets the color model of the spec.</summary>
    public ColorKind Kind => _core.Kind;

    /// <summary>Gets the sRGB value (<c>a:srgbClr@val</c>); meaningful when <see cref="Kind"/> is <see cref="ColorKind.Srgb"/>.</summary>
    public Rgb24 Srgb => _core.Srgb;

    /// <summary>Gets the linear-light value (<c>a:scrgbClr</c>); meaningful when <see cref="Kind"/> is <see cref="ColorKind.ScRgb"/>.</summary>
    public ScRgbValue ScRgb => _core.ScRgb;

    /// <summary>Gets the hue, saturation and luminance value (<c>a:hslClr</c>); meaningful when <see cref="Kind"/> is <see cref="ColorKind.Hsl"/>.</summary>
    public HslValue Hsl => _core.Hsl;

    /// <summary>Gets the scheme slot (<c>a:schemeClr@val</c>); meaningful when <see cref="Kind"/> is <see cref="ColorKind.Scheme"/>, and <see cref="SchemeColor.Unknown"/> when the token is not in the schema.</summary>
    public SchemeColor Scheme => _core.Scheme;

    /// <summary>Gets the system color (<c>a:sysClr@val</c>); meaningful when <see cref="Kind"/> is <see cref="ColorKind.System"/>, and <see cref="SystemColor.Unknown"/> when the token is not in the schema.</summary>
    public SystemColor System => _core.System;

    /// <summary>Gets the last color a producer recorded for a system color (<c>a:sysClr@lastClr</c>), or <see langword="null"/> when there is none.</summary>
    public Rgb24? LastColor => _core.LastColor;

    /// <summary>Gets the preset color (<c>a:prstClr@val</c>); meaningful when <see cref="Kind"/> is <see cref="ColorKind.Preset"/>, and <see cref="PresetColor.Unknown"/> when the token is not in the schema.</summary>
    public PresetColor Preset => _core.Preset;

    /// <summary>Gets the raw token of an unknown color model or enumeration value, or <see langword="null"/> when the spec has no unknown token.</summary>
    public string? UnknownToken => _core.UnknownToken;

    /// <summary>Gets the transforms in document order; the same kind may occur more than once (FR-CORE-131).</summary>
    public IReadOnlyList<ColorTransform> Transforms => _transformsView;

    /// <summary>Gets the unrecognized child elements with their position among the transforms, in document order.</summary>
    public IReadOnlyList<OpaqueChild> OpaqueChildren => _childrenView;

    /// <summary>Gets the unrecognized attributes of the color element and of its transform elements.</summary>
    public IReadOnlyList<OpaqueAttribute> OpaqueAttributes => _attributesView;

    /// <summary>Creates an sRGB color without transforms.</summary>
    /// <param name="r">The red component.</param>
    /// <param name="g">The green component.</param>
    /// <param name="b">The blue component.</param>
    /// <returns>A spec of kind <see cref="ColorKind.Srgb"/>.</returns>
    public static ColorSpec FromSrgb(byte r, byte g, byte b)
    {
        return FromSrgb(new Rgb24(r, g, b));
    }

    /// <summary>Creates an sRGB color without transforms.</summary>
    /// <param name="color">The color.</param>
    /// <returns>A spec of kind <see cref="ColorKind.Srgb"/>.</returns>
    public static ColorSpec FromSrgb(Rgb24 color)
    {
        return Create(new Core(ColorKind.Srgb, color, default, default, default, default, null, default, null));
    }

    /// <summary>Creates an sRGB color from six hexadecimal digits without transforms.</summary>
    /// <param name="hex">Six hexadecimal digits in either case with an optional leading '#', for example <c>4472C4</c> or <c>#4472c4</c>.</param>
    /// <returns>A spec of kind <see cref="ColorKind.Srgb"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hex"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="hex"/> is not exactly six hexadecimal digits after the optional '#'; three-digit and eight-digit forms are rejected.</exception>
    public static ColorSpec FromHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        ReadOnlySpan<char> digits = hex.AsSpan();
        if (!digits.IsEmpty && digits[0] == '#')
        {
            digits = digits[1..];
        }

        if (!Rgb24.TryParseHex(digits, out Rgb24 color))
        {
            throw new FormatException("A hexadecimal color must have exactly six hexadecimal digits with an optional leading '#'.");
        }

        return FromSrgb(color);
    }

    /// <summary>Creates a linear-light scRGB color without transforms. The values are kept as given, including values outside 0 to 100 percent.</summary>
    /// <param name="r">The linear red component.</param>
    /// <param name="g">The linear green component.</param>
    /// <param name="b">The linear blue component.</param>
    /// <returns>A spec of kind <see cref="ColorKind.ScRgb"/>.</returns>
    public static ColorSpec FromScRgb(Ratio r, Ratio g, Ratio b)
    {
        return Create(new Core(ColorKind.ScRgb, default, new ScRgbValue(r, g, b), default, default, default, null, default, null));
    }

    /// <summary>Creates a hue, saturation and luminance color without transforms. The values are kept as given.</summary>
    /// <param name="hue">The hue angle.</param>
    /// <param name="saturation">The saturation.</param>
    /// <param name="luminance">The luminance.</param>
    /// <returns>A spec of kind <see cref="ColorKind.Hsl"/>.</returns>
    public static ColorSpec FromHsl(Angle hue, Ratio saturation, Ratio luminance)
    {
        return Create(new Core(ColorKind.Hsl, default, default, new HslValue(hue, saturation, luminance), default, default, null, default, null));
    }

    /// <summary>Creates a theme color reference without transforms.</summary>
    /// <param name="slot">The scheme slot.</param>
    /// <returns>A spec of kind <see cref="ColorKind.Scheme"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slot"/> is <see cref="SchemeColor.Unknown"/> or not a defined member; use <see cref="FromUnknownToken"/> to keep an unrecognized token.</exception>
    public static ColorSpec FromScheme(SchemeColor slot)
    {
        if ((uint)slot >= (uint)SchemeColor.Unknown)
        {
            throw new ArgumentOutOfRangeException(nameof(slot), slot, "The slot must be a defined scheme color other than Unknown.");
        }

        return Create(new Core(ColorKind.Scheme, default, default, default, slot, default, null, default, null));
    }

    /// <summary>Creates a system color reference without transforms.</summary>
    /// <param name="color">The system color.</param>
    /// <param name="lastColor">The RGB value a producer recorded for the color, or <see langword="null"/>.</param>
    /// <returns>A spec of kind <see cref="ColorKind.System"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> is <see cref="SystemColor.Unknown"/> or not a defined member; use <see cref="FromUnknownToken"/> to keep an unrecognized token.</exception>
    public static ColorSpec FromSystem(SystemColor color, Rgb24? lastColor = null)
    {
        if ((uint)color >= (uint)SystemColor.Unknown)
        {
            throw new ArgumentOutOfRangeException(nameof(color), color, "The color must be a defined system color other than Unknown.");
        }

        return Create(new Core(ColorKind.System, default, default, default, default, color, lastColor, default, null));
    }

    /// <summary>Creates a preset color without transforms. Alias members such as <c>DkBlue</c> are kept as given (SR-CORE-006).</summary>
    /// <param name="color">The preset color.</param>
    /// <returns>A spec of kind <see cref="ColorKind.Preset"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> is <see cref="PresetColor.Unknown"/> or not a defined member; use <see cref="FromUnknownToken"/> to keep an unrecognized token.</exception>
    public static ColorSpec FromPreset(PresetColor color)
    {
        if (color == PresetColor.Unknown || !Enum.IsDefined(color))
        {
            throw new ArgumentOutOfRangeException(nameof(color), color, "The color must be a defined preset color other than Unknown.");
        }

        return Create(new Core(ColorKind.Preset, default, default, default, default, default, null, color, null));
    }

    /// <summary>Creates a spec for a color model or an enumeration value that is not in the schema, keeping the raw token (FR-CORE-140).</summary>
    /// <param name="token">The raw token or text, for example <c>Accent1</c> (wrong case) or the invalid <c>val</c> of an <c>a:srgbClr</c>. It may be empty.</param>
    /// <returns>A spec of kind <see cref="ColorKind.Unknown"/> whose <see cref="UnknownToken"/> is <paramref name="token"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    public static ColorSpec FromUnknown(string token)
    {
        return FromUnknownToken(ColorKind.Unknown, token);
    }

    /// <summary>
    /// Creates a spec of a given kind whose token is not in the schema: the <c>Unknown</c> member of the
    /// enumeration of that kind, with the raw token kept in <see cref="UnknownToken"/> so that writers can emit it again.
    /// </summary>
    /// <param name="kind"><see cref="ColorKind.Scheme"/>, <see cref="ColorKind.System"/>, <see cref="ColorKind.Preset"/> or <see cref="ColorKind.Unknown"/>.</param>
    /// <param name="token">The raw token. It may be empty.</param>
    /// <param name="lastColor">The <c>lastClr</c> of a system color, or <see langword="null"/>; allowed only for <see cref="ColorKind.System"/>.</param>
    /// <returns>The spec.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is not one of the four allowed kinds, <paramref name="lastColor"/> is given for another kind, or <paramref name="token"/> is a schema token of the scheme, system or preset enumeration (use <see cref="FromScheme"/>, <see cref="FromSystem"/> or <see cref="FromPreset"/>).</exception>
    public static ColorSpec FromUnknownToken(ColorKind kind, string token, Rgb24? lastColor = null)
    {
        ArgumentNullException.ThrowIfNull(token);
        switch (kind)
        {
            case ColorKind.Scheme:
                if (ColorTokens.GetSchemeColor(token) != SchemeColor.Unknown)
                {
                    throw new ArgumentException("The token is a schema token; create the spec with FromScheme.", nameof(token));
                }

                break;
            case ColorKind.System:
                if (ColorTokens.GetSystemColor(token) != SystemColor.Unknown)
                {
                    throw new ArgumentException("The token is a schema token; create the spec with FromSystem.", nameof(token));
                }

                break;
            case ColorKind.Preset:
                if (PresetColors.FromToken(token) != PresetColor.Unknown)
                {
                    throw new ArgumentException("The token is a schema token; create the spec with FromPreset.", nameof(token));
                }

                break;
            case ColorKind.Unknown:
                break;
            default:
                throw new ArgumentException("Only the Scheme, System, Preset and Unknown kinds can hold an unknown token.", nameof(kind));
        }

        if (lastColor.HasValue && kind != ColorKind.System)
        {
            throw new ArgumentException("Only a system color has a last color.", nameof(lastColor));
        }

        Core core = new(
            kind,
            default,
            default,
            default,
            kind == ColorKind.Scheme ? SchemeColor.Unknown : default,
            kind == ColorKind.System ? SystemColor.Unknown : default,
            lastColor,
            kind == ColorKind.Preset ? PresetColor.Unknown : default,
            token);
        return Create(core);
    }

    /// <summary>Returns a copy of this spec with the transforms replaced.</summary>
    /// <param name="transforms">The new transforms in document order. Any values are stored as given; ranges are enforced when a value is resolved or written.</param>
    /// <returns>A new spec. Opaque children keep their order and their index is limited to the new transform count; opaque attributes of transform elements that no longer exist are dropped.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="transforms"/> is <see langword="null"/>.</exception>
    public ColorSpec WithTransforms(IEnumerable<ColorTransform> transforms)
    {
        ArgumentNullException.ThrowIfNull(transforms);
        ColorTransform[] copy = [.. transforms];
        int count = copy.Length;

        OpaqueChild[] children = _children;
        if (children.Length > 0)
        {
            children = (OpaqueChild[])_children.Clone();
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].Index > count)
                {
                    children[i] = children[i] with { Index = count };
                }
            }
        }

        OpaqueAttribute[] attributes = _attributes;
        if (attributes.Length > 0)
        {
            List<OpaqueAttribute> kept = new(attributes.Length);
            foreach (OpaqueAttribute attribute in attributes)
            {
                if (attribute.TransformIndex < count)
                {
                    kept.Add(attribute);
                }
            }

            attributes = kept.Count == attributes.Length ? attributes : kept.ToArray();
        }

        return new ColorSpec(_core, copy.Length == 0 ? s_noTransforms : copy, children, attributes);
    }

    /// <summary>Returns a copy of this spec with one transform appended after the existing transforms and opaque children.</summary>
    /// <param name="transform">The transform to append. Any value is stored as given.</param>
    /// <returns>A new spec.</returns>
    public ColorSpec AddTransform(ColorTransform transform)
    {
        var copy = new ColorTransform[_transforms.Length + 1];
        _transforms.CopyTo(copy, 0);
        copy[^1] = transform;
        return new ColorSpec(_core, copy, _children, _attributes);
    }

    /// <summary>
    /// Returns a copy of this spec with <c>LuminanceModulation(1 - amount)</c> and <c>LuminanceOffset(amount)</c> appended
    /// after the existing transforms, the pair PowerPoint writes for the lighter variants of its color palette (FR-CORE-135).
    /// </summary>
    /// <param name="amount">How much lighter, 0 percent (unchanged) to 100 percent (white).</param>
    /// <returns>A new spec.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amount"/> is below 0 percent or above 100 percent.</exception>
    public ColorSpec Lighter(Ratio amount)
    {
        ValidateAmount(amount);
        return Append(ColorTransform.LuminanceModulation(Ratio.One - amount), ColorTransform.LuminanceOffset(amount));
    }

    /// <summary>
    /// Returns a copy of this spec with <c>LuminanceModulation(1 - amount)</c> appended after the existing transforms, the
    /// transform PowerPoint writes for the darker variants of its color palette (FR-CORE-135).
    /// </summary>
    /// <param name="amount">How much darker, 0 percent (unchanged) to 100 percent (black).</param>
    /// <returns>A new spec.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amount"/> is below 0 percent or above 100 percent.</exception>
    public ColorSpec Darker(Ratio amount)
    {
        ValidateAmount(amount);
        return Append(ColorTransform.LuminanceModulation(Ratio.One - amount), null);
    }

    /// <summary>
    /// Returns a copy of this spec with every <c>Alpha</c>, <c>AlphaOffset</c> and <c>AlphaModulation</c> transform
    /// removed and one <c>Alpha</c> transform appended (FR-CORE-134). Opaque children and attributes stay with the
    /// transforms they were next to; the attributes of a removed transform are dropped.
    /// </summary>
    /// <param name="alpha">The opacity, 0 percent (transparent) to 100 percent (opaque).</param>
    /// <returns>A new spec.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="alpha"/> is below 0 percent or above 100 percent, the range of <c>ST_PositiveFixedPercentage</c>.</exception>
    public ColorSpec WithAlpha(Ratio alpha)
    {
        if (alpha.Units < 0 || alpha.Units > Ratio.UnitsPerWhole)
        {
            throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "The alpha must be between 0 percent and 100 percent.");
        }

        int oldCount = _transforms.Length;
        int[] keptBefore = new int[oldCount + 1];
        var kept = new ColorTransform[oldCount + 1];
        int keptCount = 0;
        for (int i = 0; i < oldCount; i++)
        {
            keptBefore[i] = keptCount;
            ColorTransform transform = _transforms[i];
            if (transform.Kind is not (ColorTransformKind.Alpha or ColorTransformKind.AlphaOffset or ColorTransformKind.AlphaModulation))
            {
                kept[keptCount++] = transform;
            }
        }

        keptBefore[oldCount] = keptCount;
        kept[keptCount++] = new ColorTransform(ColorTransformKind.Alpha, alpha.Units);
        var transforms = new ColorTransform[keptCount];
        Array.Copy(kept, transforms, keptCount);

        OpaqueChild[] children = _children;
        if (children.Length > 0)
        {
            children = new OpaqueChild[_children.Length];
            for (int i = 0; i < children.Length; i++)
            {
                children[i] = _children[i] with { Index = keptBefore[_children[i].Index] };
            }
        }

        OpaqueAttribute[] attributes = _attributes;
        if (attributes.Length > 0)
        {
            List<OpaqueAttribute> remapped = new(attributes.Length);
            foreach (OpaqueAttribute attribute in attributes)
            {
                if (attribute.TransformIndex < 0)
                {
                    remapped.Add(attribute);
                }
                else if (_transforms[attribute.TransformIndex].Kind is not (ColorTransformKind.Alpha or ColorTransformKind.AlphaOffset or ColorTransformKind.AlphaModulation))
                {
                    remapped.Add(attribute with { TransformIndex = keptBefore[attribute.TransformIndex] });
                }
            }

            attributes = remapped.ToArray();
        }

        return new ColorSpec(_core, transforms, children, attributes);
    }

    /// <summary>Returns a copy of this spec with the opaque child elements replaced.</summary>
    /// <param name="children">The unrecognized child elements in document order.</param>
    /// <returns>A new spec.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="children"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An item has no XML text, an index outside 0 to the transform count, or an index lower than the previous item.</exception>
    public ColorSpec WithOpaqueChildren(IEnumerable<OpaqueChild> children)
    {
        ArgumentNullException.ThrowIfNull(children);
        OpaqueChild[] copy = [.. children];
        int previous = 0;
        foreach (OpaqueChild child in copy)
        {
            if (child.Xml is null)
            {
                throw new ArgumentException("An opaque child must have XML text.", nameof(children));
            }

            if (child.Index < previous || child.Index > _transforms.Length)
            {
                throw new ArgumentException("An opaque child index must be within the transform count and not lower than the previous index.", nameof(children));
            }

            previous = child.Index;
        }

        return new ColorSpec(_core, _transforms, copy.Length == 0 ? s_noChildren : copy, _attributes);
    }

    /// <summary>Returns a copy of this spec with the opaque attributes replaced.</summary>
    /// <param name="attributes">The unrecognized attributes of the color element and of its transform elements.</param>
    /// <returns>A new spec.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="attributes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An item has no local name or no value, or a transform index that is neither -1 nor the index of a transform.</exception>
    public ColorSpec WithOpaqueAttributes(IEnumerable<OpaqueAttribute> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        OpaqueAttribute[] copy = [.. attributes];
        foreach (OpaqueAttribute attribute in copy)
        {
            if (string.IsNullOrEmpty(attribute.LocalName) || attribute.Value is null)
            {
                throw new ArgumentException("An opaque attribute must have a local name and a value.", nameof(attributes));
            }

            if (attribute.TransformIndex < OpaqueAttribute.OnColorElement || attribute.TransformIndex >= _transforms.Length)
            {
                throw new ArgumentException("An opaque attribute must belong to the color element (-1) or to an existing transform.", nameof(attributes));
            }
        }

        return new ColorSpec(_core, _transforms, _children, copy.Length == 0 ? s_noAttributes : copy);
    }

    /// <summary>Tells whether another spec has the same kind, values, last color, unknown token, transforms, opaque children and opaque attributes, in the same order.</summary>
    /// <param name="other">The spec to compare with.</param>
    /// <returns><see langword="true"/> when the specs are equal.</returns>
    public bool Equals(ColorSpec? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return _core.Equals(other._core)
            && _transforms.AsSpan().SequenceEqual(other._transforms)
            && _children.AsSpan().SequenceEqual(other._children)
            && _attributes.AsSpan().SequenceEqual(other._attributes);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as ColorSpec);
    }

    /// <summary>Gets a hash code over the same members that <see cref="Equals(ColorSpec)"/> compares. It is not stable between processes.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(_core);
        foreach (ColorTransform transform in _transforms)
        {
            hash.Add(transform);
        }

        foreach (OpaqueChild child in _children)
        {
            hash.Add(child);
        }

        foreach (OpaqueAttribute attribute in _attributes)
        {
            hash.Add(attribute);
        }

        return hash.ToHashCode();
    }

    /// <summary>Gets a short text for debugging, such as <c>Srgb 4472C4 +2 transforms</c>. Use the color text helpers for the canonical literal.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        string value = _core.Kind switch
        {
            ColorKind.Srgb => _core.Srgb.ToHex(),
            ColorKind.ScRgb => string.Create(
                CultureInfo.InvariantCulture,
                $"{_core.ScRgb.R.Units},{_core.ScRgb.G.Units},{_core.ScRgb.B.Units}"),
            ColorKind.Hsl => string.Create(
                CultureInfo.InvariantCulture,
                $"{_core.Hsl.Hue.Units},{_core.Hsl.Saturation.Units},{_core.Hsl.Luminance.Units}"),
            ColorKind.Scheme => _core.Scheme == SchemeColor.Unknown ? _core.UnknownToken ?? string.Empty : ColorTokens.GetSchemeToken(_core.Scheme),
            ColorKind.System => _core.System == SystemColor.Unknown ? _core.UnknownToken ?? string.Empty : ColorTokens.GetSystemToken(_core.System),
            ColorKind.Preset => _core.Preset == PresetColor.Unknown ? _core.UnknownToken ?? string.Empty : _core.Preset.ToString(),
            _ => _core.UnknownToken ?? string.Empty,
        };

        return _transforms.Length == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{_core.Kind} {value}")
            : string.Create(CultureInfo.InvariantCulture, $"{_core.Kind} {value} +{_transforms.Length} transforms");
    }

    private static void ValidateAmount(Ratio amount)
    {
        if (amount.Units < 0 || amount.Units > Ratio.UnitsPerWhole)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "The amount must be between 0 percent and 100 percent.");
        }
    }

    private ColorSpec Append(ColorTransform first, ColorTransform? second)
    {
        int count = _transforms.Length;
        var copy = new ColorTransform[count + (second.HasValue ? 2 : 1)];
        _transforms.CopyTo(copy, 0);
        copy[count] = first;
        if (second.HasValue)
        {
            copy[count + 1] = second.Value;
        }

        return new ColorSpec(_core, copy, _children, _attributes);
    }

    private static ColorSpec Create(Core core)
    {
        return new ColorSpec(core, s_noTransforms, s_noChildren, s_noAttributes);
    }

    // The members that identify the color without its transforms and opaque content. Members that do not belong
    // to the kind are always default, so comparing all of them is the same as comparing the ones of the kind.
    private readonly record struct Core(
        ColorKind Kind,
        Rgb24 Srgb,
        ScRgbValue ScRgb,
        HslValue Hsl,
        SchemeColor Scheme,
        SystemColor System,
        Rgb24? LastColor,
        PresetColor Preset,
        string? UnknownToken);
}
