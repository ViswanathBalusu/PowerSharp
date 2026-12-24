// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering;

/// <content>The options of media and objects (spec 15 section 7).</content>
public sealed partial record RenderOptions
{
    /// <summary>
    /// Gets a value indicating whether zooms draw the current content of their target slide in place of their stored image (FR-MED-167), nested at most
    /// <see cref="SceneLimits.MaxZoomDepth"/> levels. The default is <see langword="false"/>.
    /// </summary>
    public bool RenderZoomTargetsLive { get; init; }

    /// <summary>
    /// Gets a value indicating whether pages show what a slide show shows before anything plays: media that are hidden while not playing are left out
    /// (RR-MED-003). The default is <see langword="false"/>, which draws them.
    /// </summary>
    public bool SlideShowSemantics { get; init; }

    /// <summary>Gets how ink is drawn (FR-SCN-362). The default is <see cref="InkRenderOptions.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public InkRenderOptions Ink
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Ink));
    } = InkRenderOptions.Default;

    // A zoom image without the background of its slide (FR-MED-166).
    internal bool OmitBackground { get; init; }
}
