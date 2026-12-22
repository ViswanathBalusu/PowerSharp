// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.Rendering.Raster;

/// <summary>
/// Creates the engines of a raster backend that lives in another package, such as the native core of <c>PowerSharp.Rendering.Native</c>
/// (FR-RAS-353, T25.12.01). The caller passes it in <see cref="RasterBackendOptions.Backends"/>; nothing is discovered.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IRasterBackendFactory
{
    /// <summary>Gets the kind of the engines.</summary>
    RasterBackendKind Kind { get; }

    /// <summary>Gets a value that tells whether engines can be created: the library is loaded and its interface version accepted.</summary>
    bool IsAvailable { get; }

    /// <summary>Gets a value that tells whether <see cref="RasterBackendKind.Auto"/> uses the backend on this platform (spec 26).</summary>
    bool IsEnabledForCurrentPlatform { get; }

    /// <summary>Gets why <see cref="IsAvailable"/> is <see langword="false"/>, on one line, or <see langword="null"/>.</summary>
    string? UnavailableReason { get; }

    /// <summary>Creates an engine, which draws pages and raster islands.</summary>
    /// <param name="options">The options of the render.</param>
    /// <returns>The engine; the caller disposes it.</returns>
    IRasterEngine CreateEngine(RasterBackendOptions options);
}
