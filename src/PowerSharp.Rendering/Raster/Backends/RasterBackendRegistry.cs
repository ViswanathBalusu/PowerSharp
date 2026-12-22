// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Raster;

/// <summary>The raster backends that a render can choose from: always the managed one, and the native one when its factory was added (FR-RAS-353, T25.12.01).</summary>
public sealed record RasterBackendRegistry
{
    private RasterBackendRegistry()
    {
    }

    /// <summary>Gets the registry with the managed backend only.</summary>
    public static RasterBackendRegistry ManagedOnly { get; } = new();

    /// <summary>Gets the factory of the native backend, or <see langword="null"/>.</summary>
    public IRasterBackendFactory? Native { get; private init; }

    /// <summary>Gives a registry that also has the native backend.</summary>
    /// <param name="factory">The factory, which the native package supplies.</param>
    /// <returns>The new registry; this one is unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
    public RasterBackendRegistry WithNative(IRasterBackendFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return this with { Native = factory };
    }
}
