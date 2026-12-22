// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.SmartArt;

/// <summary>
/// The definitions that a diagram is laid out and drawn with. They are immutable, so the copies of a diagram share them, and each is read when it is first asked for (T18.04.06).
/// </summary>
/// <param name="readLayout">Reads the layout definition; it gives <see langword="null"/> when the part cannot be read.</param>
internal sealed class SmartArtDefinitions(Func<LayoutDefinition?> readLayout)
{
    private readonly Lazy<LayoutDefinition?> _layout = new(readLayout, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the layout definition, or <see langword="null"/> when its part cannot be read.</summary>
    public LayoutDefinition? Layout => _layout.Value;

    /// <summary>Gets a value indicating whether the layout definition was read.</summary>
    public bool IsLayoutRead => _layout.IsValueCreated;

    /// <summary>Reads what was not read yet, for a copy, which can outlive the package of the original.</summary>
    /// <returns>This object, which the copy shares.</returns>
    public SmartArtDefinitions Detach()
    {
        _ = _layout.Value;
        return this;
    }
}
