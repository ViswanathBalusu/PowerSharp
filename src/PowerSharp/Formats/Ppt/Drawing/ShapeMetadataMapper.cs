// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>Maps the name, the alternative text, the hidden flag, the locks, the mode for black and white and the legacy diagram of a shape (FR-PPT-147, 148, 156, T22.08.06).</summary>
internal static class ShapeMetadataMapper
{
    /// <summary>The Boolean of <see cref="PropertyIds.GroupShapeBooleans"/> that hides a shape.</summary>
    internal const int HiddenBit = 1;

    // The bits of the Protection Boolean Properties with the lock of the model that says the same ([MS-ODRAW] 2.3.20.1).
    private static readonly (int Bit, ShapeLockFlags Lock)[] s_locks =
    [
        (0, ShapeLockFlags.Grouping),
        (1, ShapeLockFlags.AdjustHandles),
        (2, ShapeLockFlags.EditText),
        (3, ShapeLockFlags.EditPoints),
        (4, ShapeLockFlags.Crop),
        (5, ShapeLockFlags.Select),
        (6, ShapeLockFlags.Move),
        (7, ShapeLockFlags.AspectRatio),
        (8, ShapeLockFlags.Rotate),
        (9, ShapeLockFlags.Ungrouping),
    ];

    /// <summary>Gets the bits of the protection group with the locks of the model, for the writer.</summary>
    internal static ReadOnlySpan<(int Bit, ShapeLockFlags Lock)> LockBits => s_locks;

    /// <summary>Applies the properties to the shape. A lock that the kind of the shape does not have is left out.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="properties">The properties of the shape.</param>
    internal static void Apply(Shape shape, OfficeArtProperties properties)
    {
        if (properties.GetString(PropertyIds.ShapeName) is { } name)
        {
            shape.Name = name;
        }

        if (properties.GetString(PropertyIds.ShapeDescription) is { } description)
        {
            shape.AltText = description;
        }

        if (properties.GetBoolean(PropertyIds.GroupShapeBooleans, HiddenBit) == true)
        {
            shape.IsHidden = true;
        }

        // MSOBWMODE has the order of the model ([MS-ODRAW] 2.4.4); 1 is the default of both.
        if (properties.GetInt32(PropertyIds.BlackWhiteMode, (int)BlackWhiteMode.Automatic) is >= 0 and < (int)BlackWhiteMode.Unknown and not (int)BlackWhiteMode.Automatic and var mode)
        {
            shape.BlackWhiteMode = (BlackWhiteMode)mode;
        }

        ShapeLockFlags locks = GetLocks(properties) & shape.SupportedLocks;
        if (locks != ShapeLockFlags.None)
        {
            shape.Locks = locks;
        }
    }

    /// <summary>Gets the locks that the protection booleans set.</summary>
    /// <param name="properties">The properties of the shape.</param>
    /// <returns>The locks.</returns>
    internal static ShapeLockFlags GetLocks(OfficeArtProperties properties)
    {
        ShapeLockFlags locks = ShapeLockFlags.None;
        foreach ((int bit, ShapeLockFlags flag) in s_locks)
        {
            if (properties.GetBoolean(PropertyIds.ProtectionBooleans, bit) == true)
            {
                locks |= flag;
            }
        }

        return locks;
    }

    /// <summary>Tells whether a group is a diagram or an organization chart of PowerPoint 2002: it carries properties of the Diagram set (FR-PPT-156).</summary>
    /// <param name="properties">The properties of the group shape.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal static bool IsLegacyDiagram(OfficeArtProperties properties)
    {
        return properties.HasOwnIn(PropertyIds.DiagramFirst, PropertyIds.DiagramBooleans);
    }
}
