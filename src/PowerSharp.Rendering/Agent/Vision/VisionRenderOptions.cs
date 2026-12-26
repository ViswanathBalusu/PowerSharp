// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Contracts;

namespace PowerSharp.Rendering.Vision;

/// <summary>The formats of images for vision models.</summary>
public enum VisionImageFormat
{
    /// <summary>PNG: exact pixels, which <see cref="VisionExtensions.RenderDiff(VisionImage, VisionImage, VisionDiffOptions?)"/> compares best.</summary>
    Png = 0,

    /// <summary>JPEG: smaller for slides with photos.</summary>
    Jpeg = 1,
}

/// <summary>Which elements of a slide a <see cref="MarkMap"/> lists (FR-AIX-172). Elements of the layout and the master never are in it.</summary>
public enum MarkScope
{
    /// <summary>The shapes of the slide; a group counts as one.</summary>
    TopLevelShapes = 0,

    /// <summary>All shapes: groups and their members at every depth.</summary>
    AllShapes = 1,

    /// <summary>The shapes that show text of their own, at every depth. Tables, charts and SmartArt are not in it.</summary>
    TextShapes = 2,

    /// <summary>Pictures, media, tables, charts, SmartArt, embedded objects, zooms and 3D models, at every depth.</summary>
    PicturesAndFrames = 3,

    /// <summary>The nodes of the SmartArt diagrams, each with the rectangle around all its shapes.</summary>
    SmartArtNodes = 4,

    /// <summary>The titles, legend entries, axes, series and points of the charts, each with its place in the chart layout.</summary>
    ChartElements = 5,
}

/// <summary>How a slide is rendered for a vision model (spec 38 section 8).</summary>
public sealed partial record VisionRenderOptions
{
    /// <summary>Gets the most pixels of the longer side: 1,568 unless given.</summary>
    public int MaxLongEdge { get; init; } = VisionProfiles.Standard.MaxLongEdge;

    /// <summary>Gets the most pixels of the image: 1,150,000 unless given.</summary>
    public long MaxPixels { get; init; } = VisionProfiles.Standard.MaxPixels;

    /// <summary>Gets the format of the image.</summary>
    public VisionImageFormat Format { get; init; } = VisionImageFormat.Png;

    /// <summary>Gets the quality of a JPEG image, from 1 to 100.</summary>
    public int JpegQuality { get; init; } = 85;

    /// <summary>
    /// Gets how the image shows colors: as they are unless given, in the grays that PowerPoint prints, or as people with a color vision deficiency see them
    /// (FR-RAS-402). Marks are shown the same way.
    /// </summary>
    public VisionSimulation Simulation { get; init; } = VisionSimulation.None;

    /// <summary>Gets whether numbered badges are drawn. Without them the image shows the plain slide, and the <see cref="MarkMap"/> is still there (FR-AIX-178).</summary>
    public bool Marks { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the image shows the debug marks of the shapes: connection sites, adjust handles and the smart guides that shapes lie
    /// on (spec 09 RR-SHP-018); <see langword="false"/> by default. It does not depend on <see cref="Marks"/>.
    /// </summary>
    public bool DebugMarks { get; init; }

    /// <summary>Gets whether a marked element gets an outline in the color of its badge.</summary>
    public bool MarkOutlines { get; init; } = true;

    /// <summary>Gets which elements the <see cref="MarkMap"/> lists.</summary>
    public MarkScope MarkScope { get; init; } = MarkScope.TopLevelShapes;

    /// <summary>
    /// Gets the most data points of one chart that <see cref="MarkScope.ChartElements"/> lists, in the order of the series: 24 unless given, 0 for none.
    /// </summary>
    public int MaxPointMarks { get; init; } = 24;

    /// <summary>Gets the most characters of the <see cref="MarkMapEntry.Summary"/> of one chart: 1,000 unless given, 0 for none.</summary>
    public int MaxSummaryLength { get; init; } = 1_000;

    /// <summary>
    /// Gets the element to show instead of the whole slide, or <see langword="null"/>. A ref to a part that has no bounds, such as a paragraph, shows
    /// the element that holds it.
    /// </summary>
    public ElementRef? Crop { get; init; }

    /// <summary>Gets how many pixels around the element of <see cref="Crop"/> are shown at least, where the slide has them.</summary>
    public int CropPaddingPx { get; init; } = 16;

    /// <summary>Gets the only elements of <see cref="MarkScope"/> that are marked and listed, or <see langword="null"/> for all of them.</summary>
    internal IReadOnlySet<ElementRef>? MarkOnly { get; init; }

    /// <summary>Gets how the slide is drawn. An overlay of these options is drawn below the marks.</summary>
    public RenderOptions Render { get; init; } = new();

    /// <summary>Gets options with the budget of a named profile (FR-AIX-176).</summary>
    /// <param name="name">One of <see cref="VisionProfiles.Names"/>.</param>
    /// <returns>The options.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">No profile has the name.</exception>
    public static VisionRenderOptions ForProfile(string name)
    {
        (int maxLongEdge, long maxPixels) = VisionProfiles.Get(name);
        return new VisionRenderOptions { MaxLongEdge = maxLongEdge, MaxPixels = maxPixels };
    }

    /// <summary>Reads options from JSON with camelCase names; a missing member keeps its default and unknown members are refused (FR-RAS-402).</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The options.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The text is not JSON of such options.</exception>
    public static VisionRenderOptions FromJson(string json)
    {
        return RasterJson.Read(json, RasterJsonContext.Default.VisionOptionsContract, static contract => contract.ToOptions());
    }

    /// <summary>Returns the options as compact JSON without the members that have their default; equal options give the same text.</summary>
    /// <remarks>Of <see cref="Render"/> the page layout, the hidden slides, the color mode and ink are written, and what <see cref="VisionChartOptions"/> has of charts as the member <c>charts</c>; <c>AnimationPosition</c> is left out.</remarks>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(VisionOptionsContract.From(this), RasterJsonContext.Default.VisionOptionsContract);
    }

    internal void Validate()
    {
        new VisionBudget(MaxLongEdge, MaxPixels).Validate();
        VisionChecks.Format(Format, JpegQuality);
        VisionChecks.Defined(MarkScope, nameof(MarkScope));
        VisionChecks.Defined(Simulation, nameof(Simulation));
        ArgumentOutOfRangeException.ThrowIfNegative(CropPaddingPx);
        ArgumentOutOfRangeException.ThrowIfNegative(MaxPointMarks);
        ArgumentOutOfRangeException.ThrowIfNegative(MaxSummaryLength);
        ArgumentNullException.ThrowIfNull(Render);
    }
}

internal static class VisionChecks
{
    internal static void Format(VisionImageFormat format, int jpegQuality)
    {
        Defined(format, nameof(format));
        if (jpegQuality is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(jpegQuality), jpegQuality, "The quality must be from 1 to 100.");
        }
    }

    internal static void Defined<T>(T value, string name)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value is not defined.");
        }
    }
}
