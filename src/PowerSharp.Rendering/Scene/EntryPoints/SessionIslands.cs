// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Backends;
using PowerSharp.Rendering.Raster;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Makes pixels of the shapes that a perspective camera sees, for the session of an export (T24.06.09, FR-SCN-185). The managed backend draws them whatever draws the page, so
/// that every export gets the same picture on every platform.
/// </summary>
internal sealed class SessionIslands : IRasterIslandRenderer
{
    private Lazy<ManagedRasterBackend>? _backend;

    private SessionIslands()
    {
    }

    /// <summary>Creates a session whose <see cref="SceneContributors.Islands"/> are set: to those of the options when they have some, otherwise to a backend that reads the pictures of the session.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those of the options.</param>
    /// <param name="caches">Which caches the session has.</param>
    /// <param name="limits">The limits of the export.</param>
    internal static RenderSession CreateSession(Presentation presentation, RenderOptions options, IFontProvider? fonts, CacheSwitch caches, RasterLimits limits)
    {
        if (options.Contributors.Islands is not null)
        {
            return RenderSession.Create(presentation, options, fonts, caches: caches);
        }

        // The pictures come from the session, which needs its options first.
        var islands = new SessionIslands { Limits = limits };
        var session = RenderSession.Create(presentation, options with { Contributors = options.Contributors with { Islands = islands } }, fonts, caches: caches);
        islands._backend = new Lazy<ManagedRasterBackend>(() => new ManagedRasterBackend(new RasterBackendOptions
        {
            ImageMaterializer = session.ImageMaterializer,
            Diagnostics = options.Diagnostics,
            Limits = limits,
        }));
        return session;
    }

    /// <summary>Gets the limits of the pictures.</summary>
    internal RasterLimits Limits { get; private init; } = RasterLimits.Default;

    /// <inheritdoc/>
    public RasterIsland Render(IslandRequest request, CancellationToken ct)
    {
        return _backend!.Value.Render(request, ct);
    }
}
