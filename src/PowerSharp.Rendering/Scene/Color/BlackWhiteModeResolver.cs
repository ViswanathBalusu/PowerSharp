// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Finds the black-and-white mode that a shape is drawn with (FR-SCN-341, FR-SCN-342, FR-SCN-345).</summary>
internal static class BlackWhiteModeResolver
{
    /// <summary>Gets the declared mode, else <see cref="BlackWhiteMode.Automatic"/>. A mode that the schema does not know counts as none.</summary>
    /// <remarks>Measured: the mode of a group holds for the group alone; PowerPoint draws a shape in it that declares none as automatic.</remarks>
    internal static BlackWhiteMode Resolve(Shape shape)
    {
        return shape.BlackWhiteMode is { } mode and not BlackWhiteMode.Unknown ? mode : BlackWhiteMode.Automatic;
    }
    /// <summary>Tells whether a shape is left out of pages in some colors.</summary>
    /// <remarks>PowerPoint still prints the text of such a shape in grayscale when the shape has a fill, which nobody can want.</remarks>
    internal static bool IsHidden(Shape shape, OutputColorMode output)
    {
        // The mode of a group does not hold for its shapes.
        return output != OutputColorMode.Color && shape is not GroupShape && Resolve(shape) == BlackWhiteMode.Hidden;
    }
}
