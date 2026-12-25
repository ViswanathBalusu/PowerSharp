// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Themes;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>What a color of a workbook names.</summary>
internal enum WorkbookColorKind
{
    /// <summary>The color that the application takes for the purpose: <c>x:color@auto</c>, or a color element that says nothing.</summary>
    Automatic = 0,

    /// <summary>A color of its own: <c>x:color@rgb</c>.</summary>
    Rgb = 1,

    /// <summary>A color of the theme: <c>x:color@theme</c>.</summary>
    Theme = 2,

    /// <summary>An entry of the palette: <c>x:color@indexed</c>.</summary>
    Indexed = 3,
}

/// <summary>A color of a workbook as the file names it.</summary>
/// <param name="Kind">What it names.</param>
/// <param name="Rgb">The color of <see cref="WorkbookColorKind.Rgb"/>.</param>
/// <param name="Index">The index of a theme color or a palette entry.</param>
/// <param name="Tint">How much lighter (to 1) or darker (to -1) it is.</param>
internal readonly record struct WorkbookColor(WorkbookColorKind Kind, Rgb24 Rgb, int Index, double Tint);

/// <summary>Turns the colors of a workbook into RGB (spec 31 FR-IMP-422): theme colors with the order of SpreadsheetML, tints, palette entries and the system colors.</summary>
internal sealed class WorkbookPalette
{
    /// <summary>The palette index of the color of the system for text.</summary>
    internal const int SystemForeground = 64;

    /// <summary>The palette index of the color of the system for backgrounds.</summary>
    internal const int SystemBackground = 65;

    private static readonly Rgb24 s_black = new(0, 0, 0);
    private static readonly Rgb24 s_white = new(255, 255, 255);

    // SpreadsheetML counts the light color of a pair before the dark one; the theme part has them the other way round.
    private static readonly ThemeColorSlot[] s_themeOrder =
    [
        ThemeColorSlot.Light1, ThemeColorSlot.Dark1, ThemeColorSlot.Light2, ThemeColorSlot.Dark2, ThemeColorSlot.Accent1, ThemeColorSlot.Accent2,
        ThemeColorSlot.Accent3, ThemeColorSlot.Accent4, ThemeColorSlot.Accent5, ThemeColorSlot.Accent6, ThemeColorSlot.Hyperlink, ThemeColorSlot.FollowedHyperlink,
    ];

    private readonly IReadOnlyList<Rgb24>? _indexed;

    internal WorkbookPalette(Theme theme, IReadOnlyList<Rgb24>? indexed)
    {
        Theme = theme;
        _indexed = indexed;
    }

    /// <summary>Gets the theme of the workbook, or the default theme when the workbook has none that can be read.</summary>
    internal Theme Theme { get; }

    /// <summary>Reads the theme and the palette of a workbook.</summary>
    internal static WorkbookPalette Load(WorkbookPackageSource? source)
    {
        return new WorkbookPalette(source is null ? BuiltInThemes.Shared : LoadTheme(source), source?.Styles.IndexedColors);
    }

    /// <summary>Gets the RGB of a color.</summary>
    /// <param name="color">The color.</param>
    /// <param name="automatic">The color of <see cref="WorkbookColorKind.Automatic"/> and of what names nothing.</param>
    internal Rgb24 Resolve(WorkbookColor color, Rgb24 automatic)
    {
        Rgb24 plain = color.Kind switch
        {
            WorkbookColorKind.Rgb => color.Rgb,
            WorkbookColorKind.Theme when (uint)color.Index < (uint)s_themeOrder.Length => ResolveSlot(Theme, s_themeOrder[color.Index]),
            WorkbookColorKind.Indexed => ResolveIndexed(color.Index, automatic),
            _ => automatic,
        };
        return ApplyTint(plain, color.Tint);
    }

    /// <summary>Makes a color lighter or darker by the luminance rule of ECMA-376-1:2016 section 18.8.19.</summary>
    internal static Rgb24 ApplyTint(Rgb24 color, double tint)
    {
        if (tint == 0 || double.IsNaN(tint))
        {
            return color;
        }

        tint = Math.Clamp(tint, -1, 1);
        HslConversion.RgbToHsl(color.R / 255d, color.G / 255d, color.B / 255d, out double hue, out double saturation, out double lightness);
        lightness = tint < 0 ? lightness * (1 + tint) : (lightness * (1 - tint)) + tint;
        HslConversion.HslToRgb(hue, saturation, lightness, out double r, out double g, out double b);
        return new Rgb24(ToByte(r), ToByte(g), ToByte(b));
    }

    /// <summary>Gets the RGB of a slot of a theme.</summary>
    internal static Rgb24 ResolveSlot(Theme theme, ThemeColorSlot slot)
    {
        ColorF color = ColorResolver.Resolve(theme.Colors[slot], SlotColors.Instance);
        return new Rgb24(ToByte(color.R), ToByte(color.G), ToByte(color.B));
    }

    private static byte ToByte(double value)
    {
        return (byte)Math.Round(Math.Clamp(value, 0, 1) * 255, MidpointRounding.AwayFromZero);
    }

    private Rgb24 ResolveIndexed(int index, Rgb24 automatic)
    {
        return index switch
        {
            SystemForeground => s_black,
            SystemBackground => s_white,
            >= 0 when _indexed is { } own && index < own.Count => own[index],
            >= 0 and < 64 => NumberFormatColor.DefaultIndexedColor(index),
            _ => automatic,
        };
    }

    private static Theme LoadTheme(WorkbookPackageSource source)
    {
        if (source.FindWorkbookRelatedPart(OoxmlNamespaces.TransitionalRelationshipTypePrefix + "theme") is not { } part)
        {
            return BuiltInThemes.Shared;
        }

        try
        {
            using Stream stream = part.OpenRead();
            return ThemeFile.Load(stream, new ThemeLoadOptions { Limits = source.Scope.Limits });
        }
        catch (Exception exception) when (exception is CorruptDocumentException or UnsupportedFormatException || WorkbookPackageReader.IsDamage(exception))
        {
            SpreadsheetXml.Corrupt(source.Scope.Diagnostics, part.Name.Value, null, "/a:theme", "theme");
            return BuiltInThemes.Shared;
        }
    }

    // The slots of a theme never refer to a scheme, so there is nothing to look up.
    private sealed class SlotColors : IColorContext
    {
        internal static readonly SlotColors Instance = new();

        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return null;
        }
    }
}
