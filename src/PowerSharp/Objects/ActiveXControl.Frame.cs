// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Objects;

public sealed partial class ActiveXControl
{
    private ShapeFrame _frame;

    /// <summary>
    /// Gets or sets the position and size. It is read from the fallback picture, or from the VML shape of the control when there is no picture, and a save puts a new one into both (FR-MED-133,
    /// SR-MED-043).
    /// </summary>
    /// <remarks>Maps to <c>p:control/p:pic</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public ShapeFrame Frame
    {
        get => _frame;
        set => ModelProperty.Set(this, ref _frame, value);
    }
}
