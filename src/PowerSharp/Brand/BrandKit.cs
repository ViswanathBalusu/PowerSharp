// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp;

/// <summary>
/// What a deck of a brand may look like (spec 40 EN-06, FR-ENH-100): fonts, colors, the smallest font size, the spacing grid, logos and title positions. Every value is
/// checked when the kit is built, also by a <c>with</c> expression, and the lists are copied.
/// </summary>
/// <param name="AllowedFonts">The allowed font families, without duplicates ignoring case; empty for no restriction.</param>
/// <param name="Palette">The allowed colors: theme slots (<see cref="ColorSpec.FromScheme"/>) and extra literal colors; empty for no restriction.</param>
/// <param name="MinFontSize">The smallest allowed font size; zero for none.</param>
/// <param name="GridSpacing">The distance of the grid lines that shape positions snap to; zero for no grid.</param>
/// <param name="Logos">The logo rules, one per image.</param>
/// <param name="Titles">The title rules, one per layout name.</param>
/// <exception cref="ArgumentNullException">A list or one of its items is <see langword="null"/>.</exception>
/// <exception cref="ArgumentException">A value is not allowed or a list has a duplicate.</exception>
public sealed record BrandKit(
    IReadOnlyList<string> AllowedFonts,
    IReadOnlyList<ColorSpec> Palette,
    Length MinFontSize,
    Length GridSpacing,
    IReadOnlyList<LogoRule> Logos,
    IReadOnlyList<TitleRule> Titles)
{
    /// <summary>The default of <see cref="ColorTolerance"/>.</summary>
    public const double DefaultColorTolerance = 3.0;

    /// <summary>The default of <see cref="SnapTolerance"/> and <see cref="TitleRule.Tolerance"/>: two points.</summary>
    public const long DefaultToleranceEmu = 25_400;

    private readonly IReadOnlyList<string> _allowedFonts = CheckFonts(AllowedFonts);
    private readonly IReadOnlyList<ColorSpec> _palette = CheckPalette(Palette);
    private readonly Length _minFontSize = BrandValues.NotNegative(MinFontSize, nameof(MinFontSize));
    private readonly Length _gridSpacing = BrandValues.NotNegative(GridSpacing, nameof(GridSpacing));
    private readonly IReadOnlyList<LogoRule> _logos = BrandValues.Unique(Logos, static logo => logo.ImageSha256, nameof(Logos));
    private readonly IReadOnlyList<TitleRule> _titles = BrandValues.Unique(Titles, static title => title.LayoutName, nameof(Titles));
    private readonly double _colorTolerance = DefaultColorTolerance;
    private readonly Length _snapTolerance = new(DefaultToleranceEmu);

    /// <summary>Gets the allowed font families.</summary>
    public IReadOnlyList<string> AllowedFonts
    {
        get => _allowedFonts;
        init => _allowedFonts = CheckFonts(value);
    }

    /// <summary>Gets the allowed colors.</summary>
    public IReadOnlyList<ColorSpec> Palette
    {
        get => _palette;
        init => _palette = CheckPalette(value);
    }

    /// <summary>Gets the smallest allowed font size.</summary>
    public Length MinFontSize
    {
        get => _minFontSize;
        init => _minFontSize = BrandValues.NotNegative(value, nameof(MinFontSize));
    }

    /// <summary>Gets the grid spacing.</summary>
    public Length GridSpacing
    {
        get => _gridSpacing;
        init => _gridSpacing = BrandValues.NotNegative(value, nameof(GridSpacing));
    }

    /// <summary>Gets the logo rules.</summary>
    public IReadOnlyList<LogoRule> Logos
    {
        get => _logos;
        init => _logos = BrandValues.Unique(value, static logo => logo.ImageSha256, nameof(Logos));
    }

    /// <summary>Gets the title rules.</summary>
    public IReadOnlyList<TitleRule> Titles
    {
        get => _titles;
        init => _titles = BrandValues.Unique(value, static title => title.LayoutName, nameof(Titles));
    }

    /// <summary>Gets the largest CIEDE2000 difference from a palette color that still counts as that color, 0 to 100 (default 3.0).</summary>
    public double ColorTolerance
    {
        get => _colorTolerance;
        init => _colorTolerance = value is >= 0 and <= 100
            ? value
            : throw new ArgumentOutOfRangeException(nameof(ColorTolerance), value, "The color tolerance is 0 to 100.");
    }

    /// <summary>Gets how far a position may lie from a grid line and still be snapped to it (default two points).</summary>
    public Length SnapTolerance
    {
        get => _snapTolerance;
        init => _snapTolerance = BrandValues.NotNegative(value, nameof(SnapTolerance));
    }

    /// <summary>Reads a kit from JSON (FR-ENH-104): the form that <see cref="ToJson"/> writes, whose schema is published as <c>brand-kit</c>. Every member is optional.</summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="kit">The kit, or <see langword="null"/> when the text is not one.</param>
    /// <param name="error">The first error, <c>PSA4006</c> with the JSON Pointer of the value that is wrong, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the kit was read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    public static bool TryParse(string json, [NotNullWhen(true)] out BrandKit? kit, [NotNullWhen(false)] out OpError? error)
    {
        ArgumentNullException.ThrowIfNull(json);
        string pointer = string.Empty;
        string message;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
            if (BrandKitJson.TryRead(document.RootElement, out kit, out pointer, out message))
            {
                error = null;
                return true;
            }
        }
        catch (JsonException)
        {
            kit = null;
            message = "The text is not valid JSON, or an object has a member twice.";
        }

        error = new OpError("PSA4006", null, null, pointer, PsaCodes.Format("PSA4006", message), null, [], null, null);
        return false;
    }

    /// <summary>Writes the kit as compact JSON (FR-ENH-104): colors as <c>#RRGGBB</c> or the name of a theme slot, lengths in points.</summary>
    /// <returns>The JSON text, which <see cref="TryParse"/> reads.</returns>
    /// <exception cref="NotSupportedException">A palette color has adjustments or is no sRGB, theme, preset or system color, so that JSON cannot say it.</exception>
    public string ToJson()
    {
        return BrandKitJson.Write(this)?.GetRawText() ?? throw new NotSupportedException("A palette color has no JSON form. Use plain sRGB, theme, preset or system colors.");
    }

    private static IReadOnlyList<string> CheckFonts(IReadOnlyList<string> fonts)
    {
        IReadOnlyList<string> copy = BrandValues.Copy(fonts, nameof(AllowedFonts));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string font in copy)
        {
            if (string.IsNullOrWhiteSpace(font) || !seen.Add(font))
            {
                throw new ArgumentException("A font family is not blank and is listed once.", nameof(fonts));
            }
        }

        return copy;
    }

    private static IReadOnlyList<ColorSpec> CheckPalette(IReadOnlyList<ColorSpec> palette)
    {
        IReadOnlyList<ColorSpec> copy = BrandValues.Copy(palette, nameof(Palette));
        foreach (ColorSpec color in copy)
        {
            if (color.UnknownToken is not null
                || (color.Kind == ColorKind.Scheme && color.Scheme is SchemeColor.Unknown or SchemeColor.PlaceholderColor))
            {
                throw new ArgumentException("A palette color is a known literal color or theme color.", nameof(palette));
            }
        }

        return copy;
    }
}

// The checks that the brand types share.
internal static class BrandValues
{
    public static IReadOnlyList<T> Copy<T>(IReadOnlyList<T> items, string name)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(items, name);
        var copy = new T[items.Count];
        for (int i = 0; i < copy.Length; i++)
        {
            copy[i] = items[i] ?? throw new ArgumentNullException(name, "The list must not contain null.");
        }

        return Array.AsReadOnly(copy);
    }

    public static IReadOnlyList<T> Unique<T>(IReadOnlyList<T> items, Func<T, string> key, string name)
        where T : class
    {
        IReadOnlyList<T> copy = Copy(items, name);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (T item in copy)
        {
            if (!seen.Add(key(item)))
            {
                throw new ArgumentException("The list has two rules for the same key.", name);
            }
        }

        return copy;
    }

    public static Length NotNegative(Length value, string name)
    {
        return value.Emu >= 0 ? value : throw new ArgumentOutOfRangeException(name, value, "The length is not negative.");
    }

    public static string NotBlank(string value, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        return value;
    }
}
