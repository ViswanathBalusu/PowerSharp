// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>Group opacity and alpha masks of layers (spec 28 FR-XPS-050 to FR-XPS-052).</summary>
internal static class XpsOpacityWriter
{
    /// <summary>Tells whether a mask has a vector form: an alpha mask without a transfer table, or a luminosity mask that is one gradient fill.</summary>
    public static bool IsVectorMask(DisplayList page, SoftMask mask)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(mask);
        if (mask.HasTransferTable)
        {
            return false;
        }

        return mask.Kind == SoftMaskKind.Alpha || TryLuminosity(page, mask, out _);
    }

    /// <inheritdoc cref="LuminosityMaskConverter.TryConvert"/>
    public static bool TryLuminosity(DisplayList page, SoftMask mask, out (Paint Paint, FillPathView Fill) converted)
    {
        return LuminosityMaskConverter.TryConvert(page, mask, out converted);
    }
}
