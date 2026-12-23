// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Themes;

/// <summary>
/// The theme and color map that apply to one page, composed with spec 08 sections 6.1 and 6.2: an immutable snapshot, and the
/// <see cref="IColorContext"/> in which the colors of the page resolve (FR-THM-104, FR-THM-105, IR-THM-003).
/// </summary>
/// <remarks>
/// A source level is <see cref="SourceLevel.Declared"/> when the page itself declares the component (its theme override or color map
/// override), <see cref="SourceLevel.Layout"/> when its layout does, and <see cref="SourceLevel.Master"/> otherwise. A layout's own
/// override is reported as <see cref="SourceLevel.Layout"/>. The model objects that are returned are copies: changing one changes
/// neither the snapshot nor the presentation.
/// </remarks>
public sealed partial class EffectiveTheme : IColorContext
{
    // PS0809 is reported once per page (FR-THM-124).
    private static readonly ConditionalWeakTable<SlideBase, object> s_placeholderReported = new();
    private static long s_placeholderKey;

    private const int ResolvedCount = 64;

    // A color with more transforms than any that is used is not kept; far longer lists are reported.
    private const int MaxQuietTransforms = 32;

    private readonly SlideBase _page;
    private readonly Theme _masterTheme;
    private readonly ColorScheme _colors;
    private readonly FontScheme _fonts;
    private readonly FormatScheme _formats;
    private readonly ColorMap _colorMap;
    private readonly ColorSpec? _placeholderColor;

    // The last resolved colors, each at the place of its hash. An entry is replaced as a whole, so that any thread reads a color with its own specification.
    private readonly ResolvedColor?[] _resolved;

    // The arguments are copies that the snapshot owns and nothing else changes.
    internal EffectiveTheme(
        SlideBase page,
        Theme masterTheme,
        (ColorScheme Value, SourceLevel Source) colors,
        (FontScheme Value, SourceLevel Source) fonts,
        (FormatScheme Value, SourceLevel Source) formats,
        (ColorMap Value, SourceLevel Source) colorMap)
    {
        _page = page;
        _masterTheme = masterTheme;
        (_colors, ColorsSource) = colors;
        (_fonts, FontsSource) = fonts;
        (_formats, FormatsSource) = formats;
        (_colorMap, ColorMapSource) = colorMap;
        _resolved = new ResolvedColor?[ResolvedCount];
    }

    private EffectiveTheme(EffectiveTheme other, ColorSpec? placeholderColor)
    {
        _page = other._page;
        _masterTheme = other._masterTheme;
        _colors = other._colors;
        _fonts = other._fonts;
        _formats = other._formats;
        _colorMap = other._colorMap;
        ColorsSource = other.ColorsSource;
        FontsSource = other.FontsSource;
        FormatsSource = other.FormatsSource;
        ColorMapSource = other.ColorMapSource;
        _placeholderColor = placeholderColor;

        // No color that is kept uses the placeholder.
        _resolved = other._resolved;
    }

    /// <summary>Gets a copy of the theme of the page's master.</summary>
    public Theme MasterTheme => _masterTheme.Clone();

    /// <summary>Gets a copy of the effective color scheme.</summary>
    public ColorScheme Colors => _colors.Clone();

    /// <summary>Gets where the color scheme comes from.</summary>
    public SourceLevel ColorsSource { get; }

    /// <summary>Gets a copy of the effective font scheme.</summary>
    public FontScheme Fonts => _fonts.Clone();

    /// <summary>Gets where the font scheme comes from.</summary>
    public SourceLevel FontsSource { get; }

    /// <summary>Gets a copy of the effective format scheme.</summary>
    public FormatScheme Formats => _formats.Clone();

    /// <summary>Gets where the format scheme comes from.</summary>
    public SourceLevel FormatsSource { get; }

    /// <summary>Gets a copy of the effective color map.</summary>
    public ColorMap ColorMap => _colorMap.Clone();

    /// <summary>Gets where the color map comes from.</summary>
    public SourceLevel ColorMapSource { get; }

    /// <summary>Gets the system color policy: the color stored in the file is preferred.</summary>
    public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

    private DiagnosticsReporter? Reporter => _page.HomePresentation.EditDiagnostics;

    /// <summary>Returns this theme with a placeholder color in scope, which <c>phClr</c> stands for (the color of a style or font reference).</summary>
    /// <param name="placeholderColor">The color, or <see langword="null"/> for no color in scope. A <c>phClr</c> in it means <c>tx1</c>.</param>
    /// <returns>A snapshot that shares everything else with this one.</returns>
    public EffectiveTheme WithPlaceholderColor(ColorSpec? placeholderColor)
    {
        return new EffectiveTheme(this, placeholderColor);
    }

