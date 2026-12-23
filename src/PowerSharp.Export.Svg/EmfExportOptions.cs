// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg;

/// <summary>Which record sets an EMF file has (spec 29 FR-SVG-113, FR-SVG-114).</summary>
public enum EmfMode
{
    /// <summary>EMF+ records and GDI records with the same content; players use the best they know.</summary>
    Dual,

    /// <summary>EMF+ records only. Smaller; applications that do not know EMF+ show nothing.</summary>
    EmfPlusOnly,

    /// <summary>GDI records only. Transparency and gradients are pictures, and edges are not anti-aliased.</summary>
    GdiOnly,
}

/// <summary>How an EMF export writes text (spec 29 FR-SVG-127).</summary>
public enum EmfTextMode
{
    /// <summary>Text is shapes and looks the same everywhere.</summary>
    Outlines,

    /// <summary>Text in fonts of the system is written as glyphs of these fonts; it needs the same fonts where the file is shown. Other text is outlines (<c>PS2912</c>).</summary>
    Glyphs,
}

/// <summary>How the EMF+ records hold opaque pictures that are not copied from a JPEG picture.</summary>
public enum EmfImageCompression
{
    /// <summary>PNG, without loss.</summary>
    Png,

    /// <summary>JPEG with <see cref="EmfExportOptions.JpegQuality"/>. Pictures with transparency are PNG.</summary>
    Jpeg,
}

/// <summary>The options of an EMF export (spec 29 section 3.4).</summary>
public sealed record EmfExportOptions
{
    /// <summary>The longest <see cref="Description"/>.</summary>
    internal const int MaxDescriptionLength = Emf.EmfHeaderWriter.MaxTitleLength;

    /// <summary>Gets the default options.</summary>
    public static EmfExportOptions Default { get; } = new();

    /// <summary>Gets which record sets are written.</summary>
    public EmfMode Mode { get; init; } = EmfMode.Dual;

    /// <summary>Gets how text is written.</summary>
    public EmfTextMode Text { get; init; } = EmfTextMode.Outlines;

    /// <summary>Gets the resolution of the reference device in pixels per inch, 72 to 600, rounded to a whole number. It does not change the size of the picture.</summary>
    public float ReferenceDpi { get; init; } = 600f;

    /// <summary>Gets the resolution of the parts that are written as pictures, 72 to 1200 DPI.</summary>
    public float RasterIslandDpi { get; init; } = 220f;

    /// <summary>Gets the compression of opaque pictures.</summary>
    public EmfImageCompression Images { get; init; } = EmfImageCompression.Png;

    /// <summary>Gets the JPEG quality, 1 to 100.</summary>
    public int JpegQuality { get; init; } = 95;

    /// <summary>Gets the resolution in DPI at placed size that images are reduced to, 36 to 2400; <see langword="null"/> keeps them.</summary>
    public float? SufficientResolution { get; init; } = 220f;

    /// <summary>Gets the title in the header, up to 1024 characters; <see langword="null"/> for the title of the slide or the name of the shape.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the options of shape export.</summary>
    public SvgShapeExportOptions ShapeExport { get; init; } = new();

    /// <summary>Gets the options of scene construction.</summary>
    public RenderOptions Rendering { get; init; } = new();

    /// <summary>Gets the runtime options.</summary>
    public ExportRuntimeOptions Runtime { get; init; } = new();

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">A property is outside its range; the parameter name is the name of the property.</exception>
    public void Validate()
    {
        Require(Enum.IsDefined(Mode), nameof(Mode), "The mode is not defined.");
        Require(Enum.IsDefined(Text), nameof(Text), "The text mode is not defined.");
        Require(ReferenceDpi is >= 72f and <= 600f, nameof(ReferenceDpi), "The resolution is 72 to 600 DPI.");
        Require(RasterIslandDpi is >= 72f and <= 1200f, nameof(RasterIslandDpi), "The resolution is 72 to 1200 DPI.");
        Require(Enum.IsDefined(Images), nameof(Images), "The compression is not defined.");
        Require(JpegQuality is >= 1 and <= 100, nameof(JpegQuality), "The JPEG quality is 1 to 100.");
        Require(SufficientResolution is null or (>= 36f and <= 2400f), nameof(SufficientResolution), "The resolution is 36 to 2400 DPI.");
        Require(Description is null || Description.Length <= MaxDescriptionLength, nameof(Description), "The description has up to 1024 characters.");
        Require(ShapeExport is not null, nameof(ShapeExport), "ShapeExport is not null.");
        Require(Rendering is not null, nameof(Rendering), "Rendering is not null.");
        Require(Runtime is not null, nameof(Runtime), "Runtime is not null.");
    }

    private static void Require(bool condition, string property, string message)
    {
        if (!condition)
        {
            throw new ArgumentException(message, property);
        }
    }
}

/// <summary>The options of an EMF export of a deck (spec 29 section 3.4).</summary>
public sealed record EmfDeckOptions
{
    /// <summary>Gets the options of each page.</summary>
    public EmfExportOptions Emf { get; init; } = EmfExportOptions.Default;

    /// <summary>Gets the slides to export.</summary>
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;

    /// <summary>Gets the pattern of the file names; <c>{0}</c> is the slide number.</summary>
    public string FileNamePattern { get; init; } = "slide-{0}.emf";

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">A property is outside its range; the parameter name is the name of the property.</exception>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Emf);
        Emf.Validate();

        // The deck export of SVG has the same rules for names and pages.
        Names.Validate();
    }

    internal SvgDeckOptions Names => new() { Pages = Pages, FileNamePattern = FileNamePattern };
}
