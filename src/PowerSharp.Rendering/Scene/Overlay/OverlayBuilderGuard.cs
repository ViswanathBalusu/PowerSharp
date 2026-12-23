// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using PowerSharp.Graphics.Building;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Keeps an overlay from adding structure (FR-SCN-433): the list it records in, and every sub-list begun from that list, notes a tag or an element
/// annotation, and the page then leaves all of the overlay out.
/// </summary>
internal static class OverlayBuilderGuard
{
    /// <summary>Watches a sub-list builder.</summary>
    /// <returns>The flag that is <see langword="true"/> once a tag or an element annotation was asked for.</returns>
    internal static StrongBox<bool> Watch(DisplayListBuilder list)
    {
        var violation = new StrongBox<bool>();
        list.StructureViolation = violation;
        return violation;
    }
}