    /// <summary>
    /// Returns the color that a scheme color name stands for (FR-THM-123): the mapped names go through the color map, the slot names
    /// do not, and <c>phClr</c> is the placeholder color in scope or, with a PS0809 diagnostic, <c>tx1</c> (FR-THM-124).
    /// </summary>
    /// <param name="slot">The name.</param>
    /// <returns>The color, or <see langword="null"/> for a name that is not known.</returns>
    public ColorSpec? GetSchemeColor(SchemeColor slot)
    {
        if (slot == SchemeColor.PlaceholderColor)
        {
            if (_placeholderColor is not { } placeholder)
            {
                ReportPlaceholderMissing();
                return _colors[_colorMap.Map(SchemeColor.Text1)];
            }

            if (!IsPlaceholder(placeholder))
            {
                return placeholder;
            }

            ReportPlaceholderMissing();
            return ColorSpec.FromScheme(SchemeColor.Text1).WithTransforms(placeholder.Transforms);
        }

        return (uint)slot >= (uint)SchemeColor.Unknown ? null : _colors[_colorMap.Map(slot)];
    }

    /// <summary>Resolves a color of the page to the color that is shown.</summary>
    /// <param name="spec">The color.</param>
    /// <returns>The resolved color.</returns>
    public ColorF Resolve(ColorSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        // A deck uses few colors many times, and neither the snapshot nor a color ever changes. A color that may be reported is resolved every time.
        ref ResolvedColor? slot = ref _resolved[(uint)RuntimeHelpers.GetHashCode(spec) % ResolvedCount];
        if (Volatile.Read(ref slot) is { } known && ReferenceEquals(known.Spec, spec))
        {
            return known.Color;
        }

        ColorF color = ColorResolver.Resolve(spec, this, Reporter);
        if (IsQuiet(spec))
        {
            Volatile.Write(ref slot, new ResolvedColor(spec, color));
        }

        return color;
    }

    /// <summary>Resolves a color and tells how: the name, the slot it maps to, where scheme and map come from and every step (FR-THM-107).</summary>
    /// <param name="spec">The color.</param>
    /// <returns>The explanation.</returns>
    public ThemeColorExplanation Explain(ColorSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ColorResolution resolution = ColorResolver.Explain(spec, this, Reporter);
        SchemeColor? name = spec.Kind == ColorKind.Scheme ? spec.Scheme : null;
        SchemeColor? looked = name;
        bool missing = false;
        if (name == SchemeColor.PlaceholderColor)
        {
            missing = _placeholderColor is null || IsPlaceholder(_placeholderColor);
            looked = missing ? SchemeColor.Text1
                : _placeholderColor!.Kind == ColorKind.Scheme ? _placeholderColor.Scheme : null;
        }

        ThemeColorSlot? slot = looked is { } found && (uint)found < (uint)SchemeColor.Unknown ? _colorMap.Map(found) : null;
        return new ThemeColorExplanation(resolution, name, slot, ColorMapSource, ColorsSource, _placeholderColor, missing);
    }

    /// <summary>Returns the twelve slot colors, which the mapped names lead to, resolved (FR-THM-106).</summary>
    /// <returns>The colors.</returns>
    public EffectiveColorScheme GetColorScheme()
    {
        var slots = new ColorF[(int)ThemeColorSlot.FollowedHyperlink + 1];
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i] = Resolve(_colors[(ThemeColorSlot)i]);
        }

        return new EffectiveColorScheme(_colors.Name, slots, _colorMap.Clone());
    }

    // Whether the resolution of a color raises no diagnostic: a slot of the scheme or an sRGB value, with transforms in range.
    private bool IsQuiet(ColorSpec spec)
    {
        if (spec.Kind == ColorKind.Scheme)
        {
            return (uint)spec.Scheme < (uint)SchemeColor.Unknown
                && spec.Scheme != SchemeColor.PlaceholderColor
                && _colors[_colorMap.Map(spec.Scheme)] is { Kind: ColorKind.Srgb } value
                && InRange(value)
                && InRange(spec);
        }

        return spec.Kind == ColorKind.Srgb && InRange(spec);
    }

    private static bool InRange(ColorSpec spec)
    {
        IReadOnlyList<ColorTransform> transforms = spec.Transforms;
        if (transforms.Count > MaxQuietTransforms)
        {
            return false;
        }

        for (int i = 0; i < transforms.Count; i++)
        {
            if (!transforms[i].IsInSchemaRange)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsPlaceholder(ColorSpec spec)
    {
        return spec.Kind == ColorKind.Scheme && spec.Scheme == SchemeColor.PlaceholderColor;
    }

    private void ReportPlaceholderMissing()
    {
        if (Reporter is { } reporter && s_placeholderReported.TryAdd(_page, reporter))
        {
            // The reporter drops a repeated code, so each page has a key of its own.
            string key = string.Create(CultureInfo.InvariantCulture, $"PS0809 {Interlocked.Increment(ref s_placeholderKey)}");
            reporter.Report(DiagnosticDescriptors.PlaceholderColorMissing, null, default, key);
        }
    }

    private sealed record ResolvedColor(ColorSpec Spec, ColorF Color);
}
