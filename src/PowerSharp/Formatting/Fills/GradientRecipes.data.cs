// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

// Team-authored stops of the theme color gradients (FR-FMT-028): position, lumMod and lumOff, all in percent. They are not taken from a product.
internal static class GradientRecipes
{
    internal static readonly (int Position, int LumMod, int LumOff)[] LightToDark =
    [
        (0, 40, 60),
        (50, 100, 0),
        (100, 75, 0),
    ];
}
