// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Svg.Lint;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg;

/// <summary>How text is written (spec 29 section 3.3).</summary>
public enum SvgTextMode
{
    /// <summary>As text elements.</summary>
    Text,

    /// <summary>As glyph outlines.</summary>
    Outlines,
}

/// <summary>Where the fonts of the text come from (spec 29 section 3.3).</summary>
public enum SvgFontMode
{
    /// <summary>Subsets embedded as WOFF2.</summary>
    EmbedWoff2,

    /// <summary>Subsets embedded as WOFF.</summary>
    EmbedWoff,

    /// <summary>Font files saved through <see cref="SvgExportOptions.Resources"/> and linked.</summary>
    Link,

    /// <summary>The fonts of the viewer; nothing is embedded.</summary>
    SystemOnly,
}

/// <summary>What happens to effects (spec 29 section 3.3).</summary>
public enum SvgEffectsMode
{
    /// <summary>SVG filters.</summary>
    Filters,

    /// <summary>Raster images of the affected areas.</summary>
    RasterIslands,

    /// <summary>Effects are left out.</summary>
    Drop,
}

/// <summary>Where images are stored (spec 29 section 3.3).</summary>
public enum SvgResourceMode
{
    /// <summary>Inside the document, as <c>data:</c> URIs.</summary>
    DataUri,

    /// <summary>As files saved through <see cref="SvgExportOptions.Resources"/>.</summary>
    External,
}

/// <summary>The kind of an external resource.</summary>
public enum SvgResourceKind
{
    /// <summary>An image file.</summary>
    Image,

    /// <summary>A font file.</summary>
    Font,
}

/// <summary>An external resource of an export, as <see cref="SvgExportOptions.ResourceUrl"/> receives it (spec 29 section 6.6).</summary>
/// <param name="Kind">The kind of the resource.</param>
/// <param name="SuggestedPath">The relative path that the resource is saved as.</param>
/// <param name="MediaType">The media type of the content.</param>
/// <param name="Content">The identity of the content.</param>
public sealed record SvgResource(SvgResourceKind Kind, string SuggestedPath, string MediaType, BlobId Content);

/// <summary>How a single shape is exported (spec 29 section 3.3).</summary>
/// <param name="UseFrameSize">The page is the frame of the shape and not its visual bounds.</param>
/// <param name="UseFrameRotation">The page is rotated with the frame of the shape.</param>
public sealed record SvgShapeExportOptions(bool UseFrameSize = false, bool UseFrameRotation = true);

/// <summary>The options of an SVG export of one slide (spec 29 section 3.3, IR-SVG-002, IR-SVG-003).</summary>
/// <remarks>
/// Options that concern a construct have no effect on a slide without that construct. A slide that cannot be written fails with
/// <see cref="SvgExportException"/> or the exception of a limit, and nothing is written.
/// </remarks>
public sealed record SvgExportOptions
{
    /// <summary>Gets the default preset: text with embedded WOFF2 subsets, filters, data URIs.</summary>
    public static SvgExportOptions Default { get; } = new();

    /// <summary>Gets the preset for maximum compatibility: no filters or masks, system fonts, hairlines of a fixed width.</summary>
    public static SvgExportOptions Simple { get; } = new()
    {
        Fonts = SvgFontMode.SystemOnly,
        Effects = SvgEffectsMode.RasterIslands,
        CompatibilityMode = true,
    };

    /// <summary>Gets the preset for an identical appearance everywhere: text as outlines, effects as raster islands.</summary>
    public static SvgExportOptions Wysiwyg { get; } = new() { Text = SvgTextMode.Outlines, Effects = SvgEffectsMode.RasterIslands };

    /// <summary>Gets what notes the decisions of the writer for the rules of the preflight, or <see langword="null"/>.</summary>
    internal SvgWriteLog? Log { get; init; }

    /// <summary>Gets the SVG profile.</summary>
    public SvgProfile Profile { get; init; } = SvgProfile.Svg11;

    /// <summary>Gets the sizing of the root element.</summary>
    public SvgSizing Size { get; init; } = new();

    /// <summary>Gets how text is written.</summary>
    public SvgTextMode Text { get; init; } = SvgTextMode.Text;

    /// <summary>Gets where fonts come from.</summary>
    public SvgFontMode Fonts { get; init; } = SvgFontMode.EmbedWoff2;

    /// <summary>Gets what happens to effects.</summary>
    public SvgEffectsMode Effects { get; init; } = SvgEffectsMode.Filters;

    /// <summary>Gets where images are stored.</summary>
    public SvgResourceMode Images { get; init; } = SvgResourceMode.DataUri;

    /// <summary>Gets the output of external images and linked fonts.</summary>
    public IExportOutput? Resources { get; init; }

    /// <summary>Gets the function that gives the <c>href</c> of a saved resource; <see langword="null"/> uses the relative path.</summary>
    public Func<SvgResource, string>? ResourceUrl { get; init; }

    /// <summary>Gets the JPEG quality, 1 to 100.</summary>
    public int JpegQuality { get; init; } = 95;

    /// <summary>Gets the resolution in DPI at placed size that images are reduced to, 36 to 2400; <see langword="null"/> keeps them.</summary>
    public float? SufficientResolution { get; init; } = 220f;

