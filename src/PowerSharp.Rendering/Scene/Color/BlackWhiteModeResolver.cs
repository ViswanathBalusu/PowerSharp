// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Finds the black-and-white mode that a shape is drawn with (FR-SCN-341, FR-SCN-342, FR-SCN-345).</summary>
internal static class BlackWhiteModeResolver
{
    /// <summary>Gets the declared mode, else that of the nearest group with one, else <see cref="BlackWhiteMode.Automatic"/>. A mode that the schema does not know counts as none.</summary>
    internal static BlackWhiteMode Resolve(Shape shape)
    {
        for (Shape? current = shape; current is not null; current = current.ParentGroup)
        {
            if (current.BlackWhiteMode is { } mode and not BlackWhiteMode.Unknown)
            {
                return mode;
            }
        }

        return BlackWhiteMode.Automatic;
    }

    /// <summary>Tells whether a shape is left out of pages in some colors.</summary>
    /// <remarks>PowerPoint still prints the text of such a shape in grayscale when the shape has a fill, which nobody can want.</remarks>
    internal static bool IsHidden(Shape shape, OutputColorMode output)
    {
        // The shapes of a group can have modes of their own.
        return output != OutputColorMode.Color && shape is not GroupShape && Resolve(shape) == BlackWhiteMode.Hidden;
    }
}
