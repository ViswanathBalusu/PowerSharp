// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp;

// The levels of a property group that a shape declares itself and a placeholder inherits (spec 09 section 6.1, T09.06.02).
internal static partial class ChainLevels
{
    /// <summary>
    /// Returns the levels of a property group of a shape: <see cref="SourceLevel.Declared"/>, which is the shape itself, followed by the placeholder
    /// levels. The frame and the geometry are resolved over the same levels.
    /// </summary>
    /// <param name="placeholderLevels">The levels that follow the shape itself, strongest first; <see cref="Placeholders"/> for the chain of the model.</param>
    /// <returns>The levels, strongest first.</returns>
    public static LevelProvider<Shape, Shape>[] ShapeThen(ReadOnlySpan<LevelProvider<Shape, Shape>> placeholderLevels)
    {
        return [new(SourceLevel.Declared, static shape => shape), .. placeholderLevels];
    }
}
