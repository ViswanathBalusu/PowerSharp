// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg;

/// <summary>The options of an SVG export of a deck (spec 29 section 3.3).</summary>
public sealed record SvgDeckOptions
{
    /// <summary>Gets the options of each page.</summary>
    public SvgExportOptions Svg { get; init; } = SvgExportOptions.Default;

    /// <summary>Gets the slides to export.</summary>
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;

    /// <summary>Gets the page layout. Only slide pages without comment areas are drawn by this version.</summary>
    public PageLayoutOptions Layout { get; init; } = SlidePageLayout.Default;

    /// <summary>Gets the pattern of the file names; <c>{0}</c> is the slide number, or the page number of handout pages.</summary>
    public string FileNamePattern { get; init; } = "slide-{0}.svg";

    /// <summary>Gets a value indicating whether an image or font that several pages use is one file.</summary>
    public bool SharedResources { get; init; } = true;

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">A property is outside its range; the parameter name is the name of the property.</exception>
    public void Validate()
    {
        Require(Svg is not null, nameof(Svg), "Svg is not null.");
        Svg!.Validate();
        Require(Pages is not null, nameof(Pages), "Pages is not null.");
        Require(Layout is not null, nameof(Layout), "Layout is not null.");
        Require(IsValidPattern(FileNamePattern), nameof(FileNamePattern), "The pattern is a composite format string with {0} and no other item.");
    }

    internal string FileName(int number)
    {
        return string.Format(CultureInfo.InvariantCulture, FileNamePattern, number);
    }

    private static bool IsValidPattern(string? pattern)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return false;
        }

        try
        {
            // Two numbers give two names only when the pattern uses the item.
            return !string.Equals(
                string.Format(CultureInfo.InvariantCulture, pattern, 1),
                string.Format(CultureInfo.InvariantCulture, pattern, 2),
                StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static void Require(bool condition, string property, string message)
    {
        if (!condition)
        {
            throw new ArgumentException(message, property);
        }
    }
}
