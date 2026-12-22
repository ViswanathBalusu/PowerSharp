// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Compression;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Xps;

/// <summary>The options of an XPS export (spec 28 section 3.3, IR-XPS-002).</summary>
public sealed record XpsExportOptions
{
    private XpsVariant? _variant;

    /// <summary>Gets the variant; the path overload selects <see cref="XpsVariant.OpenXps"/> for <c>.oxps</c> when this is not set.</summary>
    public XpsVariant Variant
    {
        get => _variant ?? XpsVariant.MsXps;
        init => _variant = value;
    }

    /// <summary>Gets the slides to export.</summary>
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;

    /// <summary>Gets the page layout.</summary>
    public PageLayoutOptions Layout { get; init; } = SlidePageLayout.Default;

    /// <summary>Gets the options of scene construction.</summary>
    public RenderOptions Rendering { get; init; } = new();

    /// <summary>Gets the frame drawn around each page, or <see langword="null"/>.</summary>
    public SlideFrameStyle? SlideFrame { get; init; }

    /// <summary>Gets the font options.</summary>
    public XpsFontOptions Fonts { get; init; } = new();

    /// <summary>Gets the image options.</summary>
    public XpsImageOptions Images { get; init; } = new();

    /// <summary>Gets a value indicating whether the document has an outline. Not written by this version (<c>PS2811</c>).</summary>
    public bool DocumentOutline { get; init; } = true;

    /// <summary>Gets the thumbnail, or <see langword="null"/> for none. Not written by this version (<c>PS2811</c>).</summary>
    public XpsThumbnailOptions? Thumbnail { get; init; } = new();

    /// <summary>Gets a value indicating whether the core properties are written.</summary>
    public bool CoreProperties { get; init; } = true;

    /// <summary>Gets a value indicating whether sub-lists drawn more than once are shared; every page is then built twice.</summary>
    public bool ReuseSharedContent { get; init; }

    /// <summary>Gets the compression of the package.</summary>
    public CompressionLevel ZipCompression { get; init; } = CompressionLevel.Optimal;

    /// <summary>Gets the runtime options.</summary>
    public ExportRuntimeOptions Runtime { get; init; } = new();

    // FR-XPS-002: whether the caller left Variant at its default.
    internal bool IsVariantSet => _variant is not null;

    /// <summary>Checks the ranges.</summary>
    /// <exception cref="ArgumentException">A property is outside its range; the parameter name is the name of the property.</exception>
    public void Validate()
    {
        Require(Enum.IsDefined(Variant), nameof(Variant), "The variant is not defined.");
        Require(Pages is not null, nameof(Pages), "Pages is not null.");
        Require(Layout is not null, nameof(Layout), "Layout is not null.");
        Require(Rendering is not null, nameof(Rendering), "Rendering is not null.");
        Require(Fonts is not null, nameof(Fonts), "Fonts is not null.");
        Require(Images is not null, nameof(Images), "Images is not null.");
        Require(Runtime is not null, nameof(Runtime), "Runtime is not null.");
        Require(Enum.IsDefined(ZipCompression), nameof(ZipCompression), "The compression is not defined.");
        Fonts!.Validate();
        Images!.Validate();
        Thumbnail?.Validate();
    }

    internal static void Require(bool condition, string property, string message)
    {
        if (!condition)
        {
            throw new ArgumentException(message, property);
        }
    }
}
