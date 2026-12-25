// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// The right-to-left layout of SetLayout (FR-IMG-409). GDI mirrors what it draws at the reference device of the file: a point goes to the width
/// of the device minus its x. Bitmaps are mirrored with their places unless the layout asks to keep their orientation, which StretchDIBits does
/// not heed. Glyphs stay upright; the box of a text is mirrored, so its left and right alignment change places. All of this was measured with GDI.
/// </summary>
internal static class RtlLayout
{
    private const uint RightToLeft = 0x1;
    private const uint KeepBitmapOrientation = 0x8;

    internal static bool IsRightToLeft(DeviceContext dc)
    {
        return (dc.Layout & RightToLeft) != 0;
    }

    /// <summary>Mirrors a matrix to device space when the layout asks for it.</summary>
    internal static Matrix3x2 Apply(DeviceContext dc, in Matrix3x2 toDevice, float deviceWidth)
    {
        return IsRightToLeft(dc) ? MappingTransform.Multiply(toDevice, new Matrix3x2(-1, 0, 0, 1, deviceWidth, 0)) : toDevice;
    }

    /// <summary>Turns a bitmap back inside its mirrored place when its orientation is to be kept.</summary>
    internal static BlitPlacement KeepOrientation(DeviceContext dc, BlitPlacement placement)
    {
        const uint Both = RightToLeft | KeepBitmapOrientation;
        return (dc.Layout & Both) == Both ? placement with { ToDevice = new Matrix3x2(-1, 0, 0, 1, 1, 0) * placement.ToDevice } : placement;
    }
}
