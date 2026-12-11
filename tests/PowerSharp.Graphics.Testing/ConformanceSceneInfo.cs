// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// The manifest entry of one conformance scene (T03.12.01, TR-DLS-002): what <c>tests/scenes/scenes.json</c> says about a scene, without
/// reading the scene itself. <see cref="ConformanceScenes"/> creates it.
/// </summary>
public sealed class ConformanceSceneInfo
{
    internal ConformanceSceneInfo(
        string name,
        string category,
        string file,
        float pageWidth,
        float pageHeight,
        IReadOnlyList<int> dpis,
        ConformanceTolerance tolerance,
        string purpose)
    {
        Name = name;
        Category = category;
        File = file;
        PageWidth = pageWidth;
        PageHeight = pageHeight;
        Dpis = dpis;
        Tolerance = tolerance;
        Purpose = purpose;
    }

    /// <summary>Gets the name of the scene, unique in the library: lowercase words joined by hyphens, and the file name without <c>.dl.txt</c>. Golden images are named by it.</summary>
    public string Name { get; }

    /// <summary>Gets the category of the scene, the folder of its file: <c>fill</c>, <c>stroke</c>, <c>paint</c>, <c>image</c>, <c>composite</c>, <c>effects</c> or <c>glyph</c>.</summary>
    public string Category { get; }

    /// <summary>Gets the path of the scene file below <c>tests/scenes</c>, with <c>/</c> separators: <c>&lt;category&gt;/&lt;name&gt;.dl.txt</c>.</summary>
    public string File { get; }

    /// <summary>Gets the width of the page in points, which is the page width of the display list.</summary>
    public float PageWidth { get; }

    /// <summary>Gets the height of the page in points, which is the page height of the display list.</summary>
    public float PageHeight { get; }

    /// <summary>Gets the resolutions, in dots per inch, at which the scene is rendered and compared: a non-empty ascending subset of 72, 96 and 300.</summary>
    public IReadOnlyList<int> Dpis { get; }

    /// <summary>Gets the tolerance class of the scene.</summary>
    public ConformanceTolerance Tolerance { get; }

    /// <summary>Gets the purpose of the scene: one sentence on what a rasterizer gets wrong when the scene fails.</summary>
    public string Purpose { get; }

    /// <inheritdoc />
    public override string ToString()
    {
        return Name;
    }
}
