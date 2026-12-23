// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Turns the theme colors and theme fonts of the model into the concrete colors and typefaces that ODF properties carry (spec 23 FR-ODP-373): ODF has
/// no theme, so every property is written with the value that the theme gives at the time of the save.
/// </summary>
/// <remarks>
/// <para>
/// A color is resolved with <see cref="ColorResolver"/> in the context of the master that the property belongs to (the <see cref="IColorContext"/>
/// supplies the scheme slots after the color map), and reduced to 8 bits per component by <see cref="Quantization"/>; the alpha of the resolved color
/// is not part of an ODF color and is dropped (character and fill transparency have their own attributes). A typeface that names a theme font
/// (<c>+mj-lt</c> and the five like it, <see cref="ThemeFontRef"/>) is replaced by the typeface that the theme's font scheme holds for it; any other
/// typeface is returned as it is.
/// </para>
/// <para>
/// <b>Report.</b> The first time that a value is taken from the theme, one <c>PS2340</c> (info) is reported to the reporter; later values of the same
/// resolver report nothing, so one resolver per save reports once for the whole document. Values that do not depend on the theme (<c>srgbClr</c> and
/// the like, a typeface that is a font name) are not theme values and report nothing. Problems of the resolution itself (an unavailable scheme slot,
/// a cycle) are reported by <see cref="ColorResolver"/> under its own codes, and the color is black then.
/// </para>
/// </remarks>
internal sealed class OdfThemeResolver
{
    private readonly IColorContext _colors;
    private readonly Func<ThemeFontRef, string?> _typefaces;
    private readonly DiagnosticsReporter? _reporter;

    /// <summary>Initializes a resolver.</summary>
    /// <param name="colors">The context that supplies the scheme colors of the master and the system color policy.</param>
    /// <param name="typefaces">Gives the typeface that the theme's font scheme holds for a theme font reference, or <see langword="null"/> when it holds none.</param>
    /// <param name="reporter">The reporter that receives <c>PS2340</c>, or <see langword="null"/> to report nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="colors"/> or <paramref name="typefaces"/> is <see langword="null"/>.</exception>
    public OdfThemeResolver(IColorContext colors, Func<ThemeFontRef, string?> typefaces, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(colors);
        ArgumentNullException.ThrowIfNull(typefaces);
        _colors = colors;
        _typefaces = typefaces;
        _reporter = reporter;
    }

    /// <summary>Gets the number of values that were taken from the theme so far: scheme colors and theme fonts that resolved.</summary>
    public int ThemeValueCount { get; private set; }

    /// <summary>Resolves a declared color to the color an ODF attribute carries.</summary>
    /// <param name="spec">The declared color.</param>
    /// <returns>The color, without alpha; black when the color cannot be resolved (the resolution reports why).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    public Rgb24 ResolveColor(ColorSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ColorF color = ColorResolver.Resolve(spec, _colors, _reporter);
        if (spec.Kind == ColorKind.Scheme)
        {
            NoteThemeValue();
        }

        return Quantization.ToRgb24(color);
    }

    /// <summary>Resolves the opacity of a color.</summary>
    /// <param name="spec">The color.</param>
    /// <returns>The opacity, 100% for a color without alpha.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    public Ratio ResolveOpacity(ColorSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return Ratio.FromFraction(ColorResolver.Resolve(spec, _colors, _reporter).A);
    }

    /// <summary>Resolves the typeface of a font reference to the name of a font.</summary>
    /// <param name="font">The font reference, or <see langword="null"/>.</param>
    /// <returns>
    /// The typeface name; <see langword="null"/> when there is no font, when its typeface is empty, or when it names a theme font that the theme does not
    /// hold (the property then inherits).
    /// </returns>
    public string? ResolveTypeface(TextFont? font)
    {
        if (font is null || font.Typeface.Length == 0)
        {
            return null;
        }

        if (font.ThemeReference is not { } reference)
        {
            return font.Typeface;
        }

        string? resolved = _typefaces(reference);
        if (string.IsNullOrEmpty(resolved))
        {
            return null;
        }

        NoteThemeValue();
        return resolved;
    }

    private void NoteThemeValue()
    {
        ThemeValueCount = ThemeValueCount == int.MaxValue ? ThemeValueCount : ThemeValueCount + 1;
        if (ThemeValueCount == 1)
        {
            _reporter?.Report(DiagnosticDescriptors.ThemeColorsAndFontsResolved);
        }
    }
}