    /// <summary>
    /// Gets a value indicating whether cropped-away picture areas are removed: they are cut from the pixels of a raster picture, and a cropped vector picture (SVG, EMF, WMF) is written as a picture
    /// of its visible part, without the invisible text over it, because a clip would leave the hidden shapes and text in the file. With <see langword="false"/> the whole picture is written with a clip,
    /// and the hidden areas remain recoverable from the file.
    /// </summary>
    public bool DeleteCroppedAreas { get; init; } = true;

    /// <summary>Gets a value indicating whether EMF and WMF pictures are written as PNG.</summary>
    public bool MetafilesAsImages { get; init; }

    /// <summary>Gets the resolution of rasterized metafiles, 72 to 1200 DPI.</summary>
    public float MetafileRasterDpi { get; init; } = 220f;

    /// <summary>Gets the resolution of raster islands, 72 to 1200 DPI.</summary>
    public float RasterIslandDpi { get; init; } = 220f;

    /// <summary>Gets a value indicating whether rectangle gradients are written as exact wedges rather than a raster island.</summary>
    public bool SplitRectGradients { get; init; } = true;

    /// <summary>Gets the prefix of every ID; empty, or a letter followed by up to 31 letters, digits, <c>_</c> or <c>-</c>.</summary>
    public string IdPrefix { get; init; } = string.Empty;

    /// <summary>Gets the number of fractional digits of coordinates, 0 to 6.</summary>
    public int CoordinateDecimals { get; init; } = 3;

    /// <summary>Gets a value indicating whether titles, roles and labels are written.</summary>
    public bool Accessibility { get; init; } = true;

    /// <summary>Gets a value indicating whether the root fills its container.</summary>
    public bool Responsive { get; init; }

    /// <summary>Gets the options of shape export.</summary>
    public SvgShapeExportOptions ShapeExport { get; init; } = new();

    /// <summary>Gets the formatting callbacks. With callbacks the pages of a deck are built one after another.</summary>
    public SvgCallbacks? Callbacks { get; init; }

    /// <summary>Gets a value indicating whether event attributes set by callbacks are written.</summary>
    public bool AllowEventAttributes { get; init; }

    /// <summary>Gets the options of scene construction.</summary>
    public RenderOptions Rendering { get; init; } = new();

    /// <summary>Gets the runtime options.</summary>
    public ExportRuntimeOptions Runtime { get; init; } = new();

    // Spec 29 section 6.1 gives the Simple preset two settings that no public option holds: masks as raster islands and hairlines of 0.75 pt.
    internal bool CompatibilityMode { get; init; }

    /// <summary>Checks the ranges and the resource requirement.</summary>
    /// <exception cref="ArgumentException">A property is outside its range; the parameter name is the name of the property.</exception>
    public void Validate()
    {
        Require(Size is not null, nameof(Size), "Size is not null.");
        Require(Enum.IsDefined(Profile), nameof(Profile), "The profile is not defined.");
        Require(Enum.IsDefined(Size!.Unit), nameof(SvgSizing.Unit), "The unit is not defined.");
        Require(Size.EmSizePoints is >= 1f and <= 144f, nameof(SvgSizing.EmSizePoints), "The em size is 1 to 144 points.");
        Require(Size.PixelsPerInch is >= 24f and <= 1200f, nameof(SvgSizing.PixelsPerInch), "The pixels per inch are 24 to 1200.");
        Require(Enum.IsDefined(Text), nameof(Text), "The text mode is not defined.");
        Require(Enum.IsDefined(Fonts), nameof(Fonts), "The font mode is not defined.");
        Require(Enum.IsDefined(Effects), nameof(Effects), "The effects mode is not defined.");
        Require(Enum.IsDefined(Images), nameof(Images), "The image mode is not defined.");
        Require(JpegQuality is >= 1 and <= 100, nameof(JpegQuality), "The JPEG quality is 1 to 100.");
        Require(SufficientResolution is null or (>= 36f and <= 2400f), nameof(SufficientResolution), "The resolution is 36 to 2400 DPI.");
        Require(MetafileRasterDpi is >= 72f and <= 1200f, nameof(MetafileRasterDpi), "The resolution is 72 to 1200 DPI.");
        Require(RasterIslandDpi is >= 72f and <= 1200f, nameof(RasterIslandDpi), "The resolution is 72 to 1200 DPI.");
        Require(IdPrefix is not null && SvgDefinitions.IsValidPrefix(IdPrefix), nameof(IdPrefix), "The prefix is empty or a letter followed by up to 31 letters, digits, '_' or '-'.");
        Require(CoordinateDecimals is >= 0 and <= 6, nameof(CoordinateDecimals), "The number of digits is 0 to 6.");
        Require(ShapeExport is not null, nameof(ShapeExport), "ShapeExport is not null.");
        Require(Rendering is not null, nameof(Rendering), "Rendering is not null.");
        Require(Runtime is not null, nameof(Runtime), "Runtime is not null.");
        Require(Images != SvgResourceMode.External || Resources is not null, nameof(Resources), "External images need Resources.");
        Require(Fonts != SvgFontMode.Link || Resources is not null, nameof(Resources), "Linked fonts need Resources.");
    }

    private static void Require(bool condition, string property, string message)
    {
        if (!condition)
        {
            throw new ArgumentException(message, property);
        }
    }
}
